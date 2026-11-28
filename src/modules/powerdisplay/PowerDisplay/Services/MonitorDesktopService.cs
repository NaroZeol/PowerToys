// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using ManagedCommon;
using static PowerDisplay.Services.MonitorDesktopNative;

namespace PowerDisplay.Services;

internal sealed class MonitorDesktopService : IDisposable
{
    private const uint InjectedKeyboardInput = 0x10; // LLKHF_INJECTED
    private const uint InjectedMouseInput = 1; // LLMHF_INJECTED

    private readonly MonitorDesktopWindows _windows = new();
    private readonly InputHook _keyboardCallback;
    private readonly InputHook _mouseCallback;
    private readonly WindowEventCallback _windowCallback;
    private Task _pending = Task.CompletedTask;
    private nint _keyboardHook;
    private nint _mouseHook;
    private nint _windowHook;
    private nint _clickedMonitor;
    private nint _foregroundBeforeClick;
    private bool _keepPreviousTarget;
    private bool _dDown;
    private bool _consumeD;

    internal MonitorDesktopService()
    {
        _keyboardCallback = OnKeyboard;
        _mouseCallback = OnMouse;
        _windowCallback = OnWindowRestored;
    }

    internal void SetEnabled(bool enabled)
    {
        if ((_keyboardHook != 0) == enabled)
        {
            return;
        }

        if (!enabled)
        {
            Stop();
            return;
        }

        nint module = GetModuleHandle(0);
        _mouseHook = SetWindowsHookEx(14, Marshal.GetFunctionPointerForDelegate(_mouseCallback), module, 0); // WH_MOUSE_LL
        if (_mouseHook != 0)
        {
            _dDown = GetAsyncKeyState(KeyD) < 0;
            _keyboardHook = SetWindowsHookEx(13, Marshal.GetFunctionPointerForDelegate(_keyboardCallback), module, 0); // WH_KEYBOARD_LL
        }

        if (_keyboardHook == 0)
        {
            Logger.LogWarning($"[Power Display Win+D] Input hook installation failed: {Marshal.GetLastPInvokeError()}");
            Stop();
            return;
        }

        _windowHook = SetWinEventHook(MinimizeEnd, MinimizeEnd, 0, Marshal.GetFunctionPointerForDelegate(_windowCallback), 0, 0, 0);
    }

    internal void ResetTarget()
    {
        _keepPreviousTarget = false;
        _clickedMonitor = 0;
        _foregroundBeforeClick = 0;
    }

    public void Dispose()
    {
        SetEnabled(false);
        if (!_pending.Wait(TimeSpan.FromSeconds(2)))
        {
            Logger.LogWarning("[Power Display Win+D] Window restoration did not finish before shutdown");
        }
    }

    private void Stop()
    {
        bool wasEnabled = _keyboardHook != 0;
        if (wasEnabled)
        {
            RemoveInputHook(_keyboardHook);
            _keyboardHook = 0;
        }

        if (_mouseHook != 0)
        {
            RemoveInputHook(_mouseHook);
            _mouseHook = 0;
        }

        if (_windowHook != 0)
        {
            if (UnhookWinEvent(_windowHook) == 0)
            {
                Logger.LogWarning("[Power Display Win+D] Could not release the window event hook");
            }

            _windowHook = 0;
        }

        _consumeD = false;
        ResetTarget();
        if (wasEnabled)
        {
            Enqueue(_windows.RestoreCurrentDesktop);
        }
    }

    private static void RemoveInputHook(nint hook)
    {
        if (UnhookWindowsHookEx(hook) == 0)
        {
            Logger.LogWarning("[Power Display Win+D] Could not release an input hook");
        }
    }

    private unsafe nint OnKeyboard(int code, nuint message, nint data)
    {
        if (code < 0 || _keyboardHook == 0)
        {
            return CallNextHookEx(0, code, message, data);
        }

        var key = (KeyboardData*)data;
        if ((key->Flags & InjectedKeyboardInput) == 0)
        {
            bool down = message is 0x0100 or 0x0104; // WM_KEYDOWN or WM_SYSKEYDOWN
            if (key->Key == KeyD)
            {
                bool repeat = _dDown;
                _dDown = down;
                if (_consumeD)
                {
                    _consumeD = down;
                    return 1;
                }

                if (down && !repeat && IsWinD())
                {
                    _consumeD = true;
                    QueueToggle();
                    SuppressStartMenu();
                    return 1;
                }
            }

            if (down && key->Key is not (0x5B or 0x5C or 0x10 or 0x11 or 0x12 or >= 0xA0 and <= 0xA5))
            {
                ResetTarget();
            }
        }

        return CallNextHookEx(0, code, message, data);
    }

    private static bool IsWinD() =>
        (GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0)
        && GetAsyncKeyState(0x10) >= 0 && GetAsyncKeyState(0x11) >= 0 && GetAsyncKeyState(0x12) >= 0;

    private unsafe nint OnMouse(int code, nuint message, nint data)
    {
        if (code >= 0 && _keyboardHook != 0 && message is 0x0201 or 0x0204 or 0x0207 or 0x020B)
        {
            var mouse = (MouseData*)data;
            if ((mouse->Flags & InjectedMouseInput) == 0)
            {
                _clickedMonitor = MonitorFromPoint(mouse->Position, NearestMonitor);
                _foregroundBeforeClick = GetForegroundWindow();
                _keepPreviousTarget = false;
            }
        }

        return CallNextHookEx(0, code, message, data);
    }

    private void OnWindowRestored(nint hook, uint eventType, nint hwnd, int objectId, int childId, uint thread, uint time)
    {
        if (_keyboardHook != 0 && hwnd != 0 && objectId == 0 && childId == 0)
        {
            Enqueue(() => _windows.ForgetRestoredWindow(hwnd, time));
        }
    }

    private void QueueToggle()
    {
        nint foreground = GetForegroundWindow();
        nint pointer = GetCursorPos(out var point) != 0 ? MonitorFromPoint(point, NearestMonitor) : 0;
        nint clicked = _clickedMonitor;
        nint beforeClick = _foregroundBeforeClick;
        bool keepPreviousTarget = _keepPreviousTarget;
        ResetTarget();
        _keepPreviousTarget = true;

        Enqueue(() => _windows.Toggle(foreground, clicked, beforeClick, pointer, keepPreviousTarget));
    }

    private void Enqueue(Action command)
    {
        _pending = _pending.ContinueWith(
            _ =>
            {
                try
                {
                    command();
                }
                catch (Exception ex)
                {
                    Logger.LogError("[Power Display Win+D] Window operation failed", ex);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
    }
}
