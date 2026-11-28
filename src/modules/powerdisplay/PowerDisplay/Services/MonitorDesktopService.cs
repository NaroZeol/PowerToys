// Copyright (c) Microsoft Corporation.
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using static PowerDisplay.Services.DesktopWindowNative;

namespace PowerDisplay.Services;

internal sealed class MonitorDesktopService
{
    private readonly List<MinimizedWindow> _windows = [];
    private nint _lastTarget;

    // The caller serializes all operations on a worker. IsWindowOnCurrentVirtualDesktop
    // also guards restoration when the user changes virtual desktops in the meantime.
    internal void Toggle(nint candidate, bool keepPrevious, bool restore, string exclusions)
    {
        var desktops = DesktopShell.OpenVirtualDesktopManager();
        if (desktops is null)
        {
            return;
        }

        _windows.RemoveAll(window => !window.IsSameWindow());
        nint target = keepPrevious && _windows.Exists(window => window.Monitor == _lastTarget && IsCurrent(desktops, window.Handle))
            ? _lastTarget : candidate;
        if (target == 0)
        {
            return;
        }

        _lastTarget = target;
        var previous = _windows.FindAll(window => window.Monitor == target && IsCurrent(desktops, window.Handle));
        if (restore && previous.Count > 0)
        {
            RestoreWindows(previous);
            return;
        }

        var excluded = new HashSet<string>(exclusions.Split([';', '\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
        foreach (nint handle in EnumerateWindows())
        {
            if (IsIconic(handle) != 0
                || MonitorFromWindow(handle, 0) != target
                || !IsApplicationWindow(handle)
                || !IsCurrent(desktops, handle))
            {
                continue;
            }

            uint thread = GetWindowThreadProcessId(handle, out uint process);
            if (thread == 0 || process == (uint)Environment.ProcessId || IsExcluded(process, excluded))
            {
                continue;
            }

            var placement = new WindowPlacement { Length = (uint)Marshal.SizeOf<WindowPlacement>() };
            if (GetWindowPlacement(handle, ref placement) != 0)
            {
                var entry = new MinimizedWindow(handle, thread, process, GetClassName(handle), target, placement, Environment.TickCount64);
                if (entry.IsSameWindow() && ShowWindowAsync(handle, Minimize) != 0)
                {
                    _windows.RemoveAll(window => window.Handle == handle);
                    _windows.Add(entry);
                }
            }
        }
    }

    internal void RestoreCurrentDesktop()
    {
        var desktops = DesktopShell.OpenVirtualDesktopManager();
        if (desktops is not null)
        {
            RestoreWindows(_windows.FindAll(window => IsCurrent(desktops, window.Handle)));
        }
    }

    private void RestoreWindows(List<MinimizedWindow> windows)
    {
        // EnumWindows returns top-first. Restore bottom-first to approximate the original z-order.
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            var window = windows[i];
            _windows.Remove(window);
            if (!window.IsSameWindow() || IsWindowVisible(window.Handle) == 0)
            {
                continue;
            }

            // ShowWindowAsync posts the operation. A fast second press can arrive before
            // the target window processes its minimize message.
            if (IsIconic(window.Handle) == 0)
            {
                if (Environment.TickCount64 - window.RequestedAt < 500)
                {
                    ShowWindowAsync(window.Handle, Restore);
                }

                continue;
            }

            var current = new WindowPlacement { Length = window.Placement.Length };
            if (GetWindowPlacement(window.Handle, ref current) != 0
                && (current.Flags & 2) == (window.Placement.ShowCommand == 3 ? 2u : 0u))
            {
                // Use the shell's minimized placement so Windows can preserve snap metadata.
                ShowWindowAsync(window.Handle, Restore);
            }
            else
            {
                var placement = window.Placement;
                placement.Flags |= 4; // WPF_ASYNCWINDOWPLACEMENT
                SetWindowPlacement(window.Handle, placement);
            }
        }
    }

    internal static List<nint> EnumerateWindows()
    {
        var windows = new List<nint>();
        EnumWindowCallback callback = (window, _) =>
        {
            windows.Add(window);
            return 1;
        };
        EnumWindows(Marshal.GetFunctionPointerForDelegate(callback), 0);
        GC.KeepAlive(callback);
        return windows;
    }

    internal static bool IsCurrent(IVirtualDesktopManager manager, nint window) =>
        manager.IsWindowOnCurrentVirtualDesktop(window, out int current) >= 0 && current != 0;

    internal static bool IsExcluded(uint processId, HashSet<string> exclusions)
    {
        if (exclusions.Count == 0)
        {
            return false;
        }

        try
        {
            using var process = Process.GetProcessById((int)processId);
            string name = process.ProcessName;
            return exclusions.Contains(name) || exclusions.Contains(name + ".exe");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // With exclusions configured, leave inaccessible windows alone.
            return true;
        }
    }

    private sealed record MinimizedWindow(nint Handle, uint Thread, uint Process, string ClassName, nint Monitor, WindowPlacement Placement, long RequestedAt)
    {
        internal bool IsSameWindow() =>
            GetWindowThreadProcessId(Handle, out uint process) == Thread && process == Process && GetClassName(Handle) == ClassName;
    }
}
