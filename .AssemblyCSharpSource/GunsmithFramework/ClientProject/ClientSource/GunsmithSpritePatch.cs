namespace GunsmithFramework
{
    [HarmonyPatch]
    [HarmonyAfter("SpritePatch")]
    public static class GunsmithSpritePatch
    {
        [HarmonyPatch]
        [HarmonyAfter("SpritePatch")]
        private static class WorldDraw
        {
            private static MethodBase TargetMethod()
            {
                Type[] args = [typeof(SpriteBatch), typeof(bool), typeof(bool), typeof(Color?), typeof(float?)];
                return typeof(Item).GetMethod(nameof(Item.Draw), [.. args, typeof(float?)])
                    ?? typeof(Item).GetMethod(nameof(Item.Draw), args)
                    ?? throw new MissingMethodException(typeof(Item).FullName, nameof(Item.Draw));
            }

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
            {
                var active = AccessTools.Field(typeof(Item), "activeSprite");
                var drawTiled = AccessTools.Method(typeof(Sprite), nameof(Sprite.DrawTiled),
                    [typeof(ISpriteBatch), typeof(Vector2), typeof(Vector2), typeof(float), typeof(Vector2?),
                     typeof(Color?), typeof(Vector2?), typeof(Vector2?), typeof(float?)]);
                var sprite = generator.DeclareLocal(typeof(Sprite));
                bool captured = false;
                foreach (var instruction in instructions)
                {
                    if (instruction.LoadsField(active))
                    {
                        // The first read follows broken-sprite selection. Keep the selected sprite local to this draw.
                        if (!captured)
                        {
                            yield return instruction;
                            yield return new(OpCodes.Ldarg_0);
                            yield return CodeInstruction.Call(typeof(GunsmithSpritePatch), nameof(WorldSprite));
                            yield return new(OpCodes.Dup);
                            yield return new(OpCodes.Stloc, sprite);
                            captured = true;
                        }
                        else
                        {
                            yield return new CodeInstruction(OpCodes.Pop).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                            yield return new(OpCodes.Ldloc, sprite);
                        }
                    }
                    else if (instruction.Calls(drawTiled))
                    {
                        yield return CodeInstruction.Call(typeof(GunsmithSpritePatch), nameof(DrawTiled))
                            .MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    }
                    else { yield return instruction; }
                }
                if (!captured) { throw new InvalidOperationException("Item.Draw has no active sprite read"); }
            }
        }

        private static Sprite? WorldSprite(Sprite? active, Item item)
        {
            if (active == null || !GunsmithApi.TryGetValidState(item, out var state) || !GunsmithApi.UsesWorldLayers(item, active))
            {
                return active;
            }
            var sprite = GunsmithLayerRenderer.For(state, item)?.World;
            if (sprite == null) { return active; }
            // The host temporarily toggles effects and can return early when drawing a held item.
            sprite.effects = item.Prefab.Sprite.effects;
            return sprite;
        }

        private static void DrawTiled(Sprite sprite, ISpriteBatch batch, Vector2 position, Vector2 target,
            float rotation, Vector2? origin, Color? color, Vector2? start, Vector2? scale, float? depth)
        {
            if (sprite is GunsmithLayerRenderer.LayerSprite layers)
            {
                // Item.Draw supplies no origin, start offset or extra tile rotation.
                layers.DrawTile(batch, position, target, color ?? Color.White, scale ?? Vector2.One, depth ?? sprite.Depth);
            }
            else { sprite.DrawTiled(batch, position, target, rotation, origin, color, start, scale, depth); }
        }

        [HarmonyPatch(typeof(Barotrauma.Items.Components.ItemContainer), nameof(Barotrauma.Items.Components.ItemContainer.DrawContainedItems))]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> DrawContained(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var sprite = generator.DeclareLocal(typeof(Sprite));
            var getter = AccessTools.PropertyGetter(typeof(MapEntity), nameof(MapEntity.Sprite));
            bool captured = false;
            MethodInfo? previous = null;
            foreach (var instruction in instructions)
            {
                // The container also reads its own depth. Substitute only contained.Item.Sprite.
                if (instruction.Calls(getter) && previous is { Name: "get_Item", DeclaringType.Name: "ContainedItem" })
                {
                    if (!captured)
                    {
                        yield return CodeInstruction.Call(typeof(GunsmithSpritePatch), nameof(ContainedSprite))
                            .MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                        yield return new(OpCodes.Dup);
                        yield return new(OpCodes.Stloc, sprite);
                        captured = true;
                    }
                    else
                    {
                        yield return new CodeInstruction(OpCodes.Pop).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                        yield return new(OpCodes.Ldloc, sprite);
                    }
                }
                else { yield return instruction; }
                previous = instruction.operand as MethodInfo;
            }
            if (!captured) { throw new InvalidOperationException("Container draw has no contained item sprite"); }
        }

        private static Sprite ContainedSprite(Item item)
            => GunsmithApi.TryGetValidState(item, out var state) && GunsmithLayerRenderer.For(state, item) is { } renderer
                ? renderer.World : item.Sprite;

        internal static Sprite? InventorySprite(Item item)
            => GunsmithApi.TryGetValidState(item, out var state) && GunsmithLayerRenderer.For(state, item) is { } renderer
                ? renderer.Inventory : item.OverrideInventorySprite;

        [HarmonyPatch(typeof(Item), nameof(Item.Remove))]
        [HarmonyPrefix]
        private static void ClearItemVisuals(Item __instance) => GunsmithApi.ClearItemVisuals(__instance);

        [HarmonyPatch(typeof(Item), nameof(Item.Remove))]
        [HarmonyPostfix]
        private static void RemoveSpriteState(Item __instance) => GunsmithApi.ForgetItem(__instance);

        [HarmonyPatch(typeof(GameSession), nameof(GameSession.EndRound))]
        [HarmonyPostfix]
        private static void ClearRoundSprites() => GunsmithApi.ClearRoundSprites();

        [HarmonyPatch(typeof(GUI), nameof(GUI.Update))]
        [HarmonyPrefix]
        private static void KeepWindowVisible()
        {
            if (GunsmithGui.ActiveWindowForInputBlock != null) { GunsmithGui.RefreshWindow(); }
        }
    }

    [HarmonyPatch]
    internal static class GunsmithInventorySpritePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Inventory), nameof(Inventory.DrawSlot));
            var front = AccessTools.Method(typeof(Inventory), nameof(Inventory.DrawFront));
            // Release builds put the drag pass in a local function. Match its name without the compiler's ordinal.
            yield return AccessTools.GetDeclaredMethods(typeof(Inventory))
                .FirstOrDefault(m => m.Name.StartsWith("<DrawFront>g__DrawDragRelated|", StringComparison.Ordinal)) ?? front;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var getter = AccessTools.PropertyGetter(typeof(Item), nameof(Item.OverrideInventorySprite));
            bool found = false;
            foreach (var instruction in instructions)
            {
                if (!instruction.Calls(getter)) { yield return instruction; continue; }
                found = true;
                yield return CodeInstruction.Call(typeof(GunsmithSpritePatch), nameof(GunsmithSpritePatch.InventorySprite))
                    .MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
            }
            if (!found) { throw new InvalidOperationException("Inventory draw has no item icon selection"); }
        }
    }
}
