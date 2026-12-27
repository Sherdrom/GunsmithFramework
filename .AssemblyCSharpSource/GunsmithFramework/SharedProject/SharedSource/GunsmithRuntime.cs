using Barotrauma.Items.Components;
using static GunsmithFramework.GunsmithPackage;
using static GunsmithFramework.GunsmithSelection;

namespace GunsmithFramework;

[HarmonyPatch]
internal static partial class GunsmithRuntime
{
    internal static GunsmithCatalog Config { get; private set; } = new([]);
    private static readonly Dictionary<Item, GunsmithSelection> states = [];
    private static readonly HashSet<Item> pendingSync = [];

    internal static void Clear()
    {
        Config = new([]);
        states.Clear();
        pendingSync.Clear();
    }

    internal static void Reload(IEnumerable<GunsmithPackage> packages)
    {
        foreach (var item in states.Keys.ToArray()) { Forget(item); }
        Config = new(packages);
        GunsmithQuickSlotCapacityPatch.Reset();
#if CLIENT
        GunsmithHiddenQuickSlotsPatch.Reset();
        GunsmithApi.ClearWeaponTags();
#endif
        foreach (var weapon in Config.Weapons.Values)
        {
            var state = Config.Create(weapon.Id);
            if (state == null) { continue; }
#if CLIENT
            if (!weapon.Owner.IsXml) { GunsmithApi.RegisterWeaponTags(string.Join(",", weapon.Owner.WeaponTags)); }
#endif
            var slots = weapon.QuickSlotBindings.Values.Concat(weapon.QuickSlots).Select(b => b.Slot).Distinct().ToArray();
            if (slots.Length == 0) { continue; }
            GunsmithQuickSlotCapacityPatch.RegisterQuickSlotCapacity(weapon.Id, slots.Max(),
                string.Join(",", weapon.QuickSlotTags ?? weapon.Owner.PartTags),
                weapon.QuickSlotTags is { Length: > 0 } ? null : Config.QuickSlotItems(weapon));
#if CLIENT
            GunsmithHiddenQuickSlotsPatch.RegisterHiddenSlots(weapon.Id, string.Join(",", slots));
            var visibility = weapon.Owner.IsXml
                ? weapon.QuickSlotBindings.Values.Select(b => (b.Slot, Visible: b.ShowWhenContained))
                : state.QuickSlots().Select(q => (q.Slot, q.Visible));
            foreach (var (slot, visible) in visibility)
            {
                if (visible != null)
                    GunsmithHiddenQuickSlotsPatch.RegisterVisibleWhenContained(weapon.Id, slot, string.Join(",", visible));
            }
#endif
        }
        foreach (string error in Config.Errors()) { DebugConsole.AddWarning("[GunsmithFramework] " + error); }
        foreach (var item in Item.ItemList) { Schedule(item); }
    }

    internal static bool IsWeapon(Item? item) => item is { Removed: false, Prefab: not null } &&
        Config.Weapons.ContainsKey(item.Prefab.Identifier.Value);

    internal static Dictionary<string,string> Catalog(Item item) =>
        IsWeapon(item) ? Config.Recipes(Config.Weapons[item.Prefab.Identifier.Value]) : [];

    [HarmonyPostfix, HarmonyPatch(typeof(Item), MethodType.Constructor, typeof(Rectangle), typeof(ItemPrefab), typeof(Submarine), typeof(bool), typeof(ushort))]
    private static void OnCreated(Item __instance) => Schedule(__instance);

    internal static void Schedule(Item item)
    {
        if (!IsWeapon(item)) { return; }
        CoroutineManager.Invoke(() => { if (IsWeapon(item)) { Get(item); } }, 0.01f);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Item), nameof(Item.OnMapLoaded))]
    private static void OnLoaded(Item __instance)
    {
        if (!IsWeapon(__instance)) { return; }
        states.Remove(__instance);
        Get(__instance);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Item), nameof(Item.Remove))]
    private static void OnRemove(Item __instance) => Forget(__instance);

    private static void Forget(Item item)
    {
        pendingSync.Remove(item);
        if (!states.Remove(item)) { return; }
#if CLIENT
        GunsmithApi.RemoveState(item);
#else
        GunsmithRuntimeStates.Remove(item);
        GunsmithQuickAttachmentBarrelTransforms.ClearTransforms(item);
#endif
    }

    private static GunsmithSelection? Get(Item item)
    {
        if (!IsWeapon(item)) { return null; }
        if (states.TryGetValue(item, out var state)) { return state; }
        state = Config.Create(item.Prefab.Identifier.Value);
        if (state == null) { return null; }
        states[item] = state;
        string saved = GunsmithDataAccess.GetSavedState(item);
        state.Restore(saved);
#if CLIENT
        if (GameMain.Client != null)
        {
            state.Pending = saved.Length == 0;
            Apply(item, state);
            if (state.Pending) { RequestState(item, state, 3); }
            return state;
        }
#endif
        string preset = GunsmithNpcPresetPatch.GetPreset(item);
        bool applyPreset = saved.Length == 0 && preset.Length != 0 && state.ApplyPreset(preset);
        bool changed = Reconcile(item, state, clearEmpty: false);
        if (applyPreset || changed) { Save(item, state); }
        Apply(item, state);
        EnsureQuickItems(item, state, 3);
        return state;
    }

    private static void EnsureQuickItems(Item item, GunsmithSelection state, int retries)
    {
#if CLIENT
        if (GameMain.Client != null || Screen.Selected?.IsEditor == true) { return; }
#endif
        bool retry = false;
        foreach (var slot in state.QuickSlots())
        {
            if (state.At(slot.Path)?.Identifier is not { Length: > 0 } id || SlotItem(item, slot.Slot) != null) { continue; }
            if (!GunsmithQuickPartItemSpawner.Ensure(item, slot.Slot, id, createNetworkEvent: true)) { retry = true; }
        }
        if (retry && retries > 0)
        {
            CoroutineManager.Invoke(() =>
            {
                if (!item.Removed && states.GetValueOrDefault(item) == state) { EnsureQuickItems(item, state, retries - 1); }
            }, 0.25f);
        }
    }

#if CLIENT
    private static void RequestState(Item item, GunsmithSelection state, int retries)
    {
        GunsmithPartChangeClient.RequestState(item);
        if (retries == 0) { return; }
        CoroutineManager.Invoke(() =>
        {
            if (!item.Removed && states.GetValueOrDefault(item) == state && state.Pending)
                RequestState(item, state, retries - 1);
        }, 1f);
    }

    internal static void Receive(Item item, string saved)
    {
        if (!IsWeapon(item) || !GunsmithData.IsValidSavedState(saved)) { return; }
        var state = Config.Create(item.Prefab.Identifier.Value);
        if (state == null) { return; }
        state.UiPath = states.GetValueOrDefault(item)?.UiPath ?? "";
        state.Restore(saved);
        states[item] = state;
        Apply(item, state);
        RefreshLater(item, state);
    }
#endif

    private static void Save(Item item, GunsmithSelection state)
    {
#if CLIENT
        if (GameMain.Client != null) { return; }
#endif
        string saved = state.Encode();
        if (!GunsmithDataAccess.SetSavedState(item, saved)) { return; }
#if SERVER
        GunsmithDataAccess.BroadcastState(item);
#endif
    }

    internal static bool WantsQuickItem(Item item, int slot, Identifier identifier) =>
        states.TryGetValue(item, out var state) && SlotItem(item, slot) == null &&
        state.QuickSlots().Any(q => q.Slot == slot && state.At(q.Path)?.Identifier?.ToIdentifier() == identifier);

    internal static bool HasLowerRail(Item item) => states.TryGetValue(item, out var state) &&
        state.QuickSlots().Any(q => q.Key == "lower_rail" && state.At(q.Path)?.QuickAttachmentTransform?.MuzzleOutletOffset != null);

    private static void Apply(Item item, GunsmithSelection state)
    {
        string stats = state.TotalStats;
        string signature = $"{state.Encode()}|missingRequired:{(state.MissingRequired ? 1 : 0)}|stats:{stats}";
#if CLIENT
        ApplyVisuals(item, state, signature, stats);
#else
        GunsmithRuntimeStates.Set(item, GunsmithRuntimeStates.CreateState(signature, stats));
#endif
        GunsmithQuickAttachmentBarrelTransforms.ClearTransforms(item);
        foreach (var slot in state.QuickSlots())
        {
            if (slot.Anchor is not Vector2 anchor) { continue; }
            var muzzle = state.At(slot.Path)?.QuickAttachmentTransform?.MuzzleOutletOffset;
            if (slot.Key != "muzzle" && !(slot.Key == "lower_rail" && muzzle.HasValue)) { continue; }
            Vector2 point = anchor + (muzzle?.Vector ?? Vector2.Zero);
            if (!TryCanvasPointToItemLocal(item, point, out Vector2 local)) { continue; }
            GunsmithQuickAttachmentBarrelTransforms.RegisterTransform(item, slot.Key == "muzzle" ? "primary" : slot.Key, local.X, local.Y, 0);
        }
    }

    internal static bool TryCanvasPointToItemLocal(Item item, Vector2 point, out Vector2 local)
    {
        local = default;
        if (!states.TryGetValue(item, out var state)) { return false; }
        var canvas = state.Canvas;
        var world = state.Weapon.World;
        var origin = new Vector2(canvas.W, canvas.H) * (item.Prefab.Sprite?.RelativeOrigin ?? new Vector2(0.5f));
        var delta = (point - origin) * Math.Max(world.Scale, 0.01f);
        var (sin, cos) = MathF.SinCos(MathHelper.ToRadians(world.Rotation));
        var offset = world.Offset.Vector + new Vector2(delta.X * cos - delta.Y * sin, delta.X * sin + delta.Y * cos);
        local = new Vector2(offset.X, -offset.Y);
        return float.IsFinite(local.X) && float.IsFinite(local.Y);
    }

    private static Item? SlotItem(Item item, int index) =>
        item.OwnInventory is { } inventory && index >= 0 && index < inventory.Capacity ? inventory.GetItemAt(index) : null;

    [HarmonyPostfix, HarmonyPatch(typeof(ItemContainer), nameof(ItemContainer.OnItemContained), typeof(Item), typeof(bool))]
    private static void Contained(ItemContainer __instance, Item __0)
    {
        Schedule(__0);
        CheckSlot(__instance.Item, __0);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ItemInventory), nameof(ItemInventory.RemoveItem), typeof(Item))]
    private static void Removing(ItemInventory __instance, Item __0)
    {
        if (__instance.Owner is Item item) { CheckSlot(item, __0); }
    }

    private static void CheckSlot(Item item, Item contained)
    {
        if (!states.TryGetValue(item, out var state) || state.Mutating || item.OwnInventory == null) { return; }
        int index = item.OwnInventory.FindIndex(contained);
        if (index < 0 || !state.QuickSlots().Any(q => q.Slot == index) || !pendingSync.Add(item)) { return; }
        CoroutineManager.Invoke(() =>
        {
            if (pendingSync.Remove(item) && !item.Removed) { Sync(item); }
        }, 0.05f);
    }

    internal static void Sync(Item item)
    {
        if (Get(item) is not { } state || state.Mutating) { return; }
#if CLIENT
        if (GameMain.Client != null) { Refresh(item, state); return; }
#endif
        if (Reconcile(item, state, clearEmpty: true))
        {
            Save(item, state);
            Apply(item, state);
        }
#if SERVER
        else { GunsmithDataAccess.BroadcastState(item); }
#endif
    }

    private static bool Reconcile(Item item, GunsmithSelection state, bool clearEmpty)
    {
        bool changed = false;
        foreach (var group in state.QuickSlots().ToLookup(q => q.Slot))
        {
            Item? contained = SlotItem(item, group.Key);
            if (contained == null && !clearEmpty) { continue; }
            if (contained == null && GunsmithQuickPartItemSpawner.IsPending(item, group.Key)) { continue; }
            string? selected = null;
            Part? installed = null;
            if (contained != null)
            {
                foreach (var slot in group.OrderByDescending(q => state.At(q.Path) != null))
                {
                    installed = state.Candidates(slot.Path).FirstOrDefault(p =>
                        p.Identifier?.ToIdentifier() == contained.Prefab.Identifier &&
                        state.Accepts(slot.Path, p.Id, out _) && !state.Conflicts(slot.Path, p));
                    if (installed != null) { selected = slot.Path; break; }
                }
                if (selected == null && !clearEmpty) { continue; }
            }
            foreach (var slot in group)
            {
                Part? part = selected == slot.Path ? installed : null;
                if (contained == null && state.Accepts(slot.Path, Empty, out var empty) &&
                    (empty == null || !state.Conflicts(slot.Path, empty))) { part = empty; }
                if (state.At(slot.Path) == part) { continue; }
                state.Replace(slot.Path, part);
                changed = true;
            }
        }
        return changed;
    }

    private static IEnumerable<Item> InventoryItems(Character character, Item weapon)
    {
        if (character.Inventory == null) { yield break; }
        Stack<Inventory> pending = new();
        HashSet<Inventory> visited = [];
        pending.Push(character.Inventory);
        while (pending.TryPop(out var inventory))
        {
            if (inventory == weapon.OwnInventory || !visited.Add(inventory)) { continue; }
            foreach (var part in inventory.AllItemsMod)
            {
                if (part == weapon || part.Removed || part.IsInRemoveQueue) { continue; }
                yield return part;
                if (part.OwnInventory != null) { pending.Push(part.OwnInventory); }
            }
        }
    }

    internal static bool Change(Item item, Character actor, Item? workbench, string path, string id, bool quickMode = false)
    {
        if (actor?.Inventory == null || !GunsmithData.IsValidPartChange(path, id) ||
            Get(item) is not { } state || state.Pending || state.Mutating ||
            state.RootSlots.Any(r => r.Hidden && r.Path == path) || !GunsmithDataAccess.HasComponent(item) ||
            !state.Accepts(path, id, out var part) || (part != null && state.Conflicts(path, part))) { return false; }
        int? slot = state.QuickSlots().Where(q => q.Path == path).Select(q => (int?)q.Slot).FirstOrDefault();
        if (state.Weapon.RequiresWorkbench && workbench == null && !(quickMode && slot.HasValue)) { return false; }
#if CLIENT
        if (GameMain.Client != null && !slot.HasValue) { return GunsmithPartChangeClient.Submit(item, workbench, path, id); }
#else
        if (slot.HasValue) { return false; }
#endif
        if (state.At(path) == part) { return true; }
        Item? replacement = part?.Identifier is { Length: > 0 } identifier
            ? InventoryItems(actor, item).FirstOrDefault(i => i.Prefab.Identifier == identifier.ToIdentifier()) : null;
        if (part?.Identifier != null && replacement == null) { return false; }

        var previous = state.Installed.Where(p => Within(p.Key, path)).ToArray();
        var slots = state.QuickSlots().Where(q => Within(q.Path, path)).ToDictionary(q => q.Path, q => q.Slot);
        state.Replace(path, part);
        bool valid = GunsmithData.IsValidSavedState(state.Encode());
        state.Replace(path, null);
        foreach (var (key, original) in previous) { state.Installed[key] = original; }
        if (!valid) { return false; }

        state.Mutating = true;
        try
        {
#if CLIENT
            if (slot is int index)
            {
                if (item.OwnInventory == null || index >= item.OwnInventory.Capacity ||
                    (id != Empty && replacement == null)) { return false; }
                var existing = SlotItem(item, index);
                GunsmithHiddenQuickSlotsPatch.BeginQuickSlotMutation(item);
                try
                {
                    if (existing != null) { ReturnPhysical(existing, actor); }
                    if (replacement != null && !item.OwnInventory.TryPutItem(replacement, index, false, false, actor, true, false))
                    {
                        if (existing != null) { item.OwnInventory.TryPutItem(existing, index, false, false, actor, true, false); }
                        return false;
                    }
                }
                finally { GunsmithHiddenQuickSlotsPatch.EndQuickSlotMutation(item); }
                if (GameMain.Client != null) { Refresh(item, state); return true; }
                Reconcile(item, state, true);
            }
            else
#endif
            {
                // Resolve every return before consuming the replacement or moving inventory contents.
                List<ItemPrefab> returns = [];
                HashSet<Item> physical = [];
                foreach (var (key, installed) in previous)
                {
                    if (installed.Identifier is not { Length: > 0 } oldId) { continue; }
                    if (slots.TryGetValue(key, out int position))
                    {
                        // Wait for the slot event instead of returning a second copy of a moved item.
                        if (SlotItem(item, position) is not { } actual || actual.Prefab.Identifier != oldId.ToIdentifier()) { return false; }
                        physical.Add(actual);
                    }
                    else if (ItemPrefab.Prefabs.TryGet(oldId.ToIdentifier(), out ItemPrefab? prefab)) { returns.Add(prefab); }
                    else { return false; }
                }
                if ((returns.Count > 0 || replacement != null) && Entity.Spawner is not { Removed: false }) { return false; }
                if (replacement != null) { Entity.Spawner.AddItemToRemoveQueue(replacement); }
                foreach (var actual in physical) { ReturnPhysical(actual, actor); }
                foreach (var prefab in returns)
                {
                    Entity.Spawner.AddItemToSpawnQueue(prefab, actor.Inventory, null, null, _ =>
                    {
#if CLIENT
                        if (!item.Removed && states.GetValueOrDefault(item) == state) { Refresh(item, state); }
#endif
                    }, spawnIfInventoryFull: true);
                }
                state.Replace(path, part);
            }
            Save(item, state);
            Apply(item, state);
            return true;
        }
        finally { state.Mutating = false; }
    }

    private static void ReturnPhysical(Item item, Character actor)
    {
        if (!actor.Inventory.TryPutItem(item, actor, CharacterInventory.AnySlot, true, true, false))
        {
            item.Drop(actor, true, true);
        }
    }
}
