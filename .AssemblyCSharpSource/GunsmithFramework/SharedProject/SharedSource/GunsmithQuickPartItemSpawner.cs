using System.Runtime.CompilerServices;
using Barotrauma.Items.Components;

namespace GunsmithFramework
{
    internal static class GunsmithQuickPartItemSpawner
    {
        private static readonly ConditionalWeakTable<Item, HashSet<int>> PendingQuickPartSpawns = new();
        private static readonly FieldInfo? LoadedItemIdsField =
            typeof(ItemContainer).GetField("itemIds", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static int generation;

        internal static Action<Item>? BeginQuickSlotMutation { get; set; }
        internal static Action<Item>? EndQuickSlotMutation { get; set; }

        internal static void Reset()
        {
            generation++;
            PendingQuickPartSpawns.Clear();
            BeginQuickSlotMutation = null;
            EndQuickSlotMutation = null;
        }

        internal static bool IsPending(Item item, int slot) =>
            PendingQuickPartSpawns.TryGetValue(item, out var pending) && pending.Contains(slot);

        internal static bool Ensure(Item weaponItem, int slotIndex, string itemIdentifier, bool createNetworkEvent)
        {
            if (weaponItem.OwnInventory == null ||
                slotIndex < 0 ||
                slotIndex >= weaponItem.OwnInventory.slots.Length)
            {
                DebugConsole.NewMessage(
                    $"[GunsmithFramework] NPC preset quick-slot item '{itemIdentifier}' could not be inserted because '{weaponItem.Prefab.Identifier.Value}' slot {slotIndex} is unavailable.",
                    Color.Yellow,
                    false);
                return false;
            }

            Identifier identifier = itemIdentifier.ToIdentifier();
            Item? existing = weaponItem.OwnInventory.slots[slotIndex].FirstOrDefault();
            if (existing != null)
            {
                if (!existing.Removed && existing.Prefab.Identifier == identifier)
                {
                    return true;
                }
            }

            ItemPrefab? prefab = FindItemPrefab(itemIdentifier);
            if (prefab == null)
            {
                DebugConsole.ThrowError($"[GunsmithFramework] NPC preset quick-slot item prefab not found: {itemIdentifier}");
                return false;
            }

            if (Entity.Spawner == null || Entity.Spawner.Removed)
            {
                // Item.Load may still have reserved IDs that have not been instantiated yet.
                return false;
            }
            if (HasPendingLoadedItem(weaponItem.GetComponent<ItemContainer>(), slotIndex))
            {
                return false;
            }

            HashSet<int> pendingSpawns = PendingQuickPartSpawns.GetOrCreateValue(weaponItem);
            if (!pendingSpawns.Add(slotIndex))
            {
                return true;
            }

            int queuedGeneration = generation;
            Entity.Spawner.AddItemToSpawnQueue(prefab, weaponItem.WorldPosition, null, null, spawned =>
            {
                try
                {
                    if (queuedGeneration != generation ||
                        spawned == null ||
                        weaponItem.Removed ||
                        weaponItem.OwnInventory == null ||
                        !GunsmithRuntime.WantsQuickItem(weaponItem, slotIndex, identifier))
                    {
                        RemoveSpawnedItem(spawned);
                        return;
                    }

                    bool inserted = TryPutQuickPartItem(weaponItem, spawned, slotIndex, createNetworkEvent);
                    if (!inserted)
                    {
                        DebugConsole.ThrowError(
                            $"[GunsmithFramework] Failed to put NPC preset item '{itemIdentifier}' into '{weaponItem.Prefab.Identifier.Value}' slot {slotIndex}.");
                        RemoveSpawnedItem(spawned);
                    }
                }
                finally
                {
                    if (queuedGeneration == generation)
                    {
                        pendingSpawns.Remove(slotIndex);
                    }
                }
            });

            return true;
        }

        internal static bool HasPendingLoadedItem(ItemContainer? container, int slotIndex)
            => container != null &&
               LoadedItemIdsField?.GetValue(container) is List<ushort>[] itemIds &&
               slotIndex >= 0 &&
               slotIndex < itemIds.Length &&
               itemIds[slotIndex] is { Count: > 0 };

        private static bool TryPutQuickPartItem(Item weaponItem, Item spawned, int slotIndex, bool createNetworkEvent)
        {
            BeginQuickSlotMutation?.Invoke(weaponItem);
            try
            {
                return weaponItem.OwnInventory?.TryPutItem(
                    spawned,
                    slotIndex,
                    allowSwapping: false,
                    allowCombine: false,
                    user: null,
                    createNetworkEvent: createNetworkEvent,
                    ignoreCondition: false,
                    triggerOnInsertedEffects: true) == true;
            }
            finally
            {
                EndQuickSlotMutation?.Invoke(weaponItem);
            }
        }

        private static ItemPrefab? FindItemPrefab(string itemIdentifier)
        {
            Identifier identifier = itemIdentifier.ToIdentifier();
            if (ItemPrefab.Prefabs.TryGet(identifier, out ItemPrefab? prefab))
            {
                return prefab;
            }

            return (MapEntityPrefab.FindByIdentifier(identifier) ??
                    MapEntityPrefab.FindByName(itemIdentifier)) as ItemPrefab;
        }

        private static void RemoveSpawnedItem(Item? item)
        {
            if (item != null && !item.Removed)
            {
                Entity.Spawner.AddItemToRemoveQueue(item);
            }
        }
    }
}
