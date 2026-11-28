// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using ManagedCommon;
using static PowerDisplay.Services.MonitorDesktopNative;

namespace PowerDisplay.Services;

// All commands and window events are processed in order on the worker.
internal sealed class MonitorDesktopWindows
{
    private const int SwMinimize = 6;
    private const int SwRestore = 9;
    private const int SwShowMaximized = 3;
    private const uint RestoreToMaximized = 2;
    private const uint AsyncWindowPlacement = 4;

    private readonly List<MinimizedWindow> _minimized = [];
    private nint _lastTarget;

    internal void Toggle(nint foreground, nint clickedMonitor, nint foregroundBeforeClick, nint pointerMonitor, bool keepPreviousTarget)
    {
        using var desktop = CurrentVirtualDesktop.Open();
        if (desktop is null)
        {
            return;
        }

        _minimized.RemoveAll(window => !window.IsSameWindow() || (IsIconic(window.Handle) == 0 && !window.IsMinimizePending));
        nint target = GetTarget(desktop, foreground, clickedMonitor, foregroundBeforeClick, pointerMonitor, keepPreviousTarget);
        if (target == 0)
        {
            return;
        }

        _lastTarget = target;
        var previous = _minimized.FindAll(window => window.Monitor == target && desktop.Contains(window.Handle));
        if (previous.Count > 0)
        {
            Restore(previous);
            return;
        }

        // EnumWindows visits top-level windows in z-order. Post minimize requests without
        // waiting for the target applications to process them.
        EnumWindowCallback callback = (hwnd, _) =>
        {
            if (MonitorFromWindow(hwnd, 0) == target && IsIconic(hwnd) == 0 && IsAppWindow(hwnd) && desktop.Contains(hwnd))
            {
                Minimize(hwnd, target);
            }

            return 1;
        };
        if (EnumWindows(Marshal.GetFunctionPointerForDelegate(callback), 0) == 0)
        {
            Logger.LogWarning("[Power Display Win+D] Window enumeration failed");
        }

        GC.KeepAlive(callback);
    }

    internal void ForgetRestoredWindow(nint hwnd, uint eventTime)
    {
        _minimized.RemoveAll(window => window.Handle == hwnd && unchecked((int)(eventTime - window.RequestedAt)) >= 0);
    }

    internal void RestoreCurrentDesktop()
    {
        using var desktop = CurrentVirtualDesktop.Open();
        if (desktop is not null)
        {
            Restore(_minimized.FindAll(window => window.IsSameWindow() && desktop.Contains(window.Handle)));
        }

        _minimized.Clear();
        _lastTarget = 0;
    }

    private nint GetTarget(CurrentVirtualDesktop desktop, nint foreground, nint clickedMonitor, nint foregroundBeforeClick, nint pointerMonitor, bool keepPreviousTarget)
    {
        // Minimize can give focus to an app on a different display without any user input.
        if (keepPreviousTarget && _minimized.Exists(window => window.Monitor == _lastTarget && desktop.Contains(window.Handle)))
        {
            return _lastTarget;
        }

        nint focusedMonitor = IsAppWindow(foreground) && desktop.Contains(foreground) ? MonitorFromWindow(foreground, 0) : 0;
        if (clickedMonitor != 0 && (focusedMonitor == 0 || foreground == foregroundBeforeClick))
        {
            return clickedMonitor;
        }

        return focusedMonitor != 0 ? focusedMonitor : pointerMonitor;
    }

    private void Minimize(nint hwnd, nint monitor)
    {
        uint thread = GetWindowThreadProcessId(hwnd, out uint process);
        if (thread == 0 || process == (uint)Environment.ProcessId)
        {
            return;
        }

        var placement = CreatePlacement();
        if (GetWindowPlacement(hwnd, ref placement) == 0)
        {
            return;
        }

        var window = new MinimizedWindow(hwnd, thread, process, GetWindowClass(hwnd), monitor, placement, unchecked((uint)Environment.TickCount64));
        if (window.IsSameWindow() && ShowWindowAsync(hwnd, SwMinimize) != 0)
        {
            _minimized.Add(window);
        }
    }

    private void Restore(List<MinimizedWindow> windows)
    {
        // Restore bottom-first to approximate the previous z-order.
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            var window = windows[i];
            _minimized.Remove(window);
            if (!window.IsSameWindow() || IsWindowVisible(window.Handle) == 0)
            {
                continue;
            }

            if (IsIconic(window.Handle) == 0)
            {
                // A fast second press can arrive before the minimize request is processed.
                if (window.IsMinimizePending)
                {
                    _ = ShowWindowAsync(window.Handle, SwRestore);
                }

                continue;
            }

            var current = CreatePlacement();
            uint expectedFlag = window.OriginalPlacement.ShowCommand == SwShowMaximized ? RestoreToMaximized : 0;
            if (GetWindowPlacement(window.Handle, ref current) != 0 && (current.Flags & RestoreToMaximized) == expectedFlag)
            {
                // Let Windows restore the window from its minimized state, including its snap metadata.
                if (ShowWindowAsync(window.Handle, SwRestore) != 0)
                {
                    continue;
                }
            }

            var placement = window.OriginalPlacement;
            placement.Flags |= AsyncWindowPlacement;
            _ = SetWindowPlacement(window.Handle, placement);
        }
    }

    private sealed record MinimizedWindow(nint Handle, uint ThreadId, uint ProcessId, string ClassName, nint Monitor, WindowPlacement OriginalPlacement, uint RequestedAt)
    {
        internal bool IsMinimizePending => unchecked((uint)Environment.TickCount64 - RequestedAt) < 500;

        internal bool IsSameWindow() =>
            GetWindowThreadProcessId(Handle, out uint process) == ThreadId && process == ProcessId && GetWindowClass(Handle) == ClassName;
    }
}
