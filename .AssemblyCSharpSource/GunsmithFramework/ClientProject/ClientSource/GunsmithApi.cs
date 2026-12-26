namespace GunsmithFramework
{
    public static partial class GunsmithApi
    {
        internal const string ReloadDepthBridgeHookName = "GunsmithFrameworkResolveAttachmentDepth";

        private static readonly ConcurrentDictionary<Item, GunsmithSpriteState> spriteStates = new();
        private static readonly object stateLock = new();
        private static readonly ConcurrentDictionary<Identifier, byte> WeaponTags = new();
        public static bool IsReady { get; private set; }

        private const string ReloadKey = "GunsmithFramework.Client.Resolve";
        private static readonly Func<string, object[], object?> resolver = (name, args) => name switch
        {
            ReloadDepthBridgeHookName => ResolveReloadDepthBridge(args),
            GunsmithQuickAttachmentTransformService.ReloadBridgeHookName => GunsmithQuickAttachmentTransformService.ResolveReloadBridge(args),
            _ => null
        };

        internal static object? CallReloadBridge(string hookName, params object[] args)
        {
            var active = AppDomain.CurrentDomain.GetData(ReloadKey) as Func<string, object[], object?>;
            return active == resolver ? null : active?.Invoke(hookName, args);
        }

        public static void Initialize()
        {
            lock (stateLock) { IsReady = true; }
            AppDomain.CurrentDomain.SetData(ReloadKey, resolver);
        }

        internal static void ClearWeaponTags() => WeaponTags.Clear();

        public static void RegisterWeaponTags(string tagSpec)
        {
            foreach (string rawTag in tagSpec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!string.IsNullOrWhiteSpace(rawTag))
                {
                    WeaponTags.TryAdd(rawTag.ToIdentifier(), 0);
                }
            }
        }

        internal static bool UsesWorldLayers(Item item, Sprite? active)
            => GunsmithRuntime.IsWeapon(item) && GunsmithRuntime.Config.Weapons[item.Prefab.Identifier.Value].Owner.IsXml
                ? !item.Prefab.BrokenSprites.Any(broken => broken.Sprite == active)
                : active == item.Prefab.Sprite ||
                  (WeaponTags.Keys.Any(item.HasTag) && !item.Prefab.BrokenSprites.Any(broken => broken.Sprite == active));

        public static bool ApplyFromLua(Item item, string signature, string layerSpec, string inventorySpec, string worldSpec, string statsSpec, string managedItemSpec, int width, int height)
            => Apply(item, signature, layerSpec, inventorySpec, worldSpec, statsSpec, width, height);

        internal static bool Apply(Item item, string signature, string layerSpec, string inventorySpec, string worldSpec, string statsSpec, int width, int height)
        {
            if (item == null || string.IsNullOrWhiteSpace(signature)) { return false; }
            lock (stateLock)
            {
                if (!IsReady || item.Removed) { return false; }
                if (string.IsNullOrWhiteSpace(layerSpec))
                {
                    spriteStates.TryRemove(item, out _);
                }
                else
                {
                    string key = BuildSpriteSignature(layerSpec, inventorySpec, worldSpec, width, height);
                    if (!spriteStates.TryGetValue(item, out var state) || state.Signature != key)
                    {
                        var layers = ParseLayers(layerSpec);
                        if (layers.IsEmpty) { return false; }
                        Rectangle canvas = new(0, 0, Math.Max(width, 1), Math.Max(height, 1));
                        spriteStates[item] = new GunsmithSpriteState(key, canvas,
                            CalculateContentBounds(layers, canvas.Width, canvas.Height), layers,
                            canvas.Size.ToVector2() * (item.Prefab.Sprite?.RelativeOrigin ?? new Vector2(0.5f)),
                            ParseWorldSettings(worldSpec), ParseInventorySettings(inventorySpec), item.Prefab.ContentPackage);
                    }
                }
                GunsmithRuntimeStates.Set(item, GunsmithRuntimeStates.CreateState(signature, statsSpec));
                return true;
            }
        }

        public static void ClearFromLua(Item item)
        {
            if (item != null) { RemoveState(item); }
        }

        internal static bool TryGetValidState(Item item, out GunsmithSpriteState state)
            => spriteStates.TryGetValue(item, out state!);

        internal static void ClearRoundSprites()
        {
            lock (stateLock) { spriteStates.Clear(); }
        }

        internal static bool TryCanvasPointToItemLocal(Item item, Vector2 canvasPoint, out Vector2 localPoint)
        {
            localPoint = Vector2.Zero;
            if (!TryGetValidState(item, out GunsmithSpriteState state))
            {
                return GunsmithRuntime.TryCanvasPointToItemLocal(item, canvasPoint, out localPoint);
            }

            Vector2 delta = (canvasPoint - state.CanvasOrigin) * Math.Max(state.WorldSettings.Scale, 0.01f);
            Vector2 textureOffset = state.WorldSettings.Offset + Rotate(delta, MathHelper.ToRadians(state.WorldSettings.RotationDegrees));
            localPoint = new Vector2(textureOffset.X, -textureOffset.Y);
            return true;
        }

        internal static bool TryGetSpriteSignature(Item item, out string signature)
        {
            signature = string.Empty;
            if (!TryGetValidState(item, out GunsmithSpriteState state))
            {
                return false;
            }

            signature = state.Signature;
            return true;
        }

        public static bool TryGetAttachmentDepth(Item weaponItem, Item attachmentItem, out float depth)
        {
            depth = 0.0f;
            if (weaponItem == null || attachmentItem == null || weaponItem.Removed || attachmentItem.Removed)
            {
                return false;
            }

            if (!IsReady)
            {
                return TryGetReloadedAttachmentDepth(weaponItem, attachmentItem, out depth);
            }

            return TryGetAttachmentDepthLocal(weaponItem, attachmentItem, out depth);
        }

        private static bool TryGetAttachmentDepthLocal(Item weaponItem, Item attachmentItem, out float depth)
        {
            depth = 0.0f;
            if (!TryGetValidState(weaponItem, out GunsmithSpriteState state) || state.Layers.IsEmpty)
            {
                return false;
            }

            if (!TryGetAttachmentLayer(state, attachmentItem, out GunsmithLayer layer))
            {
                return false;
            }

            Sprite? world = UsesWorldLayers(weaponItem, weaponItem.activeSprite) ? weaponItem.Prefab.Sprite : weaponItem.activeSprite;
            float baseDepth = world?.Depth ?? attachmentItem.Sprite?.Depth ?? 0.0f;
            int minOrder = state.Layers[0].Order;
            int maxOrder = state.Layers[^1].Order;
            if (minOrder == maxOrder)
            {
                depth = MathHelper.Clamp(baseDepth, 0.0f, 0.999f);
                return true;
            }

            float normalizedOrder = MathHelper.Clamp((layer.Order - minOrder) / (float)(maxOrder - minOrder), 0.0f, 1.0f);
            const float maxDepthOffset = 0.0025f;
            float depthOffset = MathHelper.Lerp(maxDepthOffset, -maxDepthOffset, normalizedOrder);
            depth = MathHelper.Clamp(baseDepth + depthOffset, 0.0f, 0.999f);
            return true;
        }

        internal static object? ResolveReloadDepthBridge(object?[] args)
        {
            if (args.Length != 3 ||
                args[0] is not Item weaponItem ||
                args[1] is not Item attachmentItem ||
                !TryGetAttachmentDepth(weaponItem, attachmentItem, out float depth))
            {
                return false;
            }

            args[2] = depth;
            return true;
        }

        private static bool TryGetReloadedAttachmentDepth(Item weaponItem, Item attachmentItem, out float depth)
        {
            depth = 0.0f;
            object[] payload = { weaponItem, attachmentItem, 0.0f };
            if (GunsmithApi.CallReloadBridge(ReloadDepthBridgeHookName, payload) is not true ||
                payload[2] is not float resolvedDepth ||
                !float.IsFinite(resolvedDepth))
            {
                return false;
            }

            depth = resolvedDepth;
            return true;
        }

        private static bool TryGetAttachmentLayer(GunsmithSpriteState state, Item attachmentItem, out GunsmithLayer layer)
        {
            string itemIdentifier = attachmentItem.Prefab.Identifier.Value;
            if (!string.IsNullOrWhiteSpace(itemIdentifier))
            {
                foreach (GunsmithLayer candidate in state.Layers)
                {
                    if (string.Equals(candidate.ItemIdentifier, itemIdentifier, StringComparison.OrdinalIgnoreCase))
                    {
                        layer = candidate;
                        return true;
                    }
                }

                foreach (GunsmithLayer candidate in state.Layers)
                {
                    if (string.Equals(candidate.PartId, itemIdentifier, StringComparison.OrdinalIgnoreCase))
                    {
                        layer = candidate;
                        return true;
                    }
                }
            }

            layer = null!;
            return false;
        }

        internal static void RemoveState(Item item)
        {
            ForgetItem(item);
            ClearItemVisuals(item);
        }

        internal static void ForgetItem(Item item)
        {
            lock (stateLock)
            {
                spriteStates.TryRemove(item, out _);
                GunsmithRuntimeStates.Remove(item);
            }
        }

        internal static void ClearItemVisuals(Item item)
        {
            GunsmithQuickSlotLayoutPatch.ClearLayouts(item);
            GunsmithQuickAttachmentBarrelTransforms.ClearTransforms(item);
            GunsmithQuickAttachmentTransformService.ClearItemState(item);
            GunsmithHiddenQuickSlotsPatch.ClearItemState(item);
            GunsmithQuickSlotLightPatch.ClearItemState(item);
        }

        public static void Dispose()
        {
            lock (stateLock)
            {
                IsReady = false;
                if (ReferenceEquals(AppDomain.CurrentDomain.GetData(ReloadKey), resolver))
                {
                    AppDomain.CurrentDomain.SetData(ReloadKey, null);
                }
                spriteStates.Clear();
            }
            GunsmithGui.Reset();
            GunsmithFabricatorClientPatch.Reset();
            GunsmithQuickSlotLightPatch.ClearAllState();
            GunsmithHiddenQuickSlotsPatch.Reset();
            GunsmithQuickSlotLayoutPatch.ClearAllLayouts();
            GunsmithQuickAttachmentTransformService.ClearAllState();
            WeaponTags.Clear();

            GunsmithLayerRenderer.ClearAssets();
        }
    }
}
