using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Xml.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using GunsmithFramework;
using HarmonyLib;
using Xunit;

namespace GunsmithFramework.Tests;

public sealed class GunsmithQuickSlotCapacityTests : IDisposable
{
    public GunsmithQuickSlotCapacityTests() => AssemblyLoadContext.Default.Resolving += ResolveGameDependency;
    public void Dispose() => AssemblyLoadContext.Default.Resolving -= ResolveGameDependency;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExistingRailSlotsActivateCustomAttachmentsWithOrWithoutExpansion(bool hasStockSlot)
    {
        XElement root = XElement.Parse("""
            <Item>
              <GunsmithData quickslotstart="2" />
              <ItemContainer capacity="1">
                <Containable items="556mag" setactive="false" />
                <SubContainer capacity="1"><Containable tags="deep_grip" hide="true" /></SubContainer>
                <SubContainer capacity="1"><Containable items="flashlight,deep_laser" hide="true" itempos="30,6" /></SubContainer>
                <SubContainer capacity="1"><Containable items="flashlight,deep_laser" hide="true" itempos="30,6" /></SubContainer>
                <SubContainer capacity="1"><Containable items="holographic_sight" /></SubContainer>
                <SubContainer capacity="1"><Containable tags="deep_muzzle_short" /></SubContainer>
              </ItemContainer>
            </Item>
            """);
        XElement container = root.Element("ItemContainer")!;
        if (hasStockSlot) { container.Add(new XElement("SubContainer", new XAttribute("capacity", 1))); }
        XElement magazine = new(container.Element("Containable")!);
        XElement lowerRail = new(container.Element("SubContainer")!);
        Item weapon = Weapon("deep_hk416");
        GunsmithQuickSlotCapacityPatch.RegisterQuickSlotCapacity("deep_hk416", 6, "deep_accessory");

        try
        {
            XElement configured = Apply(container, weapon);
            Assert.True(XNode.DeepEquals(magazine, configured.Element("Containable")));
            XElement[] slots = configured.Elements("SubContainer").ToArray();
            Assert.Equal(6, slots.Length);
            Assert.True(XNode.DeepEquals(lowerRail, slots[0]));
            foreach (XElement rail in slots.Skip(1).Take(2))
            {
                XElement original = rail.Elements("Containable").First();
                Assert.Equal("flashlight,deep_laser", (string?)original.Attribute("items"));
                Assert.Equal("30,6", (string?)original.Attribute("itempos"));
                Assert.Equal("true", (string?)original.Attribute("setactive"));
                XElement fallback = Assert.Single(rail.Elements("Containable"), c => (string?)c.Attribute("tags") == "deep_accessory");
                RelatedItem rule = RelatedItem.Load(new ContentXElement(null, fallback), returnEmpty: false, parentDebugName: "HK416 rail");
                Assert.True(rule.SetActive);
                Assert.Contains("deep_accessory".ToIdentifier(), rule.Identifiers);
            }
            Assert.True(XNode.DeepEquals(configured, Apply(container, weapon)));
        }
        finally
        {
            GunsmithQuickSlotCapacityPatch.Reset();
        }
    }

    [Fact]
    public void EachQuickSlotUsesOnlyItsOwnItemsWithoutChangingThePrefab()
    {
        var root = XElement.Parse("""
            <Item>
              <GunsmithData />
              <ItemContainer capacity="1">
                <Containable items="magazine" />
                <SubContainer capacity="2" maxstacksize="1">
                  <Containable items="vanilla" itempos="30,6"><StatusEffect /></Containable>
                </SubContainer>
              </ItemContainer>
            </Item>
            """);
        var source = root.Element("ItemContainer")!;
        var original = new XElement(source);
        var weapon = Weapon("rifle");
        try
        {
            GunsmithQuickSlotCapacityPatch.RegisterQuickSlotCapacity("rifle", 3, "broad_tag",
                new Dictionary<int, string> { [1] = "a,b", [2] = "scope", [3] = "stock" });
            var configured = Apply(source, weapon);
            Assert.True(XNode.DeepEquals(original, source));
            Assert.True(XNode.DeepEquals(original.Element("Containable"), configured.Element("Containable")));
            var slots = configured.Elements("SubContainer").ToArray();
            Assert.Equal(3, slots.Length);
            Assert.All(slots, s => Assert.Equal(1, (int)s.Attribute("capacity")!));
            Assert.All(slots.Take(2), s => Assert.NotNull(s.Element("Containable")!.Element("StatusEffect")));
            Assert.Equal(new[] { "a,b", "scope", "stock" },
                slots.Select(s => (string?)s.Elements("Containable").Last().Attribute("items")));
            Assert.Empty(configured.Descendants("Containable").Attributes("tags"));
            var stock = RelatedItem.Load(new ContentXElement(null, slots[2].Element("Containable")!), false, "stock");
            Assert.True(stock.SetActive);
            Assert.Equal("stock".ToIdentifier(), Assert.Single(stock.Identifiers));
            Assert.True(GunsmithQuickSlotCapacityPatch.IsInjectedQuickSlot("rifle", 3));

            root.Element("GunsmithData")!.SetAttributeValue("quickslotitems", "custom");
            Assert.Equal("custom", (string?)Apply(source, weapon).Elements("SubContainer").Last().Element("Containable")!.Attribute("items"));
            GunsmithQuickSlotCapacityPatch.Reset();
            Assert.True(XNode.DeepEquals(original, Apply(source, weapon)));
        }
        finally
        {
            GunsmithQuickSlotCapacityPatch.Reset();
        }
    }

    [Fact]
    public void MissingBindingDoesNotCreateAnUnrestrictedContainer()
    {
        var container = XElement.Parse("<ItemContainer capacity='1' />");
        var weapon = Weapon("rifle");
        try
        {
            GunsmithQuickSlotCapacityPatch.RegisterQuickSlotCapacity("rifle", 2, "",
                new Dictionary<int, string> { [2] = "scope" });
            var slots = Apply(container, weapon).Elements("SubContainer").ToArray();
            Assert.Equal(2, slots.Length);
            Assert.Equal(GunsmithSelection.Empty, (string?)slots[0].Element("Containable")!.Attribute("items"));
            Assert.Equal("scope", (string?)slots[1].Element("Containable")!.Attribute("items"));
        }
        finally
        {
            GunsmithQuickSlotCapacityPatch.Reset();
        }
    }

    [Fact]
    public void UnregisteredContainerRemainsUnchanged()
    {
        XElement container = XElement.Parse("<ItemContainer capacity='1'><SubContainer><Containable items='flashlight' /></SubContainer></ItemContainer>");
        XElement original = new(container);
        Assert.True(XNode.DeepEquals(original, Apply(container)));
    }

    private static Item Weapon(string identifier)
    {
        Item weapon = (Item)RuntimeHelpers.GetUninitializedObject(typeof(Item));
        ItemPrefab prefab = (ItemPrefab)RuntimeHelpers.GetUninitializedObject(typeof(ItemPrefab));
        AccessTools.Field(typeof(Prefab), nameof(Prefab.Identifier)).SetValue(prefab, identifier.ToIdentifier());
        AccessTools.Field(typeof(MapEntity), nameof(MapEntity.Prefab)).SetValue(weapon, prefab);
        return weapon;
    }

    private static XElement Apply(XElement container, Item? weapon = null)
    {
        object?[] args = [weapon, new ContentXElement(null, container)];
        typeof(GunsmithQuickSlotCapacityPatch)
            .GetMethod("InjectGunsmithQuickSubContainers", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, args);
        return ((ContentXElement)args[1]!).Element;
    }

    private static Assembly? ResolveGameDependency(AssemblyLoadContext context, AssemblyName name)
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            string path = Path.Combine(directory.FullName, name.Name + ".dll");
            if (File.Exists(path)) { return context.LoadFromAssemblyPath(path); }
        }
        return null;
    }
}
