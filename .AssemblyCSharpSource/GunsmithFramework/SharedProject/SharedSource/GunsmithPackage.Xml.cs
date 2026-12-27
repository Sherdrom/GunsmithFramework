using System.Globalization;
using System.Xml.Linq;

namespace GunsmithFramework;

internal sealed partial class GunsmithPackage
{
    internal static IEnumerable<IGrouping<string, XElement>> GroupFiles(string modName, IEnumerable<XElement> files)
    {
        var roots = files.ToArray();
        string? Declared(XElement root) => root.Attribute("package")?.Value.Trim();
        string id = roots.Select(Declared).FirstOrDefault(id => !string.IsNullOrEmpty(id))
            ?? System.Text.RegularExpressions.Regex.Replace(modName.Trim().ToLowerInvariant(), @"[^\p{L}\p{N}]+", "_");
        return roots.GroupBy(root => Declared(root) ?? id);
    }

    internal static GunsmithPackage Parse(XElement root) =>
        Parse(Attr(root, "package") ?? "default", [root]);

    internal static GunsmithPackage Parse(string id, IEnumerable<XElement> files)
    {
        try
        {
            return ParsePackage(id, files);
        }
        catch (Exception e) when (e is FormatException or OverflowException or ArgumentException)
        {
            throw new InvalidDataException($"Invalid Gunsmith package '{id}': {e.Message}", e);
        }
    }

    private static GunsmithPackage ParsePackage(string id, IEnumerable<XElement> files)
    {
        var roots = files.ToArray();
        Dictionary<string, Mount[]> templates = [];
        string? prefix = null;
        string[]? imports = null;
        bool? replace = null;
        foreach (var root in roots)
        {
            if (root.Name != "GunsmithConfig" || string.IsNullOrWhiteSpace(id) || (Attr(root, "package") ?? id) != id)
                throw new InvalidDataException($"Expected <GunsmithConfig> for package '{id}'.");
            Check(root, "package localizationPrefix imports override", "Defaults MountTemplate Part Weapon NpcPreset Conflict");
            if (Attr(root, "localizationPrefix") is { } p && (prefix ??= p) != p)
                throw new InvalidDataException($"Conflicting localizationPrefix in '{id}'.");
            if (Attr(root, "imports") is { } list)
            {
                var names = Csv(list);
                if (imports != null && !imports.ToHashSet().SetEquals(names))
                    throw new InvalidDataException($"Conflicting imports in '{id}'.");
                imports = names;
            }
            if ((bool?)root.Attribute("override") is { } flag && (replace ??= flag) != flag)
                throw new InvalidDataException($"Conflicting override in '{id}'.");
            foreach (var template in root.Elements("MountTemplate"))
            {
                Check(template, "id", "Mount");
                string key = Required(template, "id");
                if (!Key(key) || !template.HasElements || !templates.TryAdd(key, template.Elements().Select(ParseMount).ToArray()))
                    throw new InvalidDataException($"Invalid or duplicate MountTemplate '{key}'.");
            }
        }
        var package = new GunsmithPackage { Id = id, LocalizationPrefix = prefix ?? "", Imports = imports ?? [], Override = replace ?? false };
        Mount[] Mounts(XElement node)
        {
            List<Mount> mounts = [];
            foreach (var e in node.Elements())
            {
                if (e.Name == "Mount") { mounts.Add(ParseMount(e)); continue; }
                if (e.Name != "UseMounts") { continue; }
                Check(e, "template");
                var key = Required(e, "template");
                if (!templates.TryGetValue(key, out var shared)) throw new InvalidDataException($"Unknown MountTemplate '{key}'.");
                mounts.AddRange(shared);
            }
            return mounts.ToArray();
        }
        foreach (var root in roots)
        {
            var defaults = One(root, "Defaults");
            if (defaults != null) { Check(defaults, "tags category virtual", "Visual"); }
            var visual = defaults == null ? null : One(defaults, "Visual");
            if (visual != null) { Check(visual, "texture order scale"); }
            foreach (var e in root.Elements("Conflict"))
            {
                Check(e, "a b");
                package.Conflicts.Add((Required(e, "a"), Required(e, "b")));
            }
            foreach (var e in root.Elements("Weapon"))
            {
                Check(e, "id canvas rootSocket requiresWorkbench quickSlotTags localizationPrefix",
                    "Visual Stats Preview Inventory World QuickSlot Mount UseMounts");
                var canvas = Coordinates(Required(e, "canvas"), 2);
                var weapon = new Weapon
                {
                    Canvas = new(0, 0, int.Parse(canvas[0]), int.Parse(canvas[1])),
                    RootSocket = Point(Required(e, "rootSocket")),
                    LocalizationPrefix = Attr(e, "localizationPrefix"),
                    RequiresWorkbench = (bool?)e.Attribute("requiresWorkbench") ?? false,
                    QuickSlotTags = Attr(e, "quickSlotTags") is { } tags ? Csv(tags) : null,
                    Preview = ParseDisplay(e, "Preview", 12), Inventory = ParseDisplay(e, "Inventory"), World = ParseDisplay(e, "World"),
                    Visual = ParseVisual(e), Stats = ParseStats(e), Mounts = Mounts(e)
                };
                foreach (var slot in e.Elements("QuickSlot"))
                {
                    Check(slot, "key slot itemPosOffset rotation showWhenContained");
                    weapon.QuickSlotBindings.Add(Required(slot, "key"), new(int.Parse(Required(slot, "slot")),
                        Offset(slot, "itemPosOffset") ?? default, (float?)slot.Attribute("rotation") ?? 0, null, null, null, null,
                        Attr(slot, "showWhenContained") is { } show ? Csv(show) : null));
                }
                package.Weapons.Add(Required(e, "id"), weapon);
            }
            foreach (var e in root.Elements("Part"))
            {
                Check(e, "id tags category item virtual unique uiOrder nameKey excludes muzzleOffset localizationPrefix",
                    "Visual Stats Mount UseMounts");
                string partId = Required(e, "id");
                string? Inherit(string key) => Attr(e, key) ?? Attr(defaults, key);
                var tags = Csv(Inherit("tags"));
                bool isVirtual = (bool?)(e.Attribute("virtual") ?? defaults?.Attribute("virtual")) ?? false;
                if (isVirtual && e.Attribute("item") != null) throw new InvalidDataException($"Virtual part '{partId}' cannot specify item.");
                package.Parts.Add(partId, new Part
                {
                    LocalizationPrefix = Attr(e, "localizationPrefix"), NameKey = Attr(e, "nameKey"),
                    Tags = tags, Category = Inherit("category") ?? tags.FirstOrDefault() ?? "",
                    Item = new(isVirtual ? null : Attr(e, "item") ?? partId, isVirtual),
                    Unique = (bool?)e.Attribute("unique") ?? false, UiOrder = (float?)e.Attribute("uiOrder") ?? 0,
                    Excludes = Csv(Attr(e, "excludes")),
                    QuickAttachmentTransform = Offset(e, "muzzleOffset") is { } offset ? new(offset) : null,
                    Visual = ParseVisual(e, visual), Stats = ParseStats(e), Mounts = Mounts(e)
                });
            }
            foreach (var e in root.Elements("NpcPreset"))
            {
                Check(e, "id weapon", "Install");
                var preset = new Preset { Weapon = Attr(e, "weapon") };
                foreach (var install in e.Elements())
                {
                    Check(install, "path part");
                    preset.Parts.Add(Required(install, "path"), Required(install, "part"));
                }
                package.NpcPresets.Add(Required(e, "id"), preset);
            }
        }
        return Validate(package, true);
    }

    private static Mount ParseMount(XElement e)
    {
        Check(e, "id accepts default empty required anchor order nameKey quick quickNameKey");
        string? quick = Attr(e, "quick");
        if (quick == null && e.Attribute("quickNameKey") != null) throw new InvalidDataException("quickNameKey requires quick.");
        return new(Required(e, "id"), Csv(Required(e, "accepts")), null, Attr(e, "nameKey"),
            Attr(e, "default"), Attr(e, "empty"), Offset(e, "anchor"), (int?)e.Attribute("order"),
            quick == null ? null : new(quick, Attr(e, "quickNameKey"), null)) { Required = (bool?)e.Attribute("required") ?? false };
    }

    private static Visual? ParseVisual(XElement node, XElement? defaults = null)
    {
        if (One(node, "Visual") is not { } e) { return null; }
        Check(e, "texture source attachPoint relativeOffset order scale");
        var r = Coordinates(Required(e, "source"), 4);
        return new(Attr(e, "texture") ?? Attr(defaults, "texture") ?? "",
            new(int.Parse(r[0]), int.Parse(r[1]), int.Parse(r[2]), int.Parse(r[3])),
            Offset(e, "attachPoint"), Offset(e, "relativeOffset"),
            (int?)(e.Attribute("order") ?? defaults?.Attribute("order")) ?? 0,
            (float?)(e.Attribute("scale") ?? defaults?.Attribute("scale")) ?? 1);
    }

    private static Display ParseDisplay(XElement node, string name, float padding = 0)
    {
        if (One(node, name) is not { } e) { return new(Padding: padding); }
        Check(e, "scale rotation padding offset");
        return new((float?)e.Attribute("scale") ?? 1, (float?)e.Attribute("rotation") ?? 0,
            (float?)e.Attribute("padding") ?? 0, Offset(e, "offset") ?? default);
    }

    private static Dictionary<string, float> ParseStats(XElement node)
    {
        if (One(node, "Stats") is not { } stats) { return []; }
        Check(stats, null);
        return stats.Attributes().ToDictionary(a => a.Name.LocalName, a => (float)a);
    }

    private static void Check(XElement e, string? attributes, string children = "")
    {
        if (e.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)))
            throw new InvalidDataException($"Unexpected text in <{e.Name}>.");
        var allowed = attributes?.Split(' ');
        foreach (var a in e.Attributes())
            if (allowed != null && !allowed.Contains(a.Name.ToString()))
                throw new InvalidDataException($"Unexpected attribute '{a.Name}' in <{e.Name}>.");
        var elements = children.Split(' ');
        foreach (var child in e.Elements())
            if (!elements.Contains(child.Name.ToString()))
                throw new InvalidDataException($"Unexpected <{child.Name}> in <{e.Name}>.");
    }

    private static XElement? One(XElement node, string name) => node.Elements(name).Skip(1).Any()
        ? throw new InvalidDataException($"Duplicate <{name}> in <{node.Name}>.") : node.Element(name);
    private static string? Attr(XElement? e, string key) => e?.Attribute(key)?.Value.Trim();
    private static string Required(XElement e, string key) => Attr(e, key) is { Length: > 0 } value
        ? value : throw new InvalidDataException($"<{e.Name}> requires '{key}'.");
    private static string[] Csv(string? value) => value?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
    private static string[] Coordinates(string value, int count)
    {
        var fields = value.Split(',', StringSplitOptions.TrimEntries);
        return fields.Length == count && fields.All(v => v.Length > 0)
            ? fields : throw new InvalidDataException($"Invalid coordinates '{value}'.");
    }
    private static XY? Offset(XElement e, string key) => Attr(e, key) is { } value ? Point(value) : null;
    private static XY Point(string value)
    {
        var fields = Coordinates(value, 2);
        return new(float.Parse(fields[0], CultureInfo.InvariantCulture), float.Parse(fields[1], CultureInfo.InvariantCulture));
    }
}
