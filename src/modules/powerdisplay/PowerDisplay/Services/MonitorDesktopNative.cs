// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Runtime.InteropServices;

namespace PowerDisplay.Services;

internal static partial class MonitorDesktopNative
{
    internal const uint NearestMonitor = 2;
    internal const int KeyD = 0x44;
    internal const uint MinimizeEnd = 0x0017;

    internal static unsafe WindowPlacement CreatePlacement() => new() { Length = (uint)sizeof(WindowPlacement) };

    internal static bool IsAppWindow(nint hwnd)
    {
        if (hwnd == 0 || hwnd == GetShellWindow() || IsWindowVisible(hwnd) == 0)
        {
            return false;
        }

        const int toolWindow = 0x80;
        const int appWindow = 0x40000;
        const int noActivate = 0x08000000;
        int style = GetWindowLong(hwnd, -20); // GWL_EXSTYLE
        return (style & (toolWindow | noActivate)) == 0
            && ((style & appWindow) != 0 || GetWindow(hwnd, 4) == 0) // GW_OWNER
            && DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) >= 0
            && cloaked == 0
            && GetWindowClass(hwnd) is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW");
    }

    internal static unsafe string GetWindowClass(nint hwnd)
    {
        char* buffer = stackalloc char[256];
        return new string(buffer, 0, GetClassName(hwnd, buffer, 256));
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate nint InputHook(int code, nuint message, nint data);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate int EnumWindowCallback(nint hwnd, nint data);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate void WindowEventCallback(nint hook, uint eventType, nint hwnd, int objectId, int childId, uint thread, uint time);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point
    {
        internal int X;
        internal int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct WindowPlacement
    {
        internal uint Length;
        internal uint Flags;
        internal uint ShowCommand;
        internal Point MinPosition;
        internal Point MaxPosition;
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyboardData
    {
        internal uint Key;
        internal uint ScanCode;
        internal uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseData
    {
        internal Point Position;
        internal uint ButtonData;
        internal uint Flags;
    }

    // INPUT has an eight-byte-aligned union and is 40 bytes on x64 and ARM64.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct DummyKeyInput
    {
        [FieldOffset(0)]
        internal uint Type;

        [FieldOffset(8)]
        internal ushort Key;

        [FieldOffset(12)]
        internal uint Flags;

        [FieldOffset(24)]
        internal nuint ExtraInfo;
    }

    internal static unsafe void SuppressStartMenu()
    {
        // Match the Runner's dummy key-up and its flag to avoid triggering other PowerToys shortcuts.
        var input = new DummyKeyInput { Type = 1, Key = 0xFF, Flags = 2, ExtraInfo = 0x110 };
        _ = SendInput(1, &input, sizeof(DummyKeyInput));
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW")]
    internal static partial nint GetModuleHandle(nint name);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    internal static partial nint SetWindowsHookEx(int hook, nint callback, nint module, uint thread);

    [LibraryImport("user32.dll")]
    internal static partial int UnhookWindowsHookEx(nint hook);

    [LibraryImport("user32.dll")]
    internal static partial nint CallNextHookEx(nint hook, int code, nuint message, nint data);

    [LibraryImport("user32.dll")]
    internal static partial short GetAsyncKeyState(int key);

    [LibraryImport("user32.dll")]
    internal static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    internal static partial int GetCursorPos(out Point point);

    [LibraryImport("user32.dll")]
    internal static partial nint MonitorFromPoint(Point point, uint flags);

    [LibraryImport("user32.dll")]
    internal static partial nint MonitorFromWindow(nint hwnd, uint flags);

    [LibraryImport("user32.dll")]
    internal static partial int EnumWindows(nint callback, nint data);

    [LibraryImport("user32.dll")]
    internal static partial int IsIconic(nint hwnd);

    [LibraryImport("user32.dll")]
    internal static partial int IsWindowVisible(nint hwnd);

    [LibraryImport("user32.dll")]
    internal static partial uint GetWindowThreadProcessId(nint hwnd, out uint process);

    [LibraryImport("user32.dll")]
    internal static partial int GetWindowPlacement(nint hwnd, ref WindowPlacement placement);

    [LibraryImport("user32.dll")]
    internal static partial int SetWindowPlacement(nint hwnd, in WindowPlacement placement);

    [LibraryImport("user32.dll")]
    internal static partial int ShowWindowAsync(nint hwnd, int command);

    [LibraryImport("user32.dll")]
    internal static partial nint SetWinEventHook(uint minimum, uint maximum, nint module, nint callback, uint process, uint thread, uint flags);

    [LibraryImport("user32.dll")]
    internal static partial int UnhookWinEvent(nint hook);

    [LibraryImport("user32.dll")]
    private static partial nint GetShellWindow();

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint hwnd, uint command);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static partial int GetWindowLong(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    private static unsafe partial int GetClassName(nint hwnd, char* buffer, int capacity);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint hwnd, uint attribute, out int value, int size);

    [LibraryImport("user32.dll")]
    private static unsafe partial uint SendInput(uint count, DummyKeyInput* inputs, int size);
}
