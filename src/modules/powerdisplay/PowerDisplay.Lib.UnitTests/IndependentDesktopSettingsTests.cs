// Copyright (c) Microsoft Corporation.
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json;
using Microsoft.PowerToys.Settings.UI.Library;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PowerDisplay.UnitTests;

[TestClass]
public class IndependentDesktopSettingsTests
{
    [TestMethod]
    public void LegacySettingsLeaveDesktopFeatureDisabled()
    {
        var settings = JsonSerializer.Deserialize("""{"properties":{}}""", SettingsSerializationContext.Default.PowerDisplaySettings)!;

        Assert.IsFalse(settings.Properties.IndependentDesktopEnabled);
        Assert.IsFalse(settings.Properties.IndependentDesktopTakeOver);
        Assert.IsFalse(settings.Properties.IndependentDesktopUseCursor);
        Assert.IsTrue(settings.Properties.IndependentDesktopRestore);
        Assert.IsTrue(settings.Properties.IndependentDesktopShortcut.Win);
        Assert.IsTrue(settings.Properties.IndependentDesktopShortcut.Alt);
        Assert.IsTrue(settings.Properties.GlobalDesktopShortcut.Shift);
        Assert.HasCount(1, settings.GetAllHotkeyAccessors());
    }

    [TestMethod]
    public void SettingsRoundTripAndExplainWhichShortcutsAreActive()
    {
        var settings = new PowerDisplaySettings();
        settings.Properties.IndependentDesktopEnabled = true;
        settings.Properties.IndependentDesktopTakeOver = true;
        settings.Properties.IndependentDesktopUseCursor = true;
        settings.Properties.IndependentDesktopRestore = false;
        settings.Properties.IndependentDesktopExclusions = "vlc.exe;notepad.exe";

        var copy = JsonSerializer.Deserialize(settings.ToJsonString(), SettingsSerializationContext.Default.PowerDisplaySettings)!;
        Assert.IsTrue(copy.Properties.IndependentDesktopEnabled);
        Assert.IsTrue(copy.Properties.IndependentDesktopTakeOver);
        Assert.IsTrue(copy.Properties.IndependentDesktopUseCursor);
        Assert.IsFalse(copy.Properties.IndependentDesktopRestore);
        Assert.AreEqual("vlc.exe;notepad.exe", copy.Properties.IndependentDesktopExclusions);
        Assert.HasCount(2, copy.GetAllHotkeyAccessors());

        copy.Properties.IndependentDesktopTakeOver = false;
        Assert.HasCount(3, copy.GetAllHotkeyAccessors());
    }
}
