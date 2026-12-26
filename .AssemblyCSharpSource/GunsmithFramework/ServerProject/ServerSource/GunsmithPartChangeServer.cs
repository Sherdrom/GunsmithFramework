using Barotrauma.Items.Components;
using Barotrauma.Networking;
using System.Runtime.CompilerServices;

namespace GunsmithFramework
{
    internal static class GunsmithPartChangeServer
    {
        private sealed class LegacyRequestState { internal double NextAllowed; }
        private static readonly ConditionalWeakTable<Client, LegacyRequestState> LegacyRequests = new();

        internal static void Register()
        {
            GunsmithFramework.Network.RegisterHandler<GunsmithMessage, ChangePart>(GunsmithMessage.ChangePart, ReceivePartChange);
            GunsmithFramework.Network.RegisterHandler<GunsmithMessage, StateRequest>(GunsmithMessage.RequestState, ReceiveStateRequest);
        }

        private static void ReceiveStateRequest(StateRequest message, Client client)
        {
            try
            {
                ushort itemId = message.Weapon;
                if (Entity.FindEntityByID(itemId) is not Item item || !GunsmithRuntime.IsWeapon(item))
                {
                    return;
                }

                string state = GunsmithDataAccess.GetSavedState(item);
                if (!GunsmithData.IsValidSavedState(state))
                {
                    return;
                }

                SendState(item, state, client);
            }
            catch (Exception ex)
            {
                DebugConsole.AddWarning($"[GunsmithFramework] Failed to handle part state request: {ex.Message}");
            }
        }

        private static void ReceivePartChange(ChangePart message, Client client)
        {
            try
            {
                if (Entity.FindEntityByID(message.Weapon) is Item weapon)
                {
                    TryApplyPartChange(weapon, client, message.Workbench, message.Path, message.Part);
                }
            }
            catch (Exception ex)
            {
                DebugConsole.AddWarning($"[GunsmithFramework] Failed to handle part change: {ex.Message}");
            }
        }

        private static bool TryApplyPartChange(Item weapon, Client client, ushort workbenchItemId, string slotPath, string partId)
        {
            if (weapon.Removed || client.Character is not { } character || !GunsmithData.IsValidPartChange(slotPath, partId))
            {
                return false;
            }
            bool hasWorkbench = workbenchItemId != 0;
            Item? workbench = hasWorkbench ? Entity.FindEntityByID(workbenchItemId) as Item : null;
            if (!hasWorkbench)
            {
                if (!GunsmithData.CanClientSubmitPartChange(weapon.IsOwnedBy(character), weapon.CanClientAccess(client)))
                {
                    return false;
                }
            }
            else
            {
                bool workbenchResolved = workbench is { Removed: false };
                Fabricator? fabricator = workbenchResolved ? workbench!.GetComponent<Fabricator>() : null;
                if (!CanClientSubmitPartChangeAtWorkbench(
                    weapon.IsOwnedBy(character), workbenchResolved,
                    fabricator != null && GunsmithFabricatorRecipeFilterPatch.IsEnabledFabricator(fabricator),
                    workbenchResolved && workbench!.CanClientAccess(client)))
                {
                    return false;
                }
            }

            return GunsmithRuntime.Change(weapon, character, workbench, slotPath, partId);
        }

        internal static bool TryAcceptLegacyRequest(ref double nextAllowed, double now)
        {
            if (now < nextAllowed) { return false; }
            nextAllowed = now + 0.25;
            return true;
        }

        internal static void ReceiveLegacyRequest(Item item, Client client, string? slotPath, string? partId)
        {
            if (item == null || item.Removed || client?.Connection == null) { return; }
            LegacyRequestState gate = LegacyRequests.GetValue(client, _ => new LegacyRequestState());
            if (!TryAcceptLegacyRequest(ref gate.NextAllowed, Timing.TotalTime)) { return; }
            try
            {
                if (slotPath != null && partId != null && TryApplyPartChange(item, client, 0, slotPath, partId)) { return; }
                SendState(item, GunsmithDataAccess.GetSavedState(item), client);
            }
            catch (Exception ex)
            {
                DebugConsole.AddWarning($"[GunsmithFramework] Failed to handle legacy request: {ex.Message}");
            }
        }

        internal static void SendState(Item item, string state, Client? client = null)
        {
            if (!GunsmithData.IsValidSavedState(state)) { return; }
            PartState response = new(item.ID, state);
            if (client == null) { GunsmithFramework.Network.Broadcast(GunsmithMessage.State, response); }
            else { GunsmithFramework.Network.SendToClient(client, GunsmithMessage.State, response); }
        }

        internal static bool CanClientSubmitPartChangeAtWorkbench(
            bool weaponOwnedByCharacter,
            bool workbenchResolved,
            bool workbenchEnabled,
            bool canClientAccessWorkbench)
            => weaponOwnedByCharacter && workbenchResolved && workbenchEnabled && canClientAccessWorkbench;
    }
}
