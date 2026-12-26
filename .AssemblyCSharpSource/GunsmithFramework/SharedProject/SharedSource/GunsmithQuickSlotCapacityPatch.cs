using System.Xml.Linq;

namespace GunsmithFramework
{
    [HarmonyPatch]
    public static class GunsmithQuickSlotCapacityPatch
    {
        private static readonly Dictionary<string, (int MaxSlot, string? Tags, IReadOnlyDictionary<int, string>? Items)>
            RulesByItemIdentifier = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, HashSet<int>> InjectedSlotsByItemIdentifier = new(StringComparer.OrdinalIgnoreCase);

        internal static void Reset()
        {
            RulesByItemIdentifier.Clear();
            InjectedSlotsByItemIdentifier.Clear();
        }

        public static void RegisterQuickSlotCapacity(string itemIdentifier, int maxSlot, string quickSlotTags)
            => RegisterQuickSlotCapacity(itemIdentifier, maxSlot, quickSlotTags, null);

        internal static void RegisterQuickSlotCapacity(string itemIdentifier, int maxSlot, string quickSlotTags,
            IReadOnlyDictionary<int, string>? slotItems)
        {
            if (string.IsNullOrWhiteSpace(itemIdentifier) || maxSlot < 0)
            {
                return;
            }

            RulesByItemIdentifier.TryGetValue(itemIdentifier, out var previous);
            RulesByItemIdentifier[itemIdentifier] = (Math.Max(maxSlot, previous.MaxSlot),
                string.IsNullOrWhiteSpace(quickSlotTags) ? previous.Tags : quickSlotTags, slotItems);
        }

        public static bool IsInjectedQuickSlot(string itemIdentifier, int slotIndex)
        {
            return !string.IsNullOrWhiteSpace(itemIdentifier) &&
                   InjectedSlotsByItemIdentifier.TryGetValue(itemIdentifier, out HashSet<int>? slots) &&
                   slots.Contains(slotIndex);
        }

        public static bool HasInjectedQuickSlots(string itemIdentifier)
        {
            return !string.IsNullOrWhiteSpace(itemIdentifier) &&
                   InjectedSlotsByItemIdentifier.TryGetValue(itemIdentifier, out HashSet<int>? slots) &&
                   slots.Count > 0;
        }

        [HarmonyPatch(typeof(Barotrauma.Items.Components.ItemContainer), MethodType.Constructor, typeof(Item), typeof(ContentXElement))]
        [HarmonyPrefix]
        private static void InjectGunsmithQuickSubContainers(Item item, ref ContentXElement element)
        {
            ContentXElement? gunsmithData = element.Parent?.GetChildElement("GunsmithData");
            string itemIdentifier = item?.Prefab?.Identifier.Value ?? string.Empty;
            bool hasRegisteredMaxSlot = RulesByItemIdentifier.TryGetValue(itemIdentifier, out var rules);
            int quickSlotStart = gunsmithData?.GetAttributeInt("quickslotstart", hasRegisteredMaxSlot ? 1 : -1) ?? (hasRegisteredMaxSlot ? 1 : -1);
            int maxQuickSlot = hasRegisteredMaxSlot
                ? rules.MaxSlot
                : gunsmithData?.GetAttributeInt("quickslotmax", -1) ?? -1;
            if (quickSlotStart < 0 || maxQuickSlot < quickSlotStart || maxQuickSlot >= 256)
            {
                return;
            }

            string? items = gunsmithData?.GetAttributeString("quickslotitems", "");
            string? explicitTags = gunsmithData?.GetAttributeString("quickslottags", "");
            var inferred = string.IsNullOrWhiteSpace(items) && string.IsNullOrWhiteSpace(explicitTags) ? rules.Items : null;
            string? tags = string.IsNullOrWhiteSpace(explicitTags) ? rules.Tags : explicitTags;

            void Configure(XElement sub, int index, bool added)
            {
                string? ids = inferred?.GetValueOrDefault(index) ?? items;
                var (attribute, value) = string.IsNullOrWhiteSpace(ids) ? ("tags", tags) : ("items", ids);
                bool exists = false;
                foreach (var rule in sub.GetChildElements("Containable"))
                {
                    rule.SetAttributeValue(rule.GetAttribute("setactive")?.Name ?? "setactive", "true");
                    exists |= (string?)rule.GetAttribute(attribute) == value;
                }
                if (!added && (exists || string.IsNullOrWhiteSpace(value))) { return; }
                // An unrestricted empty SubContainer accepts any item. Reserve gaps between bindings.
                if (string.IsNullOrWhiteSpace(value)) { attribute = "items"; value = GunsmithSelection.Empty; }
                sub.Add(new XElement("Containable", new XAttribute(attribute, value),
                    new XAttribute("hide", "true"), new XAttribute("itempos", "0,0"), new XAttribute("setactive", "true")));
            }

            // The prefab XML is shared across item instances and configuration reloads.
            element = new ContentXElement(element.ContentPackage, new XElement(element.Element));
            int index = element.GetAttributeInt("capacity", 0);
            foreach (var sub in element.GetChildElements("SubContainer").ToArray())
            {
                int end = index + sub.GetAttributeInt("capacity", 1);
                if (inferred is { Count: > 0 } && end - index > 1 && index <= maxQuickSlot && end > quickSlotStart)
                {
                    // Vanilla shares one restriction list across the entire subcontainer.
                    for (int i = index; i < end; i++)
                    {
                        var single = new XElement(sub.Element);
                        single.SetAttributeValue(sub.GetAttribute("capacity")!.Name, 1);
                        if (i >= quickSlotStart && i <= maxQuickSlot) { Configure(single, i, false); }
                        sub.Element.AddBeforeSelf(single);
                    }
                    sub.Remove();
                }
                else if (index >= quickSlotStart && end <= maxQuickSlot + 1)
                {
                    Configure(sub.Element, index, false);
                }
                index = end;
            }

            if (index > maxQuickSlot) { return; }
            if (!InjectedSlotsByItemIdentifier.TryGetValue(itemIdentifier, out HashSet<int>? injectedSlots))
            {
                injectedSlots = new HashSet<int>();
                InjectedSlotsByItemIdentifier[itemIdentifier] = injectedSlots;
            }

            for (; index <= maxQuickSlot; index++)
            {
                injectedSlots.Add(index);
                var sub = new XElement("SubContainer", new XAttribute("capacity", 1), new XAttribute("maxstacksize", 1));
                Configure(sub, index, true);
                element.Element.Add(sub);
            }
        }
    }
}
