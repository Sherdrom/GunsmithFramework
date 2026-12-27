using static GunsmithFramework.GunsmithGui;
using static GunsmithFramework.GunsmithPackage;
using static GunsmithFramework.GunsmithSelection;

namespace GunsmithFramework;

internal static partial class GunsmithRuntime
{
    private static void ApplyVisuals(Item item, GunsmithSelection state, string signature, string stats)
    {
        static string DisplaySpec(GunsmithPackage.Display d) =>
            FormattableString.Invariant($"scale={d.Scale},rotation={d.Rotation},padding={d.Padding},offsetX={d.Offset.X},offsetY={d.Offset.Y}");
        var layers = new List<string>();
        foreach (var (path, part) in state.Nodes().OrderBy(p => p.Path, StringComparer.Ordinal))
        {
            if (part.Visual is not { Source.W: > 0, Source.H: > 0 } v || state.Anchor(path) is not Vector2 anchor) { continue; }
            Vector2 offset = anchor + (v.RelativeOffset?.Vector ?? -v.AttachPoint!.Value.Vector * v.Scale);
            int order = state.MountAt(path)?.VisualOrder ?? v.Order;
            layers.Add(FormattableString.Invariant($"{path}|{part.Id}|{(part as Part)?.Identifier}|{part.Texture}|{v.Source}|{offset.X},{offset.Y}|{order}|{v.Scale}"));
        }
        var canvas = state.Canvas;
        GunsmithApi.Apply(item, signature, string.Join(";", layers), DisplaySpec(state.Weapon.Inventory),
            DisplaySpec(state.Weapon.World), stats, canvas.W, canvas.H);
        GunsmithQuickSlotLayoutPatch.ClearLayouts(item);
        foreach (var slot in state.QuickSlots())
        {
            if (slot.Anchor is Vector2 anchor && state.At(slot.Path)?.Identifier != null)
            {
                GunsmithQuickSlotLayoutPatch.RegisterLayout(item, slot.Slot, anchor,
                    slot.Binding.ItemPosOffset.Vector, slot.Binding.Rotation);
            }
        }
        Refresh(item, state);
    }

    internal static Dictionary<string, (string PartType, string NameKey)> Categories(Item? item)
    {
        if (item == null || Get(item) is not { } state) { return new(StringComparer.OrdinalIgnoreCase); }
        return Catalog(item).ToDictionary(p => p.Key, p => (p.Value, state.CategoryName(p.Value, TextManager.ContainsTag)), StringComparer.OrdinalIgnoreCase);
    }

    internal static string? Tooltip(object itemOrIdentifier)
    {
        if (itemOrIdentifier is Item weapon && Get(weapon) is { } state)
            return state.Weapon.Prefix + "::" + state.TotalStats;
        string? id = itemOrIdentifier is Item item ? item.Prefab.Identifier.Value : itemOrIdentifier.ToString();
        var part = Config.Parts.Values.Where(p => p.Identifier != null &&
            string.Equals(p.Identifier, id, StringComparison.OrdinalIgnoreCase)).MinBy(p => p.Id, StringComparer.Ordinal);
        return part == null ? null : part.Prefix + "::" + Stats([part]);
    }

    internal static void DebugState(Item? item)
    {
        if (item == null || Get(item) is not { } state)
        {
            DebugConsole.NewMessage("[GunsmithFramework] No Gunsmith weapon in hand.");
            return;
        }
        string render = GunsmithApi.TryGetValidState(item, out var sprite) ? GunsmithLayerRenderer.AssetStatus(sprite) : "vanilla";
        DebugConsole.NewMessage($"[GunsmithFramework] {state.Weapon.Id} pending={state.Pending}, render={render}, saved={GunsmithDataAccess.GetSavedState(item)}, selection={state.Encode()}");
        if (GameMain.Client != null) { GunsmithPartChangeClient.RequestState(item); }
    }

    internal static void Open(Item item, Item? workbench, bool quick)
    {
        if (Get(item) is not { } state) { return; }
        if (state.Pending) { GunsmithPartChangeClient.RequestState(item); }
        quick &= state.QuickSlots().Any();
        if (!quick && workbench == null && state.Weapon.RequiresWorkbench) { return; }
        state.UiPath = "";
        OpenInternal(item, workbench, quick ? "gunsmith.framework.ui.quick_title" : "gunsmith.framework.ui.title",
            BuildSpec(item, state, quick), quick);
    }

    internal static void Enter(Item item, string path)
    {
        if (Get(item) is not { } state || !IsOpenForItem(item, false)) { return; }
        state.UiPath = path;
        Refresh(item, state);
    }

    private static void RefreshLater(Item item, GunsmithSelection state) => CoroutineManager.Invoke(() =>
    {
        if (!item.Removed && states.GetValueOrDefault(item) == state) { Refresh(item, state); }
    }, 0.15f);

    private static void Refresh(Item item, GunsmithSelection state)
    {
        bool quick = IsOpenForItem(item, true);
        if (!quick && !IsOpenForItem(item, false)) { return; }
        RefreshInternal(item, BuildSpec(item, state, quick), quick);
    }

    internal static HashSet<Identifier> AvailableParts(Character actor, Item weapon)
        => InventoryItems(actor, weapon).Select(i => i.Prefab.Identifier).ToHashSet();

    private static GunsmithGuiSpec BuildSpec(Item item, GunsmithSelection state, bool quick)
    {
        var quickSlots = state.QuickSlots().OrderBy(q => q.Slot).ToArray();
        var slots = new List<GunsmithGuiSlot>();
        var available = !quick && Character.Controlled is { } actor ? AvailableParts(actor, item) : null;

        string Name(string path) => state.SlotName(path, TextManager.ContainsTag);
        bool Hidden(string path) => state.RootSlots.Any(r => r.Hidden && r.Path == path);
        void Add(string path)
        {
            var mount = state.MountAt(path);
            var current = state.At(path);
            bool empty = current == null || current.Id == mount?.EmptyPart;
            var entries = new List<GunsmithGuiPart>();
            var binding = quickSlots.FirstOrDefault(s => s.Path == path);
            HashSet<string> allowed = new(StringComparer.OrdinalIgnoreCase);
            if (!quick)
            {
                entries.Add(new(Empty, state.Required(path) ? "gunsmith.framework.ui.empty_required_part" : "gunsmith.framework.ui.empty_part",
                    empty ? "installed" : "available", GunsmithStats.Empty, "", "", default));
            }
            foreach (var part in state.Candidates(path))
            {
                if (part.Id == mount?.EmptyPart) { continue; }
                string status = part == current ? "installed" : state.Conflicts(path, part) ? "exclusive" :
                    !state.Accepts(path, part.Id, out _) ? "incompatible" :
                    part.Identifier != null && available?.Contains(part.Identifier.ToIdentifier()) == false ? "missing" : "available";
                if (quick)
                {
                    if (part.Identifier is { } id && status is "available" or "installed" &&
                        (SlotItem(item, binding.Slot) != null || (ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out ItemPrefab? prefab) &&
                         item.OwnInventory is { } inventory && binding.Slot < inventory.Capacity &&
                         inventory.CanBePutInSlot(prefab, binding.Slot, null)))) { allowed.Add(id); }
                    if (part != current) { continue; }
                }
                var r = part.Visual?.Source ?? default;
                entries.Add(new(part.Id, part.DisplayKey(TextManager.ContainsTag), status, ParseStats(Stats([part])), part.Identifier ?? "",
                    part.Texture, new Rectangle(r.X, r.Y, r.W, r.H)));
            }
            var meta = binding.Binding == null ? GunsmithQuickSlotMeta.Empty :
                new GunsmithQuickSlotMeta(binding.Slot, binding.Anchor ?? Vector2.Zero, binding.Anchor.HasValue, allowed);
            slots.Add(new(path, quick && binding.Name != null ? binding.Name : Name(path), empty ? "" : current!.Id,
                !quick && current?.Mounts.Length > 0, entries, meta));
        }
        void Children(string path)
        {
            foreach (var mount in state.At(path)?.Mounts ?? []) { Add($"{path}/{mount.Path}"); }
        }

        string label = quick ? "gunsmith.framework.ui.quick_root" : "gunsmith.framework.ui.weapon_root";
        while (state.UiPath.Length > 0 && (Hidden(state.UiPath) || state.At(state.UiPath)?.Mounts.Length is null or 0))
            state.UiPath = Parent(state.UiPath);
        string path = state.UiPath;
        if (quick)
        {
            foreach (var slot in quickSlots) { Add(slot.Path); }
        }
        else if (path.Length == 0)
        {
            foreach (var mount in state.Weapon.Mounts) { Add(mount.Path); }
            foreach (var root in state.RootSlots.Where(r => !r.Hidden)) { Add(root.Path); }
            foreach (var root in state.RootSlots.Where(r => r.Hidden)) { Children(root.Path); }
            if (state.RootSlots is [{ Hidden: true } only]) { label += ">" + Name(only.Path); }
        }
        else
        {
            Children(path);
            Stack<string> names = new();
            for (string p = path; p.Length > 0; p = Parent(p)) { names.Push(Name(p)); }
            label += " > " + string.Join(" > ", names);
        }
        var preview = state.Weapon.Preview;
        return new(new(path, label, Hidden(Parent(path)) ? "" : Parent(path)),
            new(preview.Padding, preview.Scale, preview.Offset.Vector), ParseStats(state.TotalStats), slots);
    }
}
