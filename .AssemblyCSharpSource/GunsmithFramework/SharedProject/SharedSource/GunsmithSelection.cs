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
    private readonly Dictionary<string, Part[]> partsByType;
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
        }
        partsByType = Parts.Values.GroupBy(p => p.Type).ToDictionary(g => g.Key,
            g => g.OrderBy(p => p.UiOrder).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray());
    }

    internal IEnumerable<Part> Candidates(Weapon weapon, string type) =>
        partsByType.TryGetValue(type, out var parts) ? parts.Where(p => weapon.Owner.Allows(p.Owner)) : [];

    internal bool Conflict(Part a, Part b)
    {
        bool Excludes(Part left, Part right) => left.Excludes.Contains(right.Id) ||
            left.Groups.Any(g => groups.TryGetValue(g, out var excluded) && excluded.Intersect(right.Groups).Any());
        return Excludes(a, b) || Excludes(b, a);
    }

    internal GunsmithSelection? Create(string id)
    {
        if (!Weapons.TryGetValue(id, out var weapon) || !Platforms.TryGetValue(weapon.Platform, out var platform) ||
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
        Queue<(Part Part, int Depth)> pending = new();
        foreach (var root in weapon.Roots.Values)
        {
            if (Parts.TryGetValue(root.Part, out var part) && weapon.Owner.Allows(part.Owner)) { pending.Enqueue((part, 0)); }
        }
        while (pending.TryDequeue(out var entry))
        {
            var part = entry.Part;
            if (!visited.Add(part)) { continue; }
            if (part.Identifier is { Length: > 0 } id &&
                (!result.TryGetValue(id, out string? previous) || string.CompareOrdinal(part.Type, previous) < 0))
            {
                result[id] = part.Type;
            }
            if (entry.Depth >= 32) { continue; }
            foreach (var mount in part.Mounts)
            foreach (var child in Candidates(weapon, mount.Type))
            {
                if (!child.Provides.Intersect(mount.Accepts).Any()) { continue; }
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
            foreach (var root in state.Platform.RootSlots)
            {
                if (!state.Installed.ContainsKey(root.Path)) { yield return $"{weapon.Id}: invalid root {root.Path}."; }
            }
            foreach (string path in weapon.Roots.Keys)
            {
                if (!state.Platform.RootSlots.Any(r => r.Path == path)) { yield return $"{weapon.Id}: unknown root {path}."; }
            }
            var reachable = Reachable(weapon).Parts.SelectMany(p => p.Mounts).ToArray();
            foreach (string key in weapon.QuickSlotBindings.Keys)
            {
                if (!reachable.Any(m => m.Quick?.Key == key)) { yield return $"{weapon.Id}: unreachable quick key {key}."; }
            }
            foreach (var mount in reachable)
            {
                bool Accepts(string id, bool empty) => Parts.TryGetValue(id, out var p) && weapon.Owner.Allows(p.Owner) &&
                    p.Type == mount.Type && p.Provides.Intersect(mount.Accepts).Any() && (!empty || p.Item?.Virtual == true);
                if (mount.EmptyPart != null && !Accepts(mount.EmptyPart, true))
                    yield return $"{weapon.Id}: invalid emptyPart {mount.EmptyPart} at {mount.Path}.";
                if (mount.DefaultPart != null && !Accepts(mount.DefaultPart, false))
                    yield return $"{weapon.Id}: invalid defaultPart {mount.DefaultPart} at {mount.Path}.";
            }
            foreach (var (path, part) in state.Installed)
            foreach (var mount in part.Mounts)
            {
                string child = $"{path}/{mount.Path}";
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
    internal readonly Platform Platform;
    internal readonly Dictionary<string, Part> Installed = [];
    private readonly HashSet<string> defaults = [];
    private readonly HashSet<string> required = [];
    internal string UiPath = "";
    internal bool Pending;
    internal bool Mutating;

    internal GunsmithSelection(GunsmithCatalog config, Weapon weapon, Platform platform)
    {
        Config = config;
        Weapon = weapon;
        Platform = platform;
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
    internal bool Required(string path) => required.Contains(path);
    internal bool MissingRequired => !required.IsSubsetOf(Installed.Keys);
    internal static string Parent(string path) => path.LastIndexOf('/') is int i && i >= 0 ? path[..i] : "";
    internal static string Leaf(string path) => path[(path.LastIndexOf('/') + 1)..];
    internal static bool Within(string candidate, string path) =>
        candidate == path || candidate.StartsWith(path + "/", StringComparison.Ordinal);
    internal Mount? MountAt(string path) => At(Parent(path))?.Mounts.FirstOrDefault(m => m.Path == Leaf(path));
    internal bool Valid(string path) => Platform.RootSlots.Any(r => r.Path == path) || MountAt(path) != null;
    internal bool Conflicts(string path, Part part) =>
        Installed.Any(pair => !Within(pair.Key, path) && Config.Conflict(part, pair.Value));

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
        return Config.Parts.TryGetValue(id, out part) && Weapon.Owner.Allows(part.Owner) &&
            part.Type == (mount?.Type ?? path) &&
            (mount == null || part.Provides.Intersect(mount.Accepts).Any()) &&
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
                if (At(other) is not { } next || !Config.Conflict(part, next)) { continue; }
                if (next.Excludes.Contains(part.Id) && !part.Excludes.Contains(next.Id)) { Replace(path, null); break; }
                Replace(other, null);
            }
        }
    }

    internal Vector2? Anchor(string path)
    {
        if (Weapon.Roots.TryGetValue(path, out var root)) { return root.Socket.Vector; }
        if (MountAt(path)?.Anchor is not { } anchor) { return null; }
        string parent = Parent(path);
        Vector2? origin = Anchor(parent);
        if (At(parent)?.Visual is { } visual)
        {
            return origin + (visual.RelativeOffset?.Vector ?? Vector2.Zero) + anchor.Vector * visual.Scale;
        }
        return origin + anchor.Vector;
    }

    internal readonly record struct QuickSlot(string Path, string Key, Binding Binding, Vector2? Anchor,
        string Name, string[]? Visible)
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
                    yield return new(path, b.Key ?? "", b, b.Anchor?.Vector ?? Anchor(path), b.NameKey ?? Platform.Name(Leaf(path)), b.ShowWhenContained);
            }
            yield break;
        }
        foreach (var (parent, part) in Installed.OrderBy(p => p.Key, StringComparer.Ordinal))
        foreach (var mount in part.Mounts)
        {
            if (mount.Quick is not { } q || !Weapon.QuickSlotBindings.TryGetValue(q.Key, out var binding)) { continue; }
            string path = $"{parent}/{mount.Path}";
            yield return new(path, q.Key, binding, Anchor(path), q.NameKey ?? mount.NameKey ?? Platform.Name(mount.Path), q.ShowWhenContained);
        }
    }

    internal static string Stats(IEnumerable<Part> parts, string separator = ",") =>
        string.Join(separator, parts.SelectMany(p => p.Stats).GroupBy(p => p.Key).Select(g => (g.Key, Sum: g.Sum(t => t.Value)))
            .Where(g => g.Sum != 0).Select(g => FormattableString.Invariant($"{g.Key}={g.Sum:F4}")));
}
