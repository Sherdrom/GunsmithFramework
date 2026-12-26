using System.Text.Json;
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
    public void CompactXmlExpandsFileDefaultsAndMountsInOrderWithoutChangingTheSource()
    {
        var xml = XElement.Parse("""
            <GunsmithConfig id="demo" localizationPrefix="custom" autoBindItems="true">
              <Part id="a">
                <Visual source="1, 2,30,40" attachPoint="-1.5,2" />
                <Mount path="before" accepts="first" />
                <UseMounts template="rails" />
                <Mount path="after" accepts="last" />
              </Part>
              <Part id="b" type="stock" provides="other" nameKey="entityname.stock">
                <Item identifier="real_stock" />
                <Visual texture="b.png" order="14" scale="1" source="0,0,20,22" relativeOffset="1,2" />
                <UseMounts template="rails" />
                <QuickAttachmentTransform muzzleOutletOffset="4,5" />
              </Part>
              <Part id="c" localizationPrefix="local"><Item virtual="true" /></Part>
              <Defaults type="handguard" provides="a,b">
                <Visual texture="sheet.png" order="10" scale="0.5" />
              </Defaults>
              <MountTemplate id="rails">
                <Mount path="left" accepts="accessory" anchor="0,0"><Quick key="rail" /></Mount>
                <Mount path="right" accepts="accessory" />
              </MountTemplate>
            </GunsmithConfig>
            """);
        var original = new XElement(xml);
        var parts = GunsmithPackage.Parse(xml).Parts;
        Assert.True(XNode.DeepEquals(original, xml));
        var a = parts["a"];
        Assert.Equal(("custom.part.a", "a", "handguard"), (a.NameKey, a.Identifier, a.Type));
        Assert.Equal(["a", "b"], a.Provides);
        Assert.Equal(new GunsmithPackage.Visual("sheet.png", new(1, 2, 30, 40), new(-1.5f, 2), null, 10, 0.5f), a.Visual);
        Assert.Equal(["before", "left", "right", "after"], a.Mounts.Select(m => m.Path));
        Assert.Equal(new GunsmithPackage.XY(0, 0), a.Mounts[1].Anchor);
        Assert.Null(a.Mounts[2].Anchor);
        var b = parts["b"];
        Assert.Equal(("entityname.stock", "real_stock", "stock"), (b.NameKey, b.Identifier, b.Type));
        Assert.Equal("other", Assert.Single(b.Provides));
        Assert.Equal(new GunsmithPackage.Visual("b.png", new(0, 0, 20, 22), null, new(1, 2), 14), b.Visual);
        Assert.Equal("rail", b.Mounts[0].Quick!.Key);
        Assert.Equal(new GunsmithPackage.XY(4, 5), b.QuickAttachmentTransform!.MuzzleOutletOffset);
        Assert.True(parts["c"].Item!.Virtual);
        Assert.Null(parts["c"].Visual);
        Assert.Equal("local.part.c", parts["c"].NameKey);
        var other = GunsmithPackage.Parse(XElement.Parse("""
            <GunsmithConfig id="demo"><Part id="d" type="part" provides="tag" /></GunsmithConfig>
            """)).Parts["d"];
        Assert.Equal("demo.gunsmith.part.d", other.NameKey);
        Assert.Null(other.Item);
    }

    [Fact]
    public void CompactWeaponCoordinatesMatchChildElements()
    {
        var xml = Example();
        var weapon = xml.Element("Weapon")!;
        weapon.Add(XElement.Parse("""<Preview offset="0,1" />"""), XElement.Parse("""<Inventory offset="-4,0" />"""),
            XElement.Parse("""<World offset="2,-3" />"""));
        weapon.Element("QuickSlotBinding")!.Add(new XAttribute("anchor", "2,3"), new XAttribute("itemPosOffset", "-4,5"));
        var compact = GunsmithPackage.Parse(xml);
        foreach (var attr in xml.Descendants().Attributes().Where(a => a.Name.LocalName is
            "socket" or "offset" or "source" or "attachPoint" or "anchor" or "itemPosOffset").ToArray())
        {
            var name = attr.Name.LocalName;
            attr.Parent!.Add(new XElement(char.ToUpperInvariant(name[0]) + name[1..],
                "xywh".Zip(attr.Value.Split(','), (key, value) => new XAttribute(key.ToString(), value))));
            attr.Remove();
        }
        var original = GunsmithPackage.Parse(xml);
        Assert.Equal(JsonSerializer.Serialize(original), JsonSerializer.Serialize(compact));
    }

    [Fact]
    public void XmlConveniencesDoNotChangeLegacyBindingsOrNames()
    {
        var data = JsonNode.Parse("""
            {"id":"demo","autoBindItems":true,"parts":{"old":{"type":"part","nameKey":"legacy.key","provides":["tag"]}}}
            """)!.AsObject();
        var part = GunsmithPackage.Read(data, false).Parts["old"];
        Assert.Equal("legacy.key", part.NameKey);
        Assert.Null(part.Item);
        data["parts"]!["old"]!.AsObject().Remove("nameKey");
        Assert.Throws<InvalidDataException>(() => GunsmithPackage.Read(data, false));
    }

    [Theory]
    [InlineData("<Defaults /><Defaults />")]
    [InlineData("<Defaults typo='x' />")]
    [InlineData("<Defaults><Visual source='0,0,1,1' /></Defaults>")]
    [InlineData("<MountTemplate id='x'><UseMounts template='x' /></MountTemplate>")]
    [InlineData("<MountTemplate id='x'><Mount /></MountTemplate><MountTemplate id='x'><Mount /></MountTemplate>")]
    [InlineData("<UseMounts template='missing' />")]
    [InlineData("<UseMounts template='ok' /><UseMounts template='ok' />")]
    [InlineData("<Mount path='x' accepts='y' anchor='1,2'><Anchor x='1' y='2' /></Mount>")]
    [InlineData("<Mount path='x' accepts='y' anchor='1,2,3' />")]
    [InlineData("<Mount path='x' accepts='y' anchor='1,' />")]
    [InlineData("<Mount path='x' accepts='y' anchor='1,NaN' />")]
    [InlineData("<Mount path='x' accepts='y' anchor='1,Infinity' />")]
    [InlineData("<Visual texture='x' source='1,2' attachPoint='0,0' />")]
    [InlineData("<Visual texture='x' source='0,0,1,1' attachPoint='0,0' relativeOffset='0,0' />")]
    public void InvalidShorthandIsRejected(string fragment)
    {
        var xml = XElement.Parse("""
            <GunsmithConfig id="test">
              <MountTemplate id="ok"><Mount path="x" accepts="x" /></MountTemplate>
              <Part id="part" type="type" provides="tag" />
            </GunsmithConfig>
            """);
        var parent = fragment.StartsWith("<Defaults") || fragment.StartsWith("<MountTemplate") ? xml : xml.Element("Part")!;
        parent.Add(XElement.Parse($"<Wrapper>{fragment}</Wrapper>").Elements());
        Assert.Throws<InvalidDataException>(() => GunsmithPackage.Parse(xml));
    }

    [Fact]
    public void XmlExampleBuildsQuickSlotCatalogAndNpcPresetWithoutLua()
    {
        var catalog = new GunsmithCatalog([GunsmithPackage.Parse(Example())]);
        Assert.Empty(catalog.Errors());
        Assert.Equal("example.gunsmith.part.example_receiver", catalog.Parts["example_receiver"].NameKey);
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
    public void QuickItemsIncludeAlternativeParentsAndRespectBindingsAndImports()
    {
        var xml = Example();
        var weapon = xml.Element("Weapon")!;
        weapon.Add(new XElement("QuickSlotBinding", new XAttribute("key", "side"), new XAttribute("slot", 3)));
        var receiver = xml.Elements("Part").First();
        receiver.Add(XElement.Parse("""
            <Mount path="rail" accepts="adapter" />
            """));
        xml.Add(XElement.Parse("""
            <Part id="optional_rail" type="rail" nameKey="rail" provides="adapter">
              <Item virtual="true" />
              <Mount path="side" partType="sight" accepts="example_optic"><Quick key="side" /></Mount>
              <Mount path="large" partType="sight" accepts="large"><Quick key="optic" /></Mount>
            </Part>
            """));
        xml.Add(XElement.Parse("""
            <Part id="dummy" type="sight" nameKey="dummy" provides="large"><Item virtual="true" /></Part>
            """));
        xml.Add(XElement.Parse("""
            <Part id="unused" type="sight" nameKey="unused" provides="other"><Item identifier="wrong" /></Part>
            """));
        var addon = GunsmithPackage.Parse(XElement.Parse("""
            <GunsmithConfig id="extra">
              <Part id="large_optic" type="sight" nameKey="extra" provides="large"><Item identifier="big_scope" /></Part>
              <Part id="duplicate" type="sight" nameKey="duplicate" provides="large"><Item identifier="scope" /></Part>
              <Part id="other" type="grip" nameKey="other" provides="large"><Item identifier="grip" /></Part>
            </GunsmithConfig>
            """));
        var local = new GunsmithCatalog([GunsmithPackage.Parse(xml), addon]);
        Assert.Equal("scope", local.QuickSlotItems(local.Weapons[Rifle])[2]);
        xml.SetAttributeValue("imports", "extra");
        var shared = new GunsmithCatalog([GunsmithPackage.Parse(xml), addon]);
        Assert.Empty(shared.Errors());
        var slots = shared.QuickSlotItems(shared.Weapons[Rifle]);
        Assert.Equal(2, slots.Count);
        Assert.Equal("big_scope,scope", slots[2]);
        Assert.Equal("scope", slots[3]);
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
    [InlineData("Visual", "source", "254,2,0,55")]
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
