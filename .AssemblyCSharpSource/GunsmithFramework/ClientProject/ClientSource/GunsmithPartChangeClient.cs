using Barotrauma.Networking;

namespace GunsmithFramework
{
    internal static class GunsmithPartChangeClient
    {
        internal static void Register()
            => GunsmithFramework.Network.RegisterHandler<GunsmithMessage, PartState>(GunsmithMessage.State, ReceiveState);

        internal static bool Submit(Item item, Item? workbench, string slotPath, string partId)
        {
            if (GameMain.Client == null ||
                item == null ||
                item.Removed ||
                workbench?.Removed == true ||
                !Barotrauma.Items.Components.GunsmithData.IsValidPartChange(slotPath, partId))
            {
                return false;
            }

            try
            {
                GunsmithFramework.Network.Send(GunsmithMessage.ChangePart, new ChangePart(item.ID, workbench?.ID ?? 0, slotPath, partId));
                return true;
            }
            catch (Exception ex)
            {
                DebugConsole.AddWarning($"[GunsmithFramework] Failed to submit part change: {ex.Message}");
                return false;
            }
        }

        internal static bool RequestState(Item item)
        {
            if (GameMain.Client == null || item == null || item.Removed)
            {
                return false;
            }

            try
            {
                GunsmithFramework.Network.Send(GunsmithMessage.RequestState, new StateRequest(item.ID));
                return true;
            }
            catch (Exception ex)
            {
                DebugConsole.AddWarning($"[GunsmithFramework] Failed to request part state: {ex.Message}");
                return false;
            }
        }

        private static void ReceiveState(PartState message)
        {
            try
            {
                ushort itemId = message.Weapon;
                string state = message.State;
                if (Entity.FindEntityByID(itemId) is not Item item ||
                    item.Removed ||
                    !Barotrauma.Items.Components.GunsmithData.IsValidSavedState(state))
                {
                    return;
                }

                GunsmithDataAccess.SetSavedState(item, state);
                GunsmithRuntime.Receive(item, state);
            }
            catch (Exception ex)
            {
                DebugConsole.AddWarning($"[GunsmithFramework] Failed to receive part state: {ex.Message}");
            }
        }
    }
}
