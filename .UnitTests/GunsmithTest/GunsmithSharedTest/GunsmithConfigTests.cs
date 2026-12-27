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
    private const string Slot = "top";
    private static XElement Example() => XElement.Load(Path.Combine(AppContext.BaseDirectory, "Gunsmith.xml"));

    [Fact]
    public void CompactXmlExpandsFileDefaultsAndMountsInOrderWithoutChangingTheSource()
    {
        var xml = XElement.Parse("""
            <GunsmithConfig package="demo" localizationPrefix="custom">
              <Part id="a">
                <Visual source="1, 2,30,40" attachPoint="-1.5,2" />
                <Mount id="before" accepts="first" />
                <UseMounts template="rails" />
                <Mount id="after" accepts="last" />
              </Part>
              <Part id="b" category="stock" tags="other" nameKey="entityname.stock" item="real_stock" muzzleOffset="4,5">
                <Visual texture="b.png" order="14" scale="1" source="0,0,20,22" relativeOffset="1,2" />
                <UseMounts template="rails" />
              </Part>
              <Part id="c" localizationPrefix="local" virtual="true" />
              <Defaults category="handguard" tags="a,b">
                <Visual texture="sheet.png" order="10" scale="0.5" />
              </Defaults>
              <MountTemplate id="rails">
                <Mount id="left" accepts="accessory" anchor="0,0" quick="rail" />
                <Mount id="right" accepts="accessory" />
              </MountTemplate>
            </GunsmithConfig>
            """);
        var original = new XElement(xml);
        var parts = GunsmithPackage.Parse(xml).Parts;
        Assert.True(XNode.DeepEquals(original, xml));
        var a = parts["a"];
        Assert.Equal(("custom.part.a", "a", "handguard"), (a.DisplayKey(_ => true), a.Identifier, a.Category));
        Assert.Equal(["a", "b"], a.Tags);
        Assert.Equal(new GunsmithPackage.Visual("sheet.png", new(1, 2, 30, 40), new(-1.5f, 2), null, 10, 0.5f), a.Visual);
        Assert.Equal(["before", "left", "right", "after"], a.Mounts.Select(m => m.Path));
        Assert.Equal(new GunsmithPackage.XY(0, 0), a.Mounts[1].Anchor);
        Assert.Null(a.Mounts[2].Anchor);
        var b = parts["b"];
        Assert.Equal(("entityname.stock", "real_stock", "stock"), (b.DisplayKey(_ => false), b.Identifier, b.Category));
        Assert.Equal("other", Assert.Single(b.Tags));
        Assert.Equal(new GunsmithPackage.Visual("b.png", new(0, 0, 20, 22), null, new(1, 2), 14), b.Visual);
        Assert.Equal("rail", b.Mounts[0].Quick!.Key);
        Assert.Equal(new GunsmithPackage.XY(4, 5), b.QuickAttachmentTransform!.MuzzleOutletOffset);
        Assert.True(parts["c"].Item!.Virtual);
        Assert.Null(parts["c"].Visual);
        Assert.Equal("local.part.c", parts["c"].DisplayKey(_ => false));
        var other = GunsmithPackage.Parse(XElement.Parse("""
            <GunsmithConfig package="demo"><Part id="d" tags="tag" /></GunsmithConfig>
            """)).Parts["d"];
        Assert.Equal("demo.gunsmith.part.d", other.DisplayKey(_ => true));
        Assert.Equal("d", other.Identifier);
        Assert.Equal("entityname.d", other.DisplayKey(_ => false));
    }

    [Fact]
    public void WeaponRootContributesStatsAndScaledCoordinatesWithoutAnInstalledRoot()
    {
        var xml = Example();
        var weapon = xml.Element("Weapon")!;
        weapon.Add(XElement.Parse("""<Preview />"""), XElement.Parse("""<Inventory offset="-4,0" />"""),
            XElement.Parse("""<World offset="2,-3" />"""), XElement.Parse("""<Stats Ergonomics="7" />"""));
        weapon.Element("QuickSlot")!.Add(new XAttribute("rotation", 25), new XAttribute("itemPosOffset", "-4,5"));
        var visual = weapon.Element("Visual")!;
        visual.Attribute("attachPoint")!.Remove();
        visual.Add(new XAttribute("relativeOffset", "5,10"), new XAttribute("scale", "0.5"));
        var state = new GunsmithCatalog([GunsmithPackage.Parse(xml)]).Create(Rifle)!;
        Assert.Empty(state.Installed);
        Assert.Equal(new Vector2(100, 17), state.Anchor(Slot));
        Assert.Equal(0, state.Weapon.Preview.Padding);
        Assert.Equal(new GunsmithPackage.XY(-4, 0), state.Weapon.Inventory.Offset);
        Assert.Equal(new GunsmithPackage.XY(2, -3), state.Weapon.World.Offset);
        var slot = Assert.Single(state.QuickSlots());
        Assert.Equal(new GunsmithPackage.XY(-4, 5), slot.Binding.ItemPosOffset);
        Assert.Equal(25, slot.Binding.Rotation);
        Assert.True(state.ApplyPreset("example_marksman"));
        Assert.Contains("Ergonomics=4.0000", state.TotalStats);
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
    [InlineData("<Item identifier='old' />")]
    [InlineData("<Mount id='x' accepts='a' partType='old' />")]
    [InlineData("<Mount id='x' accepts='a'><Quick key='old' /></Mount>")]
    [InlineData("<Defaults /><Defaults />")]
    [InlineData("<Defaults typo='x' />")]
    [InlineData("<Defaults><Visual source='0,0,1,1' /></Defaults>")]
    [InlineData("<MountTemplate id='x'><UseMounts template='x' /></MountTemplate>")]
    [InlineData("<MountTemplate id='ok'><Mount id='other' accepts='y' /></MountTemplate>")]
    [InlineData("<UseMounts template='missing' />")]
    [InlineData("<UseMounts template='ok' /><UseMounts template='ok' />")]
    [InlineData("<Mount id='x' accepts='y' anchor='1,2'><Anchor x='1' y='2' /></Mount>")]
    [InlineData("<Mount id='x' accepts='y' anchor='1,2,3' />")]
    [InlineData("<Mount id='x' accepts='y' anchor='1,' />")]
    [InlineData("<Mount id='x' accepts='y' anchor='1,NaN' />")]
    [InlineData("<Mount id='x' accepts='y' anchor='1,Infinity' />")]
    [InlineData("<Visual texture='x' source='1,2' attachPoint='0,0' />")]
    [InlineData("<Visual texture='x' source='0,0,1,1' attachPoint='0,0' relativeOffset='0,0' />")]
    public void InvalidShorthandIsRejected(string fragment)
    {
        var xml = XElement.Parse("""
            <GunsmithConfig package="test">
              <MountTemplate id="ok"><Mount id="x" accepts="x" /></MountTemplate>
              <Part id="part" tags="tag" />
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
        Assert.Equal("entityname.scope", catalog.Parts["example_scope"].DisplayKey(_ => false));
        Assert.Equal(12, catalog.Weapons[Rifle].Preview.Padding);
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
        weapon.Add(new XElement("QuickSlot", new XAttribute("key", "side"), new XAttribute("slot", 3)));
        weapon.Add(XElement.Parse("""
            <Mount id="rail" accepts="adapter" />
            """));
        xml.Add(XElement.Parse("""
            <Part id="optional_rail" tags="adapter" virtual="true">
              <Mount id="side" accepts="example_optic" quick="side" />
              <Mount id="large" accepts="large" quick="optic" />
            </Part>
            """));
        xml.Add(XElement.Parse("""<Part id="dummy" tags="large" virtual="true" />"""));
        xml.Add(XElement.Parse("""<Part id="unused" tags="other" item="wrong" />"""));
        var addon = GunsmithPackage.Parse(XElement.Parse("""
            <GunsmithConfig package="extra">
              <Part id="large_optic" tags="large" item="big_scope" />
              <Part id="duplicate" tags="large" item="scope" />
              <Part id="other" tags="unrelated,large" category="grip" item="grip" />
            </GunsmithConfig>
            """));
        var local = new GunsmithCatalog([GunsmithPackage.Parse(xml), addon]);
        Assert.Equal("scope", local.QuickSlotItems(local.Weapons[Rifle])[2]);
        xml.SetAttributeValue("imports", "extra");
        var shared = new GunsmithCatalog([GunsmithPackage.Parse(xml), addon]);
        Assert.Empty(shared.Errors());
        var slots = shared.QuickSlotItems(shared.Weapons[Rifle]);
        Assert.Equal(2, slots.Count);
        Assert.Equal("big_scope,grip,scope", slots[2]);
        Assert.Equal("scope", slots[3]);
    }

    [Fact]
    public void ExplicitRemovalOfDefaultSurvivesV1Save()
    {
        var xml = Example();
        xml.Descendants("Mount").Single().SetAttributeValue("required", true);
        xml.Descendants("Mount").Single().SetAttributeValue("default", "example_scope");
        var catalog = new GunsmithCatalog([GunsmithPackage.Parse(xml)]);
        var state = catalog.Create(Rifle)!;
        Assert.False(state.MissingRequired);
        state.Replace(Slot, null);
        var saved = state.Encode();
        Assert.Contains("__empty", saved);
        Assert.DoesNotContain("receiver", saved);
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
        xml.Element("Weapon")!.Add(XElement.Parse("""<Mount id="base" accepts="base" default="body" />"""));
        xml.Add(XElement.Parse("""<Part id="body" tags="base" virtual="true" />"""));
        var addon = GunsmithPackage.Parse(XElement.Parse("""
            <GunsmithConfig package="other">
              <Conflict a="tall" b="base" />
              <Part id="other_sight" tags="example_optic,tall" item="other_item" />
            </GunsmithConfig>
            """));
        var local = new GunsmithCatalog([addon, GunsmithPackage.Parse(xml)]).Create(Rifle)!;
        Assert.False(local.Accepts(Slot, "other_sight", out _));
        Assert.DoesNotContain("other_item", local.Config.Recipes(local.Weapon).Keys);
        Assert.False(local.Config.Conflict(addon.Parts["other_sight"], local.At("base")!, local.Weapon));
        xml.SetAttributeValue("imports", "other");
        var shared = new GunsmithCatalog([addon, GunsmithPackage.Parse(xml)]).Create(Rifle)!;
        Assert.True(shared.Accepts(Slot, "other_sight", out var part));
        Assert.True(shared.Conflicts(Slot, part!));
        Assert.True(shared.Config.Conflict(part!, shared.At("base")!));
    }

    [Fact]
    public void MultipleFilesShareHeadersAndTemplatesButKeepDefaultsLocal()
    {
        var first = XElement.Parse("""
            <GunsmithConfig imports="alpha,beta">
              <Defaults tags="adapter" virtual="true" />
              <Weapon id="gun" canvas="30,60" rootSocket="1,2"><UseMounts template="rails" /></Weapon>
              <Part id="rail"><UseMounts template="rails" /></Part>
            </GunsmithConfig>
            """);
        var entry = XElement.Parse("""
            <GunsmithConfig package="shared" imports="beta,alpha" localizationPrefix="demo" override="true">
              <MountTemplate id="rails"><Mount id="side" accepts="optic" default="scope" /></MountTemplate>
              <Part id="scope" tags="optic,light" />
            </GunsmithConfig>
            """);
        var other = XElement.Parse("""
            <GunsmithConfig package="other">
              <MountTemplate id="rails"><Mount id="other" accepts="other" /></MountTemplate>
            </GunsmithConfig>
            """);
        var groups = GunsmithPackage.GroupFiles("My Mod", [first, entry, other]).ToArray();
        Assert.Equal(["shared", "other"], groups.Select(g => g.Key));
        var package = GunsmithPackage.Parse(groups[0].Key, groups[0]);
        Assert.Equal("demo", package.Prefix);
        Assert.True(package.Override);
        Assert.True(package.Parts["rail"].Item!.Virtual);
        Assert.Equal("optic", package.Parts["scope"].Category);
        Assert.Equal("scope", package.Parts["scope"].Identifier);
        Assert.Equal("side", Assert.Single(package.Parts["rail"].Mounts).Path);
        var catalog = new GunsmithCatalog([package]);
        Assert.Empty(catalog.Errors());
        Assert.Equal("scope", catalog.Create("gun")!.At("side")?.Id);
        Assert.Equal("my_mod", Assert.Single(GunsmithPackage.GroupFiles("My Mod", [first, new("GunsmithConfig")])).Key);
        Assert.Throws<InvalidDataException>(() => GunsmithPackage.Parse("shared", [first]));
    }

    [Theory]
    [InlineData("imports", "a", "b")]
    [InlineData("override", "true", "false")]
    [InlineData("localizationPrefix", "a", "b")]
    public void ConflictingPackageHeadersAreRejected(string key, string a, string b)
    {
        XElement File(string value) => new("GunsmithConfig", new XAttribute(key, value));
        Assert.Throws<InvalidDataException>(() => GunsmithPackage.Parse("demo", [File(a), File(b)]));
        Assert.Equal("demo", GunsmithPackage.Parse("demo", [File(a), File(a)]).Id);
    }

    [Fact]
    public void RequiredOnlyAppliesToLiveMountsAndAnEmptyPlaceholderCounts()
    {
        var xml = XElement.Parse("""
            <GunsmithConfig>
              <Weapon id="gun" canvas="10,5" rootSocket="2,1">
                <Mount id="upper" accepts="body" default="upper_part" />
              </Weapon>
              <Part id="upper_part" tags="body">
                <Mount id="barrel" accepts="pipe" required="true" empty="cap" />
              </Part>
              <Part id="cap" tags="pipe" virtual="true" />
            </GunsmithConfig>
            """);
        var state = new GunsmithCatalog([GunsmithPackage.Parse(xml)]).Create("gun")!;
        Assert.True(state.MissingRequired);
        Assert.True(state.Required("upper/barrel"));
        Assert.True(state.Accepts("upper/barrel", GunsmithSelection.Empty, out var cap));
        state.Replace("upper/barrel", cap);
        Assert.False(state.MissingRequired);
        state.Replace("upper", null);
        Assert.False(state.Required("upper/barrel"));
        Assert.False(state.MissingRequired);
        Assert.False(state.Valid("/upper"));
    }

    [Fact]
    public void UniqueAndExcludesApplyToBothSocketsPresetsAndSaves()
    {
        var xml = XElement.Parse("""
            <GunsmithConfig>
              <Weapon id="gun" canvas="10,5" rootSocket="2,1">
                <Mount id="a" accepts="chip" />
                <Mount id="b" accepts="chip" />
              </Weapon>
              <Part id="boost" tags="chip" unique="true" />
              <Part id="other" tags="chip" excludes="boost" />
              <NpcPreset id="duplicate" weapon="gun">
                <Install path="a" part="boost" /><Install path="b" part="boost" />
              </NpcPreset>
            </GunsmithConfig>
            """);
        var catalog = new GunsmithCatalog([GunsmithPackage.Parse(xml)]);
        var state = catalog.Create("gun")!;
        Assert.False(state.ApplyPreset("duplicate"));
        Assert.Empty(state.Installed);
        var boost = catalog.Parts["boost"];
        var other = catalog.Parts["other"];
        Assert.True(catalog.Conflict(boost, other));
        Assert.True(catalog.Conflict(other, boost));
        Assert.False(catalog.Conflict(other, other));
        state.Restore("""{"v":1,"parts":{"a":"boost","b":"boost"}}""");
        Assert.Same(boost, Assert.Single(state.Installed).Value);
        Assert.True(state.Conflicts("b", boost));
        Assert.False(state.Conflicts("a", boost));
    }

    [Fact]
    public void LocalizationUsesExplicitKeysThenTranslatedKeysThenFallbacks()
    {
        var xml = Example();
        var mount = xml.Descendants("Mount").Single();
        var state = new GunsmithCatalog([GunsmithPackage.Parse(xml)]).Create(Rifle)!;
        var scope = state.Config.Parts["example_scope"];
        Assert.Equal("example.gunsmith.part.example_scope", scope.DisplayKey(_ => true));
        Assert.Equal("entityname.scope", scope.DisplayKey(_ => false));
        Assert.Equal("example.gunsmith.slot.top", state.SlotName(Slot, _ => true));
        Assert.Equal("example.gunsmith.slot.top", state.SlotName(Slot, _ => false));
        Assert.Equal("example.gunsmith.path.top", state.SlotName(Slot, key => key.Contains(".path.")));
        Assert.Equal("example.gunsmith.category.sight", state.CategoryName("sight", _ => false));
        Assert.Equal("example.gunsmith.category.sight", state.CategoryName("sight", _ => true));
        Assert.Equal("example.gunsmith.slot.sight", state.CategoryName("sight", key => !key.Contains(".category.")));
        Assert.Equal("example.gunsmith.path.sight", state.CategoryName("sight", key => key.Contains(".path.")));
        mount.SetAttributeValue("nameKey", "custom.slot");
        mount.SetAttributeValue("quickNameKey", "custom.quick");
        xml.Element("Part")!.SetAttributeValue("nameKey", "custom.part");
        state = new GunsmithCatalog([GunsmithPackage.Parse(xml)]).Create(Rifle)!;
        Assert.Equal("custom.part", state.Config.Parts["example_scope"].DisplayKey(_ => false));
        Assert.Equal("custom.slot", state.SlotName(Slot, _ => true));
        Assert.Equal("custom.quick", Assert.Single(state.QuickSlots()).Name);
    }

    [Fact]
    public void LegacyRootsTypeChecksGroupsQuickSlotsAndTagsRemainIndependent()
    {
        var legacy = GunsmithPackage.Read(JsonNode.Parse("""
            {"id":"legacy","weaponTags":["legacygun"],"platforms":{"rifle":{"canvas":{"w":40,"h":20},
              "rootSlots":[{"path":"receiver","hidden":true}],"requiredSlots":["top"],"pathNameKeys":{"top":"old.slot"}}},
             "weapons":{"old":{"platform":"rifle","roots":{"receiver":{"part":"body","socket":{"x":2,"y":3}}},
              "quickSlotBindings":{"optic":{"slot":1}}}},
             "parts":{"body":{"type":"receiver","nameKey":"body","provides":["base"],"groups":["fixed"],
               "mounts":[{"path":"top","partType":"sight","accepts":["optic"],"anchor":{"x":3,"y":4},
                 "quick":{"key":"optic","showWhenContained":["glass"]}}]},
              "sight":{"type":"sight","nameKey":"sight","provides":["optic"],"item":{"identifier":"glass"}},
              "wrong":{"type":"top","nameKey":"wrong","provides":["optic"],"groups":["wrong"]}},
             "exclusiveGroups":{"wrong":["fixed"]}}
            """)!.AsObject(), false);
        var catalog = new GunsmithCatalog([legacy]);
        Assert.Empty(catalog.Errors());
        var state = catalog.Create("old")!;
        Assert.Equal("legacygun", Assert.Single(legacy.WeaponTags));
        Assert.True(state.MissingRequired);
        Assert.False(state.Accepts("top", "sight", out _));
        Assert.False(state.Accepts("receiver/top", "wrong", out _));
        Assert.True(state.Accepts("receiver/top", "sight", out var sight));
        Assert.True(state.Conflicts("receiver/top", catalog.Parts["wrong"]));
        state.Replace("receiver/top", sight);
        Assert.False(state.MissingRequired);
        var slot = Assert.Single(state.QuickSlots());
        Assert.Equal("old.slot", slot.Name);
        Assert.Equal("glass", Assert.Single(slot.Visible!));
        Assert.Equal(new Vector2(5, 7), slot.Anchor);
        Assert.Contains("receiver/top", state.Encode());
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
        xml.Descendants("QuickSlot").Single().SetAttributeValue("key", "missing");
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
    [InlineData("QuickSlot", "slot", "256")]
    [InlineData("Mount", "id", "bad/path")]
    [InlineData("Weapon", "canvas", "0,44")]
    [InlineData("Weapon", "rootSocket", "0,NaN")]
    [InlineData("Weapon", "platform", "old")]
    [InlineData("Part", "virtual", "true")]
    [InlineData("Part", "tags", ",")]
    [InlineData("Part", "muzzleOffset", "Infinity,0")]
    [InlineData("Part", "type", "old")]
    [InlineData("GunsmithConfig", "weaponTags", "old")]
    [InlineData("Stats", "Ergonomics", "NaN")]
    [InlineData("Stats", "UnknownStat", "1")]
    public void MalformedXmlIsRejected(string element, string key, string value)
    {
        var xml = Example();
        xml.DescendantsAndSelf(element).First().SetAttributeValue(key, value);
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
