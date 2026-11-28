// Copyright (c) Microsoft Corporation.
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.PowerToys.Settings.UI.Library;

namespace Microsoft.PowerToys.Settings.UI.ViewModels;

public partial class PowerDisplayViewModel
{
    public bool IndependentDesktopEnabled
    {
        get => _settings.Properties.IndependentDesktopEnabled;
        set
        {
            if (SetSettingsProperty(_settings.Properties.IndependentDesktopEnabled, value, v => _settings.Properties.IndependentDesktopEnabled = v))
            {
                OnPropertyChanged(nameof(CanEditIndependentDesktopShortcut));
                SignalSettingsUpdated();
            }
        }
    }

    public bool IndependentDesktopTakeOver
    {
        get => _settings.Properties.IndependentDesktopTakeOver;
        set
        {
            if (SetSettingsProperty(_settings.Properties.IndependentDesktopTakeOver, value, v => _settings.Properties.IndependentDesktopTakeOver = v))
            {
                OnPropertyChanged(nameof(CanEditIndependentDesktopShortcut));
                SignalSettingsUpdated();
            }
        }
    }

    public bool IndependentDesktopUseCursor
    {
        get => _settings.Properties.IndependentDesktopUseCursor;
        set
        {
            if (SetSettingsProperty(_settings.Properties.IndependentDesktopUseCursor, value, v => _settings.Properties.IndependentDesktopUseCursor = v))
            {
                SignalSettingsUpdated();
            }
        }
    }

    public bool IndependentDesktopRestore
    {
        get => _settings.Properties.IndependentDesktopRestore;
        set
        {
            if (SetSettingsProperty(_settings.Properties.IndependentDesktopRestore, value, v => _settings.Properties.IndependentDesktopRestore = v))
            {
                SignalSettingsUpdated();
            }
        }
    }

    public string IndependentDesktopExclusions
    {
        get => _settings.Properties.IndependentDesktopExclusions;
        set
        {
            if (SetSettingsProperty(_settings.Properties.IndependentDesktopExclusions, value, v => _settings.Properties.IndependentDesktopExclusions = v))
            {
                SignalSettingsUpdated();
            }
        }
    }

    public HotkeySettings IndependentDesktopShortcut
    {
        get => _settings.Properties.IndependentDesktopShortcut;
        set
        {
            if (SetSettingsProperty(_settings.Properties.IndependentDesktopShortcut, value, v => _settings.Properties.IndependentDesktopShortcut = v))
            {
                SignalSettingsUpdated();
            }
        }
    }

    public HotkeySettings GlobalDesktopShortcut
    {
        get => _settings.Properties.GlobalDesktopShortcut;
        set
        {
            if (SetSettingsProperty(_settings.Properties.GlobalDesktopShortcut, value, v => _settings.Properties.GlobalDesktopShortcut = v))
            {
                SignalSettingsUpdated();
            }
        }
    }

    public bool CanEditIndependentDesktopShortcut => IndependentDesktopEnabled && !IndependentDesktopTakeOver;
}
