// Copyright (c) Microsoft Corporation.
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using ManagedCommon;
using Microsoft.PowerToys.Settings.UI.Library;
using PowerDisplay.Helpers;
using static PowerDisplay.Services.DesktopWindowNative;

namespace PowerDisplay.Services;

internal sealed partial class DesktopHotkeyService(nint window) : IDisposable
{
    private const int LocalId = 9002;
    private const int GlobalId = 9003;
    private const int DesktopKey = 0x44;

    private readonly MonitorDesktopService _desktop = new();
    private readonly ForegroundMonitorTracker _activity = new();
    private Task _work = Task.CompletedTask;
    private HookCallback? _keyboardCallback;
    private HookCallback? _mouseCallback;
    private nint _keyboardHook;
    private nint _mouseHook;
    private HotkeySettings? _local;
    private HotkeySettings? _global;
    private bool _takeOver;
    private bool _consumed;
    private bool _useCursor;
    private bool _restore;
    private bool _disposed;
    private string _exclusions = string.Empty;

    internal void ApplySettings(PowerDisplayProperties settings)
    {
        if (_disposed)
        {
            return;
        }

        if (!settings.IndependentDesktopEnabled)
        {
            if (_keyboardHook != 0)
            {
                Stop();
            }

            return;
        }

        if (_keyboardHook == 0 && !Start())
        {
            return;
        }

        _useCursor = settings.IndependentDesktopUseCursor;
        _restore = settings.IndependentDesktopRestore;
        _exclusions = settings.IndependentDesktopExclusions ?? string.Empty;
        _takeOver = settings.IndependentDesktopTakeOver;
        SetShortcut(LocalId, ref _local, _takeOver ? null : settings.IndependentDesktopShortcut);
        SetShortcut(GlobalId, ref _global, settings.GlobalDesktopShortcut);
    }

    internal bool HandleMessage(uint message, nuint id)
    {
        if (message != 0x0312)
        {
            return false;
        }

        if (id == LocalId && _local is not null)
        {
            Toggle();
            return true;
        }

        if (id == GlobalId && _global is not null)
        {
            _activity.Reset();
            Queue(() =>
            {
                int result = DesktopShell.ToggleDesktop();
                if (result < 0)
                {
                    Logger.LogWarning($"[Independent desktop] Windows Show Desktop failed: 0x{result:X8}");
                }
            });
            return true;
        }

        return false;
    }

    internal void OnDisplayChange() => _activity.Reset();

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            Stop();
            if (!_work.Wait(TimeSpan.FromSeconds(2)))
            {
                Logger.LogWarning("[Independent desktop] Window restoration did not finish before shutdown");
            }
        }
    }

    private bool Start()
    {
        _keyboardCallback = Keyboard;
        _mouseCallback = Mouse;
        _keyboardHook = SetWindowsHookEx(13, Marshal.GetFunctionPointerForDelegate(_keyboardCallback), GetModuleHandle(0), 0);
        _mouseHook = SetWindowsHookEx(14, Marshal.GetFunctionPointerForDelegate(_mouseCallback), GetModuleHandle(0), 0);
        if (_keyboardHook != 0 && _mouseHook != 0)
        {
            return true;
        }

        Logger.LogWarning("[Independent desktop] Could not install input hooks");
        Stop();
        return false;
    }

    private void Stop()
    {
        SetShortcut(LocalId, ref _local, null);
        SetShortcut(GlobalId, ref _global, null);
        if (_keyboardHook != 0)
        {
            UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = 0;
        }

        if (_mouseHook != 0)
        {
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = 0;
        }

        _takeOver = false;
        _consumed = false;
        _activity.Reset();
        Queue(_desktop.RestoreCurrentDesktop);
    }

    private void SetShortcut(int id, ref HotkeySettings? current, HotkeySettings? requested)
    {
        if (current == requested)
        {
            return;
        }

        if (current is not null)
        {
            HotkeyService.UnregisterHotKeyNative(window, id);
            current = null;
        }

        if (requested?.IsValid() == true && !IsNativeDesktopShortcut(requested)
            && HotkeyService.TryRegister(window, id, requested))
        {
            current = requested;
        }
    }

    private static bool IsNativeDesktopShortcut(HotkeySettings shortcut) =>
        shortcut.Code == DesktopKey && shortcut.Win && !shortcut.Alt && !shortcut.Ctrl && !shortcut.Shift;

    private static bool IsPressed(int key) => GetAsyncKeyState(key) < 0;

    private static bool Matches(HotkeySettings? shortcut, uint key, bool win, bool ctrl, bool alt, bool shift) =>
        shortcut is not null && shortcut.Code == key
        && shortcut.Win == win && shortcut.Ctrl == ctrl && shortcut.Alt == alt && shortcut.Shift == shift;

    private unsafe nint Keyboard(int code, nuint message, nint data)
    {
        if (code >= 0)
        {
            var input = (KeyboardData*)data;
            if ((input->Flags & 0x10) == 0) // LLKHF_INJECTED
            {
                bool isDown = message is 0x0100 or 0x0104;
                if (_consumed && input->Key == DesktopKey)
                {
                    _consumed = isDown;
                    return 1;
                }

                if (isDown && input->Key is not (0x5B or 0x5C or >= 0xA0 and <= 0xA5 or 0x10 or 0x11 or 0x12))
                {
                    bool win = IsPressed(0x5B) || IsPressed(0x5C);
                    bool ctrl = IsPressed(0x11);
                    bool alt = IsPressed(0x12);
                    bool shift = IsPressed(0x10);
                    if (_takeOver && input->Key == DesktopKey && win && !ctrl && !alt && !shift)
                    {
                        _consumed = true;
                        // The Runner uses this same dummy key-up to keep Start closed.
                        var dummy = new Input { Type = 1, Key = 0xFF, Flags = 2 };
                        SendInput(1, &dummy, sizeof(Input));
                        Toggle();
                        return 1;
                    }

                    if (!Matches(_local, input->Key, win, ctrl, alt, shift)
                        && !Matches(_global, input->Key, win, ctrl, alt, shift))
                    {
                        _activity.OnKeyboardActivity();
                    }
                }
            }
        }

        return CallNextHookEx(0, code, message, data);
    }

    private unsafe nint Mouse(int code, nuint message, nint data)
    {
        if (code >= 0 && message is 0x0201 or 0x0204 or 0x0207 or 0x020B)
        {
            var input = (MouseData*)data;
            if ((input->Flags & 1) == 0) // LLMHF_INJECTED
            {
                _activity.OnClick(MonitorFromPoint(input->Position, DefaultToNearest));
            }
        }

        return CallNextHookEx(0, code, message, data);
    }

    private void Toggle()
    {
        nint foreground = GetForegroundWindow();
        nint cursor = CursorMonitor();
        nint candidate = _useCursor ? cursor : _activity.GetCandidate(
            IsApplicationWindow(foreground) ? MonitorFromWindow(foreground, DefaultToNearest) : 0, cursor);
        bool keepPrevious = !_useCursor && _activity.KeepLastTarget;
        bool restore = _restore;
        string exclusions = _exclusions;
        _activity.OnToggle(candidate);
        Queue(() => _desktop.Toggle(candidate, keepPrevious, restore, exclusions));
    }

    private void Queue(Action action)
    {
        // All window and shell calls run in order outside the low-level input callbacks.
        Task previous = _work;
        _work = Task.Run(async () =>
        {
            await previous.ConfigureAwait(false);
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Logger.LogError("[Independent desktop] Desktop action failed", ex);
            }
        });
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint HookCallback(int code, nuint message, nint data);

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardData
    {
        public uint Key;
        public uint ScanCode;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseData
    {
        public Point Position;
        public uint MouseDataValue;
        public uint Flags;
    }

    // INPUT is 40 bytes on both supported platforms (x64 and ARM64).
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)]
        public uint Type;

        [FieldOffset(8)]
        public ushort Key;

        [FieldOffset(12)]
        public uint Flags;
    }

    [LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    private static partial nint SetWindowsHookEx(int hook, nint callback, nint module, uint thread);

    [LibraryImport("user32.dll")]
    private static partial int UnhookWindowsHookEx(nint hook);

    [LibraryImport("user32.dll")]
    private static partial nint CallNextHookEx(nint hook, int code, nuint message, nint data);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW")]
    private static partial nint GetModuleHandle(nint name);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int key);

    [LibraryImport("user32.dll")]
    private static unsafe partial uint SendInput(uint count, Input* input, int size);
}
