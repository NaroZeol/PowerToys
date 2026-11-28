// Copyright (c) Microsoft Corporation.
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace PowerDisplay.Services;

internal sealed class ForegroundMonitorTracker
{
    internal nint LastTarget { get; private set; }

    internal nint ClickedMonitor { get; private set; }

    internal bool KeepLastTarget { get; private set; }

    internal void OnClick(nint monitor)
    {
        if (monitor != 0)
        {
            ClickedMonitor = monitor;
            KeepLastTarget = false;
        }
    }

    internal void OnKeyboardActivity()
    {
        ClickedMonitor = 0;
        KeepLastTarget = false;
    }

    internal nint GetCandidate(nint foregroundMonitor, nint cursorMonitor) =>
        ClickedMonitor != 0 ? ClickedMonitor :
        foregroundMonitor != 0 ? foregroundMonitor :
        LastTarget != 0 ? LastTarget : cursorMonitor;

    internal void OnToggle(nint monitor)
    {
        LastTarget = monitor;
        ClickedMonitor = 0;
        KeepLastTarget = true;
    }

    internal void Reset()
    {
        LastTarget = 0;
        ClickedMonitor = 0;
        KeepLastTarget = false;
    }
}
