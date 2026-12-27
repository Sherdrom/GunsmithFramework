using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Xml.Linq;

namespace GunsmithFramework;

internal sealed partial class GunsmithPackage
{
    public string Id { get; init; } = "";
    public string LocalizationPrefix { get; init; } = "";
    public string[] Imports { get; init; } = [];
    public string[] WeaponTags { get; init; } = [];
    public string[] PartTags { get; init; } = [];
    public bool Override { get; init; }
    public Dictionary<string, Platform> Platforms { get; init; } = [];
    public Dictionary<string, Weapon> Weapons { get; init; } = [];
    public Dictionary<string, Part> Parts { get; init; } = [];
    public Dictionary<string, Preset> NpcPresets { get; init; } = [];
    public Dictionary<string, string[]> ExclusiveGroups { get; init; } = [];
    internal readonly List<(string A, string B)> Conflicts = [];
    internal ContentPackage? Source { get; set; }
    internal bool IsXml { get; private set; }
    internal string Prefix => LocalizationPrefix.Length == 0 ? Id + ".gunsmith" : LocalizationPrefix;
    internal bool Allows(GunsmithPackage other) => other.Id == Id || Imports.Contains(other.Id);

    internal abstract class Definition
    {
        internal GunsmithPackage Owner = null!;
        internal string Id = "";
        public string? LocalizationPrefix { get; init; }
        internal string Prefix => LocalizationPrefix ?? Owner.Prefix;
    }

    internal readonly record struct XY(float X, float Y)
    {
        internal Vector2 Vector => new(X, Y);
        internal bool Finite => float.IsFinite(X) && float.IsFinite(Y);
    }
    internal readonly record struct Rect(int X, int Y, int W, int H)
    {
        public override string ToString() => $"{X},{Y},{W},{H}";
    }
    internal sealed record RootSlot(string Path, bool Hidden);
    internal sealed record Root(string Part, XY Socket);
    internal sealed record Display(float Scale = 1, float Rotation = 0, float Padding = 0, XY Offset = default);
    internal sealed record Quick(string Key, string? NameKey, string[]? ShowWhenContained);
    internal sealed record Binding(int Slot, XY ItemPosOffset, float Rotation, string? Path, string? Key,
        string? NameKey, XY? Anchor, string[]? ShowWhenContained);
    internal sealed record Mount(string Path, string[] Accepts, string? PartType, string? NameKey,
        string? DefaultPart, string? EmptyPart, XY? Anchor, int? VisualOrder, Quick? Quick)
    {
        internal string Type => PartType ?? Path;
        internal bool Required { get; init; }
    }
    internal sealed record ItemInfo(string? Identifier, bool Virtual);
    internal sealed record Visual(string Texture, Rect Source, XY? AttachPoint, XY? RelativeOffset, int Order, float Scale = 1);
    internal sealed record Transform(XY? MuzzleOutletOffset);
    internal sealed class Platform : Definition
    {
        public Rect Canvas { get; init; }
        public RootSlot[] RootSlots { get; init; } = [];
        public string[] RequiredSlots { get; init; } = [];
        public Dictionary<string, string> PathNameKeys { get; init; } = [];
        internal string Name(string path) => PathNameKeys.GetValueOrDefault(path) ?? $"{Prefix}.path.{path}";
    }
    internal abstract class Node : Definition
    {
        public Visual? Visual { get; init; }
        public Dictionary<string, float> Stats { get; init; } = [];
        public Mount[] Mounts { get; init; } = [];
        internal string Texture => Visual is not { } visual ? "" : Owner.Source is { } package
            ? ContentPath.FromRaw(package, visual.Texture).FullPath : visual.Texture;
    }
    internal sealed class Weapon : Node
    {
        internal Rect Canvas { get; init; }
        internal XY RootSocket { get; init; }
        public string Platform { get; init; } = "";
        public Dictionary<string, Root> Roots { get; init; } = [];
        public Display Preview { get; init; } = new(Padding: 12);
        public Display Inventory { get; init; } = new();
        public Display World { get; init; } = new();
        public bool RequiresWorkbench { get; init; }
        public string[]? QuickSlotTags { get; init; }
        public Dictionary<string, Binding> QuickSlotBindings { get; init; } = [];
        public Binding[] QuickSlots { get; init; } = [];
    }
    internal sealed class Part : Node
    {
        public string Type { get; init; } = "";
        public string? NameKey { get; init; }
        public float UiOrder { get; init; }
        public string[] Provides { get; init; } = [];
        public string[] Excludes { get; init; } = [];
        public string[] Groups { get; init; } = [];
        public ItemInfo? Item { get; init; }
        public Transform? QuickAttachmentTransform { get; init; }
        internal string? Identifier => Item?.Identifier;
        internal string[] Tags { get; init; } = [];
        internal string Category { get; init; } = "";
        internal bool Unique { get; init; }

        internal string DisplayKey(Func<string, bool> exists)
        {
            if (NameKey != null) { return NameKey; }
            string key = $"{Prefix}.part.{Id}";
            return Identifier != null && !exists(key) ? $"entityname.{Identifier}" : key;
        }
    }
    internal sealed class Preset : Definition
    {
        public string? Weapon { get; init; }
        public Dictionary<string, string> Parts { get; init; } = [];
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private static bool Key(string? value) => !string.IsNullOrWhiteSpace(value) && value.IndexOfAny(['|', ';', ',', ':', '/', '~', '=']) < 0;

    internal static GunsmithPackage Read(JsonObject data, bool xml)
    {
        // MoonSharp has one empty table for both lists and maps.
        if (!xml) { RemoveEmptyTables(data); }
        var package = data.Deserialize<GunsmithPackage>(xml ? StrictOptions : Options)
            ?? throw new InvalidDataException("Missing Gunsmith package.");
        return Validate(package, xml);
    }

    private static GunsmithPackage Validate(GunsmithPackage package, bool xml)
    {
        static void Require(bool valid, string context)
        {
            if (!valid) { throw new InvalidDataException($"Invalid Gunsmith definition: {context}"); }
        }
        package.IsXml = xml;
        Require(!string.IsNullOrWhiteSpace(package.Id), "package id");
        void Attach<T>(Dictionary<string,T> fields) where T : Definition
        {
            foreach (var (id, value) in fields)
            {
                Require(Key(id) && id != "__empty", id);
                value.Owner = package;
                value.Id = id;
            }
        }
        Attach(package.Platforms);
        Attach(package.Weapons);
        Attach(package.Parts);
        Attach(package.NpcPresets);
        foreach (var p in package.Platforms.Values)
        {
            Require(p.Canvas.W > 0 && p.Canvas.H > 0 && p.RootSlots.Length > 0 &&
                p.RequiredSlots.All(path => path.Split('/').All(Key)) && p.RootSlots.All(r => Key(r.Path)) && p.RootSlots.DistinctBy(r => r.Path).Count() == p.RootSlots.Length &&
                (p.RequiredSlots.Length == 0 || p.RootSlots.Count(r => r.Hidden) == 1), p.Id);
        }
        foreach (var w in package.Weapons.Values)
        {
            Require((xml ? w.Canvas.W > 0 && w.Canvas.H > 0 && w.RootSocket.Finite :
                Key(w.Platform) && w.Roots.Count > 0 && w.Roots.All(r => Key(r.Key) && Key(r.Value.Part) && r.Value.Socket.Finite)) &&
                w.QuickSlotBindings.Keys.All(Key) &&
                w.QuickSlotBindings.Values.DistinctBy(b => b.Slot).Count() == w.QuickSlotBindings.Count &&
                w.QuickSlotBindings.Values.Concat(w.QuickSlots).All(b => b.Slot is >= 0 and < 256 && b.ItemPosOffset.Finite &&
                    (!xml || b.Anchor?.Finite != false) && float.IsFinite(b.Rotation)) &&
                new[] { w.World, w.Inventory, w.Preview }.All(d => float.IsFinite(d.Scale) && d.Scale > 0 && d.Offset.Finite && float.IsFinite(d.Rotation) && float.IsFinite(d.Padding) && d.Padding >= 0), w.Id);
        }
        foreach (var p in package.Parts.Values)
        {
            Require((xml ? p.Tags.Length > 0 && !string.IsNullOrWhiteSpace(p.Category) && float.IsFinite(p.UiOrder) :
                    Key(p.Type) && !string.IsNullOrWhiteSpace(p.NameKey) && p.Provides.Length > 0) &&
                p.QuickAttachmentTransform?.MuzzleOutletOffset?.Finite != false &&
                (p.Item == null || (p.Item.Virtual ? p.Identifier == null : Key(p.Identifier))), p.Id);
        }
        foreach (var p in package.Parts.Values.Cast<Node>().Concat(xml ? package.Weapons.Values : []))
        {
            Require(p.Mounts.DistinctBy(m => m.Path).Count() == p.Mounts.Length &&
                p.Mounts.All(m => Key(m.Path) && (xml || Key(m.Type)) && m.Accepts is { Length: > 0 } && m.Anchor?.Finite != false &&
                    (m.Quick == null || Key(m.Quick.Key))) && p.Stats.Values.All(float.IsFinite), p.Id);
            if (xml)
            {
                Require(p.Stats.Keys.All(k => k == "Ergonomics" || (Enum.TryParse<StatTypes>(k, out var stat) &&
                    stat != StatTypes.None && Enum.IsDefined(stat) && stat.ToString() == k)), p.Id + ".stats");
            }
            if (p.Visual is { } v)
            {
                // Legacy stat-only upgrades use an empty source rectangle to suppress drawing.
                bool validSize = (v.Source.W > 0 && v.Source.H > 0) || (!xml && v.Source.W == 0 && v.Source.H == 0);
                Require(validSize && !string.IsNullOrWhiteSpace(v.Texture) && v.Texture.IndexOfAny(['|', ';']) < 0 &&
                    float.IsFinite(v.Scale) && v.Scale > 0 &&
                    (v.AttachPoint.HasValue != v.RelativeOffset.HasValue) && (v.AttachPoint ?? v.RelativeOffset)!.Value.Finite, p.Id + ".visual");
            }
        }
        foreach (var p in package.NpcPresets.Values)
        {
            Require((p.Weapon == null || Key(p.Weapon)) &&
                p.Parts.All(entry => entry.Key.Split('/').All(Key) && Key(entry.Value)), p.Id);
        }
        return package;
    }

    private static readonly JsonSerializerOptions StrictOptions = new(Options) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    private static void RemoveEmptyTables(JsonNode node)
    {
        if (node is JsonObject map)
        {
            foreach (var (key, value) in map.ToArray())
            {
                if (value is JsonArray { Count: 0 } or JsonObject { Count: 0 }) { map.Remove(key); }
                else if (value != null) { RemoveEmptyTables(value); }
            }
        }
        else if (node is JsonArray list)
        {
            foreach (var value in list) { if (value != null) { RemoveEmptyTables(value); } }
        }
    }
}

public sealed class GunsmithConfigFile(ContentPackage package, ContentPath path) : ContentFile(package, path)
{
    private static readonly Dictionary<GunsmithConfigFile, XElement> Files = [];
    private static readonly Dictionary<string, GunsmithPackage> Legacy = [];
    private static bool dirty;

    public override void LoadFile()
    {
        Files[this] = XElement.Load(Path.FullPath);
        dirty = true;
    }

    public override void UnloadFile()
    {
        dirty |= Files.Remove(this);
        // Sort runs after all files change, except when the last config is unloaded.
        if (Files.Count == 0) { Refresh(); }
    }
    public override void Sort() => Refresh();

    internal static void RegisterLegacy(JsonObject data)
    {
        if (Files.GroupBy(f => f.Key.ContentPackage).Any(group =>
            GunsmithPackage.GroupFiles(group.Key.Name, group.Select(f => f.Value)).Any(g => g.Key == (string?)data["id"]))) { return; }
        var config = GunsmithPackage.Read(data, false);
        Legacy[config.Id] = config;
        dirty = true;
        Refresh();
    }

    internal static void ClearLegacy()
    {
        dirty |= Legacy.Count > 0;
        Legacy.Clear();
    }

    internal static void Clear()
    {
        Files.Clear();
        Legacy.Clear();
        dirty = false;
    }

    internal static void Refresh()
    {
        if (!dirty || GunsmithFramework.Package == null) { return; }
        List<GunsmithPackage> packages = [];
        foreach (var mod in Files.GroupBy(f => f.Key.ContentPackage).OrderByDescending(g => g.Key.Index))
        foreach (var group in GunsmithPackage.GroupFiles(mod.Key.Name, mod.Select(f => f.Value)))
        {
            try
            {
                var package = GunsmithPackage.Parse(group.Key, group);
                package.Source = mod.Key;
                packages.Add(package);
            }
            catch (InvalidDataException e)
            {
                DebugConsole.ThrowError($"[GunsmithFramework] {mod.Key.Name} / {group.Key}: {e.Message}");
            }
        }
        var ids = packages.Select(p => p.Id).ToHashSet();
        packages.AddRange(Legacy.Values.Where(p => !ids.Contains(p.Id)));
        GunsmithRuntime.Reload(packages);
        dirty = false;
    }

    internal static void SelfTest()
    {
        try
        {
            GunsmithPackage.Parse(XElement.Parse("""
                <GunsmithConfig><Part id="test" tags="test" virtual="true" item="test" /></GunsmithConfig>
                """));
        }
        catch (InvalidDataException)
        {
            DebugConsole.NewMessage("[GunsmithFramework] PASS: rejected a virtual part with an item.");
            return;
        }
        DebugConsole.AddWarning("[GunsmithFramework] FAIL: accepted a virtual part with an item.");
    }

    internal static void Validate()
    {
        var errors = GunsmithRuntime.Config.Errors().ToArray();
        foreach (string error in errors) { DebugConsole.AddWarning($"[GunsmithFramework] {error}"); }
        DebugConsole.NewMessage($"[GunsmithFramework] {errors.Length} errors, {GunsmithRuntime.Config.Weapons.Count} weapons.");
        string bridge = GunsmithLuaHooks.HasRegisteredHooks ? "connected" : "inactive";
        DebugConsole.NewMessage($"[GunsmithFramework] LuaCs {bridge}, legacy packages ({Legacy.Count}): {string.Join(", ", Legacy.Keys)}");
    }
}
