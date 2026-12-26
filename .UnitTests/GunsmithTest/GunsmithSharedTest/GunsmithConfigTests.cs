using System.Text.Json.Nodes;
using System.Xml.Linq;
using Barotrauma;
using Barotrauma.Networking;
using GunsmithFramework;
using Microsoft.Xna.Framework;
using Xunit;

namespace GunsmithSharedTest;

public sealed class GunsmithConfigTests
{
    private const string Rifle = "gf_example_rifle";
    private const string Slot = "receiver/top";
    private static XElement Example() => XElement.Load(Path.Combine(AppContext.BaseDirectory, "Gunsmith.xml"));

    [Fact]
    public void XmlExampleBuildsQuickSlotCatalogAndNpcPresetWithoutLua()
    {
        var catalog = new GunsmithCatalog([GunsmithPackage.Parse(Example())]);
        Assert.Empty(catalog.Errors());
        var state = Assert.IsType<GunsmithSelection>(catalog.Create(Rifle));
        var quick = Assert.Single(state.QuickSlots());
        Assert.Equal((Slot, 2, "optic"), (quick.Path, quick.Slot, quick.Key));
        Assert.Equal(new Vector2(90, 0), quick.Anchor);
        Assert.Equal("scope", Assert.Single(quick.Visible!));
        Assert.Equal("sight", catalog.Recipes(state.Weapon)["scope"]);
        Assert.False(state.MissingRequired);
        Assert.True(state.ApplyPreset("example_marksman"));
        Assert.Equal("scope", state.At(Slot)?.Identifier);
        Assert.Contains("Ergonomics=-3.0000", GunsmithSelection.Stats(state.Installed.Values));
        var restored = catalog.Create(Rifle)!;
        restored.Restore(state.Encode());
        Assert.Equal(state.Encode(), restored.Encode());
        Assert.False(state.ApplyPreset("missing"));
        Assert.False(state.Accepts("receiver/invented", "example_scope", out _));
        Assert.False(state.Accepts("receiver", "example_scope", out _));
    }

    [Fact]
    public void ExplicitRemovalOfDefaultSurvivesV1Save()
    {
        var xml = Example();
        xml.Element("Platform")!.SetAttributeValue("requiredSlots", "top");
        xml.Descendants("Mount").Single().SetAttributeValue("defaultPart", "example_scope");
        var catalog = new GunsmithCatalog([GunsmithPackage.Parse(xml)]);
        var state = catalog.Create(Rifle)!;
        Assert.False(state.MissingRequired);
        state.Replace(Slot, null);
        var saved = state.Encode();
        Assert.Contains("__empty", saved);
        var restored = catalog.Create(Rifle)!;
        restored.Restore(saved);
        Assert.Null(restored.At(Slot));
        Assert.True(restored.MissingRequired);
        restored.Restore("{\"v\":1,\"parts\":{\"receiver\":\"__empty\",\"receiver/top\":\"example_scope\"}}");
        Assert.Empty(restored.Installed);
    }

    [Fact]
    public void ImportsControlPartAccessAndGroupConflictIsSymmetric()
    {
        var xml = Example();
        xml.Elements("Part").First().SetAttributeValue("groups", "example:base");
        var addon = GunsmithPackage.Parse(XElement.Parse("""
            <GunsmithConfig id="other">
              <ExclusiveGroup id="other:sight" excludes="example:base" />
              <Part id="other_sight" type="sight" nameKey="test" provides="example_optic" groups="other:sight">
                <Item identifier="other_item" />
              </Part>
            </GunsmithConfig>
            """));
        var local = new GunsmithCatalog([addon, GunsmithPackage.Parse(xml)]).Create(Rifle)!;
        Assert.False(local.Accepts(Slot, "other_sight", out _));
        Assert.DoesNotContain("other_item", local.Config.Recipes(local.Weapon).Keys);
        xml.SetAttributeValue("imports", "other");
        var shared = new GunsmithCatalog([addon, GunsmithPackage.Parse(xml)]).Create(Rifle)!;
        Assert.True(shared.Accepts(Slot, "other_sight", out var part));
        Assert.True(shared.Conflicts(Slot, part!));
        Assert.True(shared.Config.Conflict(part!, shared.At("receiver")!));
    }

    [Fact]
    public void LegacySnapshotHandlesMoonSharpEmptyTablesAndInvisibleStatParts()
    {
        var data = JsonNode.Parse("""
            {"id":"legacy","imports":{},"parts":{"upgrade":{"type":"upgrade","provides":["boost"],
              "nameKey":"part.upgrade","item":{"identifier":"boost_item"},"stats":{"Ergonomics":2},
              "visual":{"texture":"hidden.png","source":{"w":0,"h":0},"attachPoint":{"x":0,"y":0}},
              "mounts":{}}},"npcPresets":{}}
            """)!.AsObject();
        var legacy = GunsmithPackage.Read(data, false);
        Assert.Equal("boost_item", legacy.Parts["upgrade"].Identifier);
        Assert.Equal("Ergonomics=2.0000", GunsmithSelection.Stats(legacy.Parts.Values));
        Assert.Empty(legacy.Parts["upgrade"].Mounts);
    }

    [Fact]
    public void LegacyOverrideCannotReplaceXmlAndUnreachableBindingsAreReported()
    {
        var xml = Example();
        xml.Descendants("QuickSlotBinding").Single().SetAttributeValue("key", "missing");
        var legacy = GunsmithPackage.Read(JsonNode.Parse("""
            {"id":"fallback","override":true,"parts":{"example_scope":{"type":"sight","provides":["example_optic"],
              "nameKey":"legacy","item":{"identifier":"wrong_item"}}}}
            """)!.AsObject(), false);
        var catalog = new GunsmithCatalog([GunsmithPackage.Parse(xml), legacy]);
        Assert.Equal("scope", catalog.Parts["example_scope"].Identifier);
        Assert.Contains(catalog.Errors(), message => message.Contains("unreachable quick key missing"));
    }

    [Theory]
    [InlineData("Source", "w", "0")]
    [InlineData("Visual", "scale", "-1")]
    [InlineData("QuickSlotBinding", "slot", "256")]
    [InlineData("Mount", "path", "bad/path")]
    [InlineData("Stats", "Ergonomics", "NaN")]
    [InlineData("Stats", "UnknownStat", "1")]
    public void MalformedXmlIsRejected(string element, string key, string value)
    {
        var xml = Example();
        xml.Descendants(element).First().SetAttributeValue(key, value);
        Assert.Throws<InvalidDataException>(() => GunsmithPackage.Parse(xml));
    }

    [Fact]
    public void OfficialNetworkMessagesRoundTrip()
    {
        static void RoundTrip<T>(T data) where T : INetSerializableStruct
        {
            var message = new ReadWriteMessage();
            data.Write(message);
            message.BitPosition = 0;
            Assert.Equal(data, INetSerializableStruct.Read<T>(message));
        }
        RoundTrip(new ChangePart(15, 43, Slot, "example_scope"));
        RoundTrip(new StateRequest(15));
        RoundTrip(new PartState(15, new GunsmithCatalog([GunsmithPackage.Parse(Example())]).Create(Rifle)!.Encode()));
    }
}
