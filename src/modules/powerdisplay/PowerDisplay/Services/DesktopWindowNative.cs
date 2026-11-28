// Copyright (c) Microsoft Corporation.
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Runtime.InteropServices;

namespace PowerDisplay.Services;

internal static partial class DesktopWindowNative
{
    internal const uint DefaultToNearest = 2;
    internal const int Minimize = 6;
    internal const int Restore = 9;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct WindowPlacement
    {
        public uint Length;
        public uint Flags;
        public uint ShowCommand;
        public Point MinPosition;
        public Point MaxPosition;
        public Rect NormalPosition;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate int EnumWindowCallback(nint window, nint data);

    internal static nint CursorMonitor() =>
        GetCursorPos(out var point) != 0 ? MonitorFromPoint(point, DefaultToNearest) : 0;

    internal static bool IsApplicationWindow(nint window)
    {
        if (window == 0)
        {
            return false;
        }

        const int toolWindow = 0x80;
        const int appWindow = 0x40000;
        const int noActivate = 0x08000000;
        int style = GetWindowLong(window, -20);
        return window != GetShellWindow()
            && IsWindowVisible(window) != 0
            && (style & (toolWindow | noActivate)) == 0
            && ((style & appWindow) != 0 || GetWindow(window, 4) == 0)
            && DwmGetWindowAttribute(window, 14, out int cloaked, sizeof(int)) >= 0
            && cloaked == 0
            && GetClassName(window) is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW");
    }

    internal static unsafe string GetClassName(nint window)
    {
        char* buffer = stackalloc char[256];
        int length = GetClassNameNative(window, buffer, 256);
        return new string(buffer, 0, length);
    }

    [LibraryImport("user32.dll")]
    internal static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    internal static partial nint GetShellWindow();

    [LibraryImport("user32.dll")]
    internal static partial nint MonitorFromWindow(nint window, uint flags);

    [LibraryImport("user32.dll")]
    internal static partial nint MonitorFromPoint(Point point, uint flags);

    [LibraryImport("user32.dll")]
    internal static partial int GetCursorPos(out Point point);

    [LibraryImport("user32.dll")]
    internal static partial int IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    internal static partial int IsIconic(nint window);

    [LibraryImport("user32.dll")]
    internal static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    [LibraryImport("user32.dll")]
    internal static partial int EnumWindows(nint callback, nint data);

    [LibraryImport("user32.dll")]
    internal static partial int GetWindowPlacement(nint window, ref WindowPlacement placement);

    [LibraryImport("user32.dll")]
    internal static partial int SetWindowPlacement(nint window, in WindowPlacement placement);

    [LibraryImport("user32.dll")]
    internal static partial int ShowWindowAsync(nint window, int command);

    [LibraryImport("user32.dll")]
    internal static partial int GetWindowRect(nint window, out Rect rect);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint command);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static partial int GetWindowLong(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    private static unsafe partial int GetClassNameNative(nint window, char* buffer, int capacity);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint window, uint attribute, out int value, int size);
}
