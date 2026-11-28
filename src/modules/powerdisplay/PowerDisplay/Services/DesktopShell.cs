// Copyright (c) Microsoft Corporation.
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace PowerDisplay.Services;

internal static partial class DesktopShell
{
    private static readonly Guid VirtualDesktopClass = new("AA509086-5CA9-4C25-8F95-589D3C07B48A");
    private static readonly Guid ShellClass = new("13709620-C279-11CE-A49E-444553540000");
    private static readonly Guid DispatchInterface = new("00020400-0000-0000-C000-000000000046");
    private static readonly StrategyBasedComWrappers ComWrappers = new();

    internal static IVirtualDesktopManager? OpenVirtualDesktopManager()
    {
        if (CoCreateInstance(VirtualDesktopClass, 0, 1, typeof(IVirtualDesktopManager).GUID, out nint instance) < 0)
        {
            return null;
        }

        try
        {
            return (IVirtualDesktopManager)ComWrappers.GetOrCreateObjectForComInstance(instance, CreateObjectFlags.None);
        }
        finally
        {
            Marshal.Release(instance);
        }
    }

    internal static unsafe int ToggleDesktop()
    {
        int result = CoCreateInstance(ShellClass, 0, 1, DispatchInterface, out nint instance);
        if (result < 0)
        {
            return result;
        }

        try
        {
            // Invoke IShellDispatch4.ToggleDesktop through IDispatch so no runtime COM
            // marshalling or simulated Win+D input is needed in the AOT executable.
            nint* vtable = *(nint**)instance;
            var getId = (delegate* unmanaged[Stdcall]<nint, Guid*, char**, uint, uint, int*, int>)vtable[5];
            var invoke = (delegate* unmanaged[Stdcall]<nint, int, Guid*, uint, ushort, DispatchParameters*, nint, nint, nint, int>)vtable[6];
            Guid empty = Guid.Empty;
            int id;
            fixed (char* method = "ToggleDesktop")
            {
                char* name = method;
                result = getId(instance, &empty, &name, 1, 0, &id);
            }

            DispatchParameters parameters = default;
            return result < 0 ? result : invoke(instance, id, &empty, 0, 1, &parameters, 0, 0, 0);
        }
        finally
        {
            Marshal.Release(instance);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatchParameters
    {
        public nint Arguments;
        public nint NamedArguments;
        public uint ArgumentCount;
        public uint NamedArgumentCount;
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);
}

[GeneratedComInterface]
[Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B")]
internal partial interface IVirtualDesktopManager
{
    [PreserveSig]
    int IsWindowOnCurrentVirtualDesktop(nint window, out int isCurrent);
}
