using Barotrauma.Items.Components;
using System.Text.Json;
using System.Text.Json.Nodes;
using static GunsmithFramework.GunsmithPackage;

namespace GunsmithFramework;

internal sealed class GunsmithCatalog
{
    internal readonly Dictionary<string, Weapon> Weapons = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<string, Platform> Platforms = [];
    internal readonly Dictionary<string, Part> Parts = [];
    internal readonly Dictionary<string, Preset> Presets = [];
    private readonly Dictionary<string, string[]> groups = [];
    private readonly List<string> errors = [];
    private readonly List<GunsmithPackage> conflictPackages = [];
    private readonly Part[] orderedParts;
    private sealed record ReachableParts(Dictionary<string, string> Items, HashSet<Part> Parts, Dictionary<int, string> QuickItems);
    private readonly Dictionary<Weapon, ReachableParts> reachableByWeapon = [];

    internal GunsmithCatalog(IEnumerable<GunsmithPackage> packages)
    {
        foreach (var package in packages)
        {
            void Merge<T>(Dictionary<string,T> dest, Dictionary<string,T> source)
            {
                foreach (var (key, value) in source)
                {
                    if (!dest.TryGetValue(key, out var existing) ||
                        (package.Override && (package.IsXml || existing is Definition { Owner.IsXml: false })))
                    {
                        dest[key] = value;
                    }
                    else { errors.Add($"{package.Id}: duplicate {typeof(T).Name} '{key}'."); }
                }
            }
            Merge(Platforms, package.Platforms);
            Merge(Weapons, package.Weapons);
            Merge(Parts, package.Parts);
            Merge(Presets, package.NpcPresets);
            Merge(groups, package.ExclusiveGroups);
            if (package.Conflicts.Count > 0) { conflictPackages.Add(package); }
        }
        orderedParts = Parts.Values.OrderBy(p => p.UiOrder).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
    }

    internal static bool Fits(Weapon weapon, Mount? mount, string root, Part part) =>
        weapon.Owner.Allows(part.Owner) && (weapon.Owner.IsXml
            ? mount != null && part.Tags.Any(mount.Accepts.Contains)
            : part.Type == (mount?.Type ?? root) && (mount == null || part.Provides.Intersect(mount.Accepts).Any()));

    internal IEnumerable<Part> Candidates(Weapon weapon, Mount? mount, string root = "") =>
        orderedParts.Where(p => weapon.Owner.IsXml ? Fits(weapon, mount, root, p) :
            p.Type == (mount?.Type ?? root) && weapon.Owner.Allows(p.Owner));

    internal bool Conflict(Part a, Part b, Weapon? weapon = null)
    {
        if (a.Unique && a.Id == b.Id) { return true; }
        foreach (var package in conflictPackages)
        {
            if (weapon != null && !weapon.Owner.Allows(package)) { continue; }
            foreach (var (left, right) in package.Conflicts)
            {
                if ((a.Tags.Contains(left) && b.Tags.Contains(right)) ||
                    (a.Tags.Contains(right) && b.Tags.Contains(left))) { return true; }
            }
        }
        bool Excludes(Part left, Part right) => left.Excludes.Contains(right.Id) ||
            left.Groups.Any(g => groups.TryGetValue(g, out var excluded) && excluded.Intersect(right.Groups).Any());
        return Excludes(a, b) || Excludes(b, a);
    }

    internal GunsmithSelection? Create(string id)
    {
        if (!Weapons.TryGetValue(id, out var weapon)) { return null; }
        if (weapon.Owner.IsXml) { return new(this, weapon, null); }
        if (!Platforms.TryGetValue(weapon.Platform, out var platform) ||
            !weapon.Owner.Allows(platform.Owner)) { return null; }
        return new GunsmithSelection(this, weapon, platform);
    }

    internal Dictionary<string,string> Recipes(Weapon weapon) => Reachable(weapon).Items;
    internal IReadOnlyDictionary<int, string> QuickSlotItems(Weapon weapon) => Reachable(weapon).QuickItems;

    private ReachableParts Reachable(Weapon weapon)
    {
        if (reachableByWeapon.TryGetValue(weapon, out var cached)) { return cached; }
        Dictionary<string,string> result = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<int, SortedSet<string>> quickItems = [];
        HashSet<Part> visited = [];
        Queue<(Node Node, int Depth)> pending = new();
        if (weapon.Owner.IsXml) { pending.Enqueue((weapon, -1)); }
        foreach (var root in weapon.Roots.Values)
        {
            if (Parts.TryGetValue(root.Part, out var part) && weapon.Owner.Allows(part.Owner)) { pending.Enqueue((part, 0)); }
        }
        while (pending.TryDequeue(out var entry))
        {
            if (entry.Node is Part part)
            {
                if (!visited.Add(part)) { continue; }
                string category = weapon.Owner.IsXml ? part.Category : part.Type;
                if (part.Identifier is { Length: > 0 } id &&
                    (!result.TryGetValue(id, out string? previous) || string.CompareOrdinal(category, previous) < 0))
                {
                    result[id] = category;
                }
            }
            if (entry.Depth >= 32) { continue; }
            foreach (var mount in entry.Node.Mounts)
            foreach (var child in Candidates(weapon, mount))
            {
                if (!weapon.Owner.IsXml && !child.Provides.Intersect(mount.Accepts).Any()) { continue; }
                pending.Enqueue((child, entry.Depth + 1));
                // A part can fit several rails. Record each binding before deduplicating the traversal.
                if (mount.Quick is { } quick && weapon.QuickSlotBindings.TryGetValue(quick.Key, out var binding) &&
                    child.Identifier is { Length: > 0 } identifier)
                {
                    if (!quickItems.TryGetValue(binding.Slot, out var ids))
                        quickItems[binding.Slot] = ids = new(StringComparer.OrdinalIgnoreCase);
                    ids.Add(identifier);
                }
            }
        }
        return reachableByWeapon[weapon] = new(result, visited,
            quickItems.ToDictionary(pair => pair.Key, pair => string.Join(",", pair.Value)));
    }

    internal IEnumerable<string> Errors()
    {
        foreach (string error in errors) { yield return error; }
        foreach (var weapon in Weapons.Values)
        {
            var state = Create(weapon.Id);
            if (state == null) { yield return $"{weapon.Id}: missing or unimported platform {weapon.Platform}."; continue; }
            foreach (var root in state.RootSlots)
            {
                if (!state.Installed.ContainsKey(root.Path)) { yield return $"{weapon.Id}: invalid root {root.Path}."; }
            }
            foreach (string path in weapon.Roots.Keys)
            {
                if (!state.RootSlots.Any(r => r.Path == path)) { yield return $"{weapon.Id}: unknown root {path}."; }
            }
            var reachable = weapon.Mounts.Concat(Reachable(weapon).Parts.SelectMany(p => p.Mounts)).ToArray();
            foreach (string key in weapon.QuickSlotBindings.Keys)
            {
                if (!reachable.Any(m => m.Quick?.Key == key)) { yield return $"{weapon.Id}: unreachable quick key {key}."; }
            }
            foreach (var mount in reachable)
            {
                bool Accepts(string id, bool empty) => Parts.TryGetValue(id, out var p) &&
                    Fits(weapon, mount, "", p) && (!empty || p.Item?.Virtual == true);
                if (mount.EmptyPart != null && !Accepts(mount.EmptyPart, true))
                    yield return $"{weapon.Id}: invalid empty placeholder {mount.EmptyPart} at {mount.Path}.";
                if (mount.DefaultPart != null && !Accepts(mount.DefaultPart, false))
                    yield return $"{weapon.Id}: invalid default part {mount.DefaultPart} at {mount.Path}.";
            }
            foreach (var (child, mount) in state.Mounts())
            {
                if (mount.DefaultPart != null && state.At(child)?.Id != mount.DefaultPart)
                    yield return $"{weapon.Id}: invalid or cyclic default {mount.DefaultPart} at {child}.";
            }
            if (!GunsmithData.IsValidSavedState(state.Encode())) { yield return $"{weapon.Id}: saved state exceeds limit."; }
        }
        foreach (var preset in Presets.Values)
        {
            if (preset.Weapon == null) { continue; }
            var state = Create(preset.Weapon);
            if (state == null || !state.ApplyPreset(preset.Id)) { yield return $"{preset.Id}: invalid preset for {preset.Weapon}."; }
        }
    }
}

internal sealed class GunsmithSelection
{
    internal const string Empty = "__empty";
    internal readonly GunsmithCatalog Config;
    internal readonly Weapon Weapon;
    private readonly Platform? platform;
    internal RootSlot[] RootSlots => platform?.RootSlots ?? [];
    internal Rect Canvas => platform?.Canvas ?? Weapon.Canvas;
    internal readonly Dictionary<string, Part> Installed = [];
    private readonly HashSet<string> defaults = [];
    private readonly HashSet<string> required = [];
    internal string UiPath = "";
    internal bool Pending;
    internal bool Mutating;

    internal GunsmithSelection(GunsmithCatalog config, Weapon weapon, Platform? platform)
    {
        Config = config;
        Weapon = weapon;
        this.platform = platform;
        if (platform == null)
        {
            foreach (var mount in weapon.Mounts)
            {
                if (mount.DefaultPart is { } id) { AddDefault(mount.Path, id, []); }
            }
            return;
        }
        foreach (var root in platform.RootSlots)
        {
            required.Add(root.Path);
            if (root.Hidden)
            {
                foreach (string path in platform.RequiredSlots) { required.Add($"{root.Path}/{path}"); }
            }
            if (weapon.Roots.TryGetValue(root.Path, out var definition))
            {
                AddDefault(root.Path, definition.Part, new HashSet<string>());
            }
        }
    }

    private void AddDefault(string path, string id, HashSet<string> ancestors)
    {
        if (Installed.Count >= 512 || ancestors.Count >= 32 || !ancestors.Add(id) || !Accepts(path, id, out var part) ||
            part == null || Conflicts(path, part)) { return; }
        Installed.Add(path, part);
        defaults.Add(path);
        foreach (var mount in part.Mounts)
        {
            if (mount.DefaultPart is { } child) { AddDefault($"{path}/{mount.Path}", child, new(ancestors)); }
        }
    }

    internal Part? At(string path) => Installed.GetValueOrDefault(path);
    private Node? NodeAt(string path) => path.Length == 0 && Weapon.Owner.IsXml ? Weapon : At(path);

    internal IEnumerable<(string Path, Node Node)> Nodes()
    {
        if (Weapon.Owner.IsXml) { yield return ("", Weapon); }
        foreach (var (path, part) in Installed) { yield return (path, part); }
    }

    internal IEnumerable<(string Path, Mount Mount)> Mounts()
    {
        foreach (var (parent, node) in Nodes().OrderBy(p => p.Path, StringComparer.Ordinal))
        foreach (var mount in node.Mounts)
            yield return (parent.Length == 0 ? mount.Path : $"{parent}/{mount.Path}", mount);
    }

    internal bool Required(string path) => Weapon.Owner.IsXml ? MountAt(path)?.Required == true : required.Contains(path);
    internal bool MissingRequired => Weapon.Owner.IsXml
        ? Mounts().Any(m => m.Mount.Required && !Installed.ContainsKey(m.Path))
        : !required.IsSubsetOf(Installed.Keys);
    internal static string Parent(string path) => path.LastIndexOf('/') is int i && i >= 0 ? path[..i] : "";
    internal static string Leaf(string path) => path[(path.LastIndexOf('/') + 1)..];
    internal static bool Within(string candidate, string path) =>
        candidate == path || candidate.StartsWith(path + "/", StringComparison.Ordinal);
    internal Mount? MountAt(string path) => path.StartsWith('/') ? null :
        NodeAt(Parent(path))?.Mounts.FirstOrDefault(m => m.Path == Leaf(path));
    internal bool Valid(string path) => RootSlots.Any(r => r.Path == path) || MountAt(path) != null;
    internal IEnumerable<Part> Candidates(string path) => Config.Candidates(Weapon, MountAt(path), path);
    internal bool Conflicts(string path, Part part) =>
        Installed.Any(pair => !Within(pair.Key, path) && Config.Conflict(part, pair.Value, Weapon));

    internal bool Accepts(string path, string id, out Part? part)
    {
        part = null;
        if (path.Length > 8192 || path.Count(c => c == '/') >= 32 || !Valid(path)) { return false; }
        var mount = MountAt(path);
        if (id == Empty)
        {
            if (mount?.EmptyPart == null) { return true; }
            id = mount.EmptyPart;
        }
        return Config.Parts.TryGetValue(id, out part) && GunsmithCatalog.Fits(Weapon, mount, path, part) &&
            (id != mount?.EmptyPart || (part.Item?.Virtual == true && part.Identifier == null));
    }

    internal void Replace(string path, Part? part)
    {
        foreach (string key in Installed.Keys.Where(k => Within(k, path)).ToArray()) { Installed.Remove(key); }
        if (part != null) { Installed[path] = part; }
    }

    internal string Encode()
    {
        JsonObject parts = new();
        foreach (string path in required.Where(p => !p.Contains('/')).Concat(defaults).Concat(Installed.Keys)
            .Distinct().Order(StringComparer.Ordinal))
        {
            if (Valid(path)) { parts[path] = At(path)?.Id ?? Empty; }
        }
        return new JsonObject { ["v"] = 1, ["parts"] = parts }.ToJsonString();
    }

    internal void Restore(string saved)
    {
        if (saved.Length == 0 || !GunsmithData.IsValidSavedState(saved)) { return; }
        using var json = JsonDocument.Parse(saved);
        ApplyParts(json.RootElement.GetProperty("parts").EnumerateObject()
            .Select(p => new KeyValuePair<string,string>(p.Name, p.Value.GetString()!)));
    }

    internal bool ApplyPreset(string name)
    {
        if (!Config.Presets.TryGetValue(name, out var preset) || !Weapon.Owner.Allows(preset.Owner) ||
            (preset.Weapon != null && !string.Equals(Weapon.Id, preset.Weapon, StringComparison.OrdinalIgnoreCase))) { return false; }
        var previous = Installed.ToArray();
        ApplyParts(preset.Parts);
        if (GunsmithData.IsValidSavedState(Encode()) && preset.Parts.All(p => Valid(p.Key) &&
            (At(p.Key)?.Id ?? Empty) == (p.Value == Empty ? MountAt(p.Key)?.EmptyPart ?? Empty : p.Value))) { return true; }
        Installed.Clear();
        foreach (var (path, part) in previous) { Installed.Add(path, part); }
        return false;
    }

    private void ApplyParts(IEnumerable<KeyValuePair<string,string>> replacements)
    {
        foreach (var (path, id) in replacements.OrderBy(p => p.Key.Count(c => c == '/')).ThenBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!Accepts(path, id, out var part)) { continue; }
            if (part == null) { Installed.Remove(path); }
            else { Installed[path] = part; }
        }
        foreach (string path in Installed.Keys.Order(StringComparer.Ordinal).ToArray())
        {
            if (At(path) is not { } part) { continue; }
            if (!Accepts(path, part.Id, out _)) { Replace(path, null); continue; }
            foreach (string other in Installed.Keys.Where(k => string.CompareOrdinal(k, path) > 0).Order(StringComparer.Ordinal).ToArray())
            {
                if (At(other) is not { } next || !Config.Conflict(part, next, Weapon)) { continue; }
                if (next.Excludes.Contains(part.Id) && !part.Excludes.Contains(next.Id)) { Replace(path, null); break; }
                Replace(other, null);
            }
        }
    }

    internal Vector2? Anchor(string path)
    {
        if (path.Length == 0 && Weapon.Owner.IsXml) { return Weapon.RootSocket.Vector; }
        if (Weapon.Roots.TryGetValue(path, out var root)) { return root.Socket.Vector; }
        if (MountAt(path)?.Anchor is not { } anchor) { return null; }
        string parent = Parent(path);
        Vector2? origin = Anchor(parent);
        if (NodeAt(parent)?.Visual is { } visual)
        {
            return origin + (visual.RelativeOffset?.Vector ?? Vector2.Zero) + anchor.Vector * visual.Scale;
        }
        return origin + anchor.Vector;
    }

    internal readonly record struct QuickSlot(string Path, string Key, Binding Binding, Vector2? Anchor,
        string? Name, string[]? Visible)
    {
        internal int Slot => Binding.Slot;
    }

    internal IEnumerable<QuickSlot> QuickSlots()
    {
        if (Weapon.QuickSlotBindings.Count == 0)
        {
            foreach (var b in Weapon.QuickSlots)
            {
                if (b.Path is { } path && Valid(path))
                    yield return new(path, b.Key ?? "", b, b.Anchor?.Vector ?? Anchor(path), b.NameKey ?? platform!.Name(Leaf(path)), b.ShowWhenContained);
            }
            yield break;
        }
        foreach (var (path, mount) in Mounts())
        {
            if (mount.Quick is not { } q || !Weapon.QuickSlotBindings.TryGetValue(q.Key, out var binding)) { continue; }
            yield return new(path, q.Key, binding, Anchor(path), q.NameKey ?? mount.NameKey ?? platform?.Name(mount.Path),
                Weapon.Owner.IsXml ? binding.ShowWhenContained : q.ShowWhenContained);
        }
    }

    internal string SlotName(string path, Func<string, bool> exists)
    {
        if (MountAt(path)?.NameKey is { } key) { return key; }
        if (platform != null) { return platform.Name(Leaf(path)); }
        string prefix = NodeAt(Parent(path))?.LocalizationPrefix ?? Weapon.Prefix;
        string slot = $"{prefix}.slot.{Leaf(path)}", fallback = $"{prefix}.path.{Leaf(path)}";
        return exists(slot) || !exists(fallback) ? slot : fallback;
    }

    internal string CategoryName(string category, Func<string, bool> exists)
    {
        if (platform != null) { return platform.Name(category); }
        string key = $"{Weapon.Prefix}.category.{category}";
        if (exists(key)) { return key; }
        string slot = $"{Weapon.Prefix}.slot.{category}", fallback = $"{Weapon.Prefix}.path.{category}";
        return exists(slot) ? slot : exists(fallback) ? fallback : key;
    }

    internal string TotalStats => Stats(Nodes().Select(p => p.Node));

    internal static string Stats(IEnumerable<Node> parts, string separator = ",") =>
        string.Join(separator, parts.SelectMany(p => p.Stats).GroupBy(p => p.Key).Select(g => (g.Key, Sum: g.Sum(t => t.Value)))
            .Where(g => g.Sum != 0).Select(g => FormattableString.Invariant($"{g.Key}={g.Sum:F4}")));
}
