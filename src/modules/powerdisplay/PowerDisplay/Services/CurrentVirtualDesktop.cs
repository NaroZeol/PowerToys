// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Runtime.InteropServices;

namespace PowerDisplay.Services;

internal sealed partial class CurrentVirtualDesktop : IDisposable
{
    private static readonly Guid ClassId = new("AA509086-5CA9-4C25-8F95-589D3C07B48A");
    private static readonly Guid InterfaceId = new("A5CD92FF-29BE-454C-8D04-D82879FB3F1B");
    private nint _manager;

    private CurrentVirtualDesktop(nint manager)
    {
        _manager = manager;
    }

    internal static CurrentVirtualDesktop? Open()
    {
        // The worker uses the MTA. This also permits tests to call the API from an existing STA.
        const int changedMode = unchecked((int)0x80010106);
        int initialized = CoInitializeEx(0, 0);
        if (initialized < 0 && initialized != changedMode)
        {
            return null;
        }

        if (CoCreateInstance(ClassId, 0, 1, InterfaceId, out nint manager) >= 0)
        {
            return new CurrentVirtualDesktop(manager) { OwnsApartment = initialized >= 0 };
        }

        if (initialized >= 0)
        {
            CoUninitialize();
        }

        return null;
    }

    private bool OwnsApartment { get; init; }

    internal unsafe bool Contains(nint hwnd)
    {
        // IsWindowOnCurrentVirtualDesktop is the first method after IUnknown.
        nint* vtable = *(nint**)_manager;
        var isCurrent = (delegate* unmanaged[Stdcall]<nint, nint, int*, int>)vtable[3];
        int current;
        return isCurrent(_manager, hwnd, &current) >= 0 && current != 0;
    }

    public void Dispose()
    {
        if (_manager != 0)
        {
            Marshal.Release(_manager);
            _manager = 0;
            if (OwnsApartment)
            {
                CoUninitialize();
            }
        }
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint mode);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid classId, nint outer, uint context, in Guid interfaceId, out nint instance);
}
