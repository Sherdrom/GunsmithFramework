using System.Xml.Linq;
using Barotrauma;
using Barotrauma.Plugins;
using GunsmithFramework;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace GunsmithClientTest;

public sealed class GunsmithKeySettingTests
{
    [Theory]
    [InlineData("OpenKey", "F1", "3")]
    [InlineData("QuickOpenKey", "Shift + F1", "Shift + 3")]
    public void ButtonShowsThePendingShortcutWithoutChangingTheSavedKey(string id, string initial, string pending)
    {
        var setting = new GunsmithKeySetting(id, Keys.F1);
        Assert.Equal(initial, setting.DisplayBinding.Value);
        setting.PendingValue = "D3";
        Assert.Equal(pending, setting.DisplayBinding.Value);
        Assert.Equal(Keys.F1, setting.Binding.Key);
        setting.Revert();
        Assert.Equal(initial, setting.DisplayBinding.Value);
        setting.PendingValue = "D3";
        setting.Apply();
        Assert.Equal("D3", setting.Value);
        Assert.Equal(Keys.D3, setting.Binding.Key);
        Assert.Equal(pending, setting.DisplayBinding.Value);
        setting.ResetToDefault();
        Assert.Equal(initial, setting.DisplayBinding.Value);
    }

    [Theory]
    [InlineData("F8")]
    [InlineData("MouseButton4")]
    public void OfficialKeyBindingLoadsSavesAndResets(string input)
    {
        var setting = new GunsmithKeySetting("OpenKey", Keys.F1);
        Assert.True(setting.ShowInUI);
        Assert.Equal(SettingSyncMode.NoSync, setting.SyncMode);
        var xml = new XElement("Setting", new XAttribute("value", input));
        setting.Load(xml);
        Assert.Equal(input, setting.Binding.ToString());
        Assert.True(setting.ShouldSave());
        var output = new XElement("Setting");
        setting.Save(output);
        Assert.Equal(input, (string?)output.Attribute("value"));
        setting.ResetToDefault();
        Assert.Equal(Keys.F1, setting.Binding.Key);
        Assert.False(setting.ShouldSave());
        setting.Load(new XElement("Setting", new XAttribute("value", "unbound-key")));
        Assert.Equal(Keys.F1, setting.Binding.Key);
    }
}
