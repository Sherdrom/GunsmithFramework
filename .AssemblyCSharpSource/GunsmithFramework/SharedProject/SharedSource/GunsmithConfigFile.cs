using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Xml.Linq;

namespace GunsmithFramework;

internal sealed class GunsmithPackage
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
    internal sealed class Weapon : Definition
    {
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
    internal sealed class Part : Definition
    {
        public string Type { get; init; } = "";
        public string NameKey { get; set; } = null!;
        public float UiOrder { get; init; }
        public string[] Provides { get; init; } = [];
        public string[] Excludes { get; init; } = [];
        public string[] Groups { get; init; } = [];
        public ItemInfo? Item { get; init; }
        public Visual? Visual { get; init; }
        public Transform? QuickAttachmentTransform { get; init; }
        public Dictionary<string, float> Stats { get; init; } = [];
        public Mount[] Mounts { get; init; } = [];
        internal string? Identifier => Item?.Identifier;
        internal string Texture => Visual is not { } visual ? "" : Owner.Source is { } package
            ? ContentPath.FromRaw(package, visual.Texture).FullPath : visual.Texture;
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
            Require(Key(w.Platform) && w.Roots.Count > 0 && w.Roots.All(r => Key(r.Key) && Key(r.Value.Part) && r.Value.Socket.Finite) &&
                w.QuickSlotBindings.Keys.All(Key) &&
                w.QuickSlotBindings.Values.DistinctBy(b => b.Slot).Count() == w.QuickSlotBindings.Count &&
                w.QuickSlotBindings.Values.Concat(w.QuickSlots).All(b => b.Slot is >= 0 and < 256 && b.ItemPosOffset.Finite &&
                    (!xml || b.Anchor?.Finite != false) && float.IsFinite(b.Rotation)) &&
                new[] { w.World, w.Inventory, w.Preview }.All(d => float.IsFinite(d.Scale) && d.Scale > 0 && d.Offset.Finite && float.IsFinite(d.Rotation) && float.IsFinite(d.Padding) && d.Padding >= 0), w.Id);
        }
        foreach (var p in package.Parts.Values)
        {
            if (xml) { p.NameKey ??= $"{p.Prefix}.part.{p.Id}"; }
            Require(Key(p.Type) && !string.IsNullOrWhiteSpace(p.NameKey) && p.Provides.Length > 0 &&
                p.QuickAttachmentTransform?.MuzzleOutletOffset?.Finite != false &&
                (p.Item == null || (p.Item.Virtual ? p.Identifier == null : Key(p.Identifier))) &&
                p.Mounts.DistinctBy(m => m.Path).Count() == p.Mounts.Length &&
                p.Mounts.All(m => Key(m.Path) && Key(m.Type) && m.Accepts is { Length: > 0 } && m.Anchor?.Finite != false &&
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

    internal static GunsmithPackage Parse(XElement root)
    {
        if (root.Name != "GunsmithConfig") { throw new InvalidDataException("Expected <GunsmithConfig>."); }
        root = new XElement(root);
        ExpandParts(root);
        return Read(ConvertElement(root), true);
    }

    private static void ExpandParts(XElement root)
    {
        var bind = root.Attribute("autoBindItems");
        bool autoBind = bind != null && bool.Parse(bind.Value);
        bind?.Remove();
        var defaults = root.Element("Defaults");
        var visual = defaults?.Element("Visual");
        if (defaults != null)
        {
            if (root.Elements("Defaults").Skip(1).Any() || !string.IsNullOrWhiteSpace(defaults.Value) ||
                defaults.Attributes().Any(a => a.Name.LocalName is not ("type" or "provides")) ||
                defaults.Elements().Any(e => e != visual) || visual?.HasElements == true ||
                visual?.Attributes().Any(a => a.Name.LocalName is not ("texture" or "order" or "scale")) == true)
            {
                throw new InvalidDataException("Expected one <Defaults type='...' provides='...'> with optional <Visual texture='...' order='...' scale='...'/>.");
            }
            defaults.Remove();
        }
        Dictionary<string, XElement> templates = [];
        foreach (var template in root.Elements("MountTemplate").ToArray())
        {
            string id = (string?)template.Attribute("id") ?? "";
            if (!Key(id) || template.Attributes().Count() != 1 || !string.IsNullOrWhiteSpace(template.Value) ||
                !template.HasElements || template.Elements().Any(e => e.Name != "Mount") || !templates.TryAdd(id, template))
            {
                throw new InvalidDataException($"Invalid or duplicate <MountTemplate> '{id}'.");
            }
            template.Remove();
        }
        static void Inherit(XElement? target, XElement? source)
        {
            if (target == null || source == null) { return; }
            foreach (var attribute in source.Attributes())
            {
                if (!target.Attributes().Any(a => a.Name.LocalName.Equals(attribute.Name.LocalName, StringComparison.OrdinalIgnoreCase)))
                {
                    target.Add(attribute);
                }
            }
        }
        foreach (var part in root.Elements("Part"))
        {
            Inherit(part, defaults);
            Inherit(part.Element("Visual"), visual);
            if (autoBind && part.Attribute("id") is { } id &&
                !part.Elements().Any(e => e.Name.LocalName.Equals("Item", StringComparison.OrdinalIgnoreCase)))
            {
                part.Add(new XElement("Item", new XAttribute("identifier", id.Value)));
            }
            foreach (var use in part.Elements("UseMounts").ToArray())
            {
                string name = (string?)use.Attribute("template") ?? "";
                if (use.Attributes().Count() != 1 || use.HasElements || !string.IsNullOrWhiteSpace(use.Value) ||
                    !templates.TryGetValue(name, out var template))
                {
                    throw new InvalidDataException($"Invalid <UseMounts> or unknown template '{name}'.");
                }
                use.ReplaceWith(template.Elements());
            }
        }
    }

    private static JsonObject Coordinates(XElement element, string key, string value)
    {
        var fields = value.Split(',', StringSplitOptions.TrimEntries);
        string child = char.ToUpperInvariant(key[0]) + key[1..];
        if (fields.Length != (key == "source" ? 4 : 2) || fields.Any(string.IsNullOrEmpty) || element.Element(child) != null)
        {
            throw new InvalidDataException($"Invalid or duplicate coordinates for <{element.Name}> {key}.");
        }
        JsonObject point = new() { ["x"] = fields[0], ["y"] = fields[1] };
        if (fields.Length == 4) { point["w"] = fields[2]; point["h"] = fields[3]; }
        return point;
    }

    private static JsonObject ConvertElement(XElement element, string? skip = null, int depth = 0)
    {
        if (depth > 12 || element.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)))
        {
            throw new InvalidDataException($"Unexpected content in {element.Name}.");
        }
        JsonObject result = new();
        foreach (var attribute in element.Attributes())
        {
            string key = attribute.Name.LocalName;
            if (key == skip) { continue; }
            string value = attribute.Value.Trim();
            result.Add(key, key switch
            {
                "source" or "attachPoint" or "relativeOffset" when element.Name == "Visual" => Coordinates(element, key, value),
                "anchor" when element.Name == "Mount" || element.Name == "QuickSlotBinding" => Coordinates(element, key, value),
                "itemPosOffset" when element.Name == "QuickSlotBinding" => Coordinates(element, key, value),
                "socket" when element.Name == "Root" => Coordinates(element, key, value),
                "offset" when element.Name.LocalName is "World" or "Preview" or "Inventory" => Coordinates(element, key, value),
                "muzzleOutletOffset" when element.Name == "QuickAttachmentTransform" => Coordinates(element, key, value),
                "imports" or "weaponTags" or "partTags" or "requiredSlots" or "quickSlotTags" or "provides" or
                "groups" or "excludes" or "accepts" or "showWhenContained" => Strings(value),
                "hidden" or "requiresWorkbench" or "virtual" or "override" => JsonValue.Create(bool.Parse(value)),
                _ => JsonValue.Create(value)
            });
        }
        foreach (var child in element.Elements())
        {
            string name = child.Name.LocalName;
            string Attr(string key) => (string?)child.Attribute(key) is { Length: > 0 } value ? value :
                throw new InvalidDataException($"<{name}> requires '{key}'.");
            void Map(string field, string key, JsonNode value) =>
                (result[field] ??= new JsonObject()).AsObject().Add(key, value);
            JsonObject Child(string? except = null) => ConvertElement(child, except, depth + 1);
            switch (name)
            {
                case "Platform": case "Weapon": case "Part": case "NpcPreset":
                    Map(name + "s", Attr("id"), Child("id"));
                    break;
                case "RootSlot": case "Mount":
                    (result[name + "s"] ??= new JsonArray()).AsArray().Add(Child());
                    break;
                case "Root":
                    if (child.Element("Socket") == null && child.Attribute("socket") == null)
                    {
                        throw new InvalidDataException("<Root> requires socket or <Socket>.");
                    }
                    Map("Roots", Attr("path"), Child("path"));
                    break;
                case "QuickSlotBinding":
                    _ = Attr("slot");
                    Map("QuickSlotBindings", Attr("key"), Child("key"));
                    break;
                case "PathName": Map("PathNameKeys", Attr("path"), Attr("nameKey")); break;
                case "Install": Map("Parts", Attr("path"), Attr("part")); break;
                case "ExclusiveGroup": Map("ExclusiveGroups", Attr("id"), Strings(Attr("excludes"))); break;
                default: result.Add(name, Child()); break;
            }
        }
        return result;
    }

    private static JsonArray Strings(string value) =>
        new(value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(v => (JsonNode)JsonValue.Create(v)!).ToArray());
}

public sealed class GunsmithConfigFile(ContentPackage package, ContentPath path) : ContentFile(package, path)
{
    private static readonly Dictionary<GunsmithConfigFile, GunsmithPackage> Files = [];
    private static readonly Dictionary<string, GunsmithPackage> Legacy = [];
    private static bool dirty;

    public override void LoadFile()
    {
        var config = GunsmithPackage.Parse(XElement.Load(Path.FullPath));
        config.Source = ContentPackage;
        Files[this] = config;
        dirty = true;
    }

    public override void UnloadFile()
    {
        dirty |= Files.Remove(this);
        Refresh();
    }
    public override void Sort() => Refresh();

    internal static void RegisterLegacy(JsonObject data)
    {
        if (Files.Values.Any(p => p.Id == (string?)data["id"])) { return; }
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
        var packages = Files.OrderByDescending(f => f.Key.ContentPackage.Index).Select(f => f.Value).ToList();
        var ids = packages.Select(p => p.Id).ToHashSet();
        packages.AddRange(Legacy.Values.Where(p => !ids.Contains(p.Id)));
        GunsmithRuntime.Reload(packages);
        dirty = false;
    }

    internal static void SelfTest()
    {
        try { GunsmithPackage.Parse(new XElement("GunsmithConfig")); }
        catch (InvalidDataException)
        {
            DebugConsole.NewMessage("[GunsmithFramework] PASS: rejected a package without an id.");
            return;
        }
        DebugConsole.AddWarning("[GunsmithFramework] FAIL: accepted a package without an id.");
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
