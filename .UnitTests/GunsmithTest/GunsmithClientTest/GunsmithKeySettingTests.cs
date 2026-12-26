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
