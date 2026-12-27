using Barotrauma.Items.Components;
using Barotrauma.Networking;

namespace GunsmithFramework;

internal enum GunsmithMessage { ChangePart, RequestState, State }
[NetworkSerialize]
internal readonly record struct ChangePart(ushort Weapon, ushort Workbench, string Path, string Part) : INetSerializableStruct;
[NetworkSerialize]
internal readonly record struct StateRequest(ushort Weapon) : INetSerializableStruct;
[NetworkSerialize]
internal readonly record struct PartState(ushort Weapon, string State) : INetSerializableStruct;

public partial class GunsmithFramework : IBarotraumaPlugin
{
    public static ContentPackage? Package { get; private set; }
    internal static IGameNetwork Network { get; private set; } = null!;

    public void Init()
    {
        Package = PluginServiceProvider.GetService<IContentPackageRetrievalService>().ContentPackage;
        PluginServiceProvider.GetService<IItemComponentRegistrar>().RegisterItemComponent<GunsmithData>();
        PluginServiceProvider.GetService<IContentFileRegistrar>().RegisterContentFile<GunsmithConfigFile>();
        Network = PluginServiceProvider.GetService<IGameNetwork>();
        Network.RegisterNetworkHeaders<GunsmithMessage>();
        InitializePlatform();
        PluginServiceProvider.GetService<IHarmonyProvider>().PatchAll();
        var console = PluginServiceProvider.GetService<IDebugConsole>();
        console.RegisterCommand("GunsmithFrameworkValidate", "Validate Gunsmith packages",
            CommandFlags.DoNotRelayToServer, _ => GunsmithConfigFile.Validate());
        console.RegisterCommand("GunsmithFrameworkValidationSelfTest", "Check rejection of invalid Gunsmith definitions",
            CommandFlags.DoNotRelayToServer, _ => GunsmithConfigFile.SelfTest());
    }

    public void OnContentLoaded()
    {
        GunsmithQuickAttachmentBarrelSelectorPatch.PatchOptionalVce(
            PluginServiceProvider.GetService<IHarmonyProvider>().GetHarmony());
        GunsmithConfigFile.Refresh();
    }

    public void Dispose()
    {
        GunsmithLuaHooks.Clear();
        GunsmithConfigFile.Clear();
        GunsmithRuntime.Clear();
        DisposePlatform();
        GunsmithQuickAttachmentBarrelSelectorPatch.Reset();
        GunsmithQuickSlotCapacityPatch.Reset();
        GunsmithQuickAttachmentBarrelTransforms.ClearAllTransforms();
        GunsmithErgonomicsAimPatch.Reset();
        GunsmithNpcPresetPatch.Reset();
        GunsmithQuickPartItemSpawner.Reset();
        GunsmithRuntimeStates.Clear();
        Package = null;
        Network = null!;
    }

    partial void InitializePlatform();
    partial void DisposePlatform();
}
