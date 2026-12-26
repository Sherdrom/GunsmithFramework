using System.Runtime.Loader;
using System.Text.Json.Nodes;

namespace GunsmithFramework;

// LuaCs is optional. Its only input is a snapshot of the old RegisterPackage tables.
[HarmonyPatch]
internal static class GunsmithLuaHooks
{
#if CLIENT
    private const string LuaCsAssembly = "LuaCsForBarotraumaPluginClient";
#else
    private const string LuaCsAssembly = "LuaCsForBarotraumaPluginServer";
#endif
    private const string Register = "GunsmithFrameworkRegisterLegacyConfig";
    private static object? registeredOwner;
    private static Action<string>? unregister;
    private static string? registeredName;
    private static PropertyInfo? instance, hook;
    internal static bool HasRegisteredHooks => registeredOwner != null;

    // OnContentLoaded runs per package, before plugins higher in the list have initialized.
    [HarmonyPostfix, HarmonyPatch(typeof(ContentPackageManager.EnabledPackages), "SortContent")]
    internal static void OnPackagesSorted()
    {
        // LuaCs keeps its runtime copy in the default context even after the plugin is disabled.
        if (!PluginLoader.LoadedPlugins.Any(p => p.Assembly.GetName().Name == LuaCsAssembly))
        {
            if (HasRegisteredHooks) { Detach(); }
            return;
        }
        if (hook == null) { Initialize(PluginServiceProvider.GetService<IHarmonyProvider>().GetHarmony()); }
        Attach();
    }

    private static void Initialize(Harmony harmony)
    {
        var assembly = AssemblyLoadContext.Default.Assemblies.FirstOrDefault(a => a.GetName().Name == LuaCsAssembly);
        var service = assembly?.GetType("Barotrauma.LuaCs.PackageManagementService");
        var setup = assembly?.GetType("Barotrauma.LuaCsSetup");
        instance = setup?.GetProperty("Instance");
        hook = setup?.GetProperty("Hook");
        if (service?.GetMethod("ExecuteLoadedPackages") is not { } execute ||
            service.GetMethod("StopRunningPackages") is not { } stop || hook == null || instance == null)
        {
            DebugConsole.AddWarning("[GunsmithFramework] Cannot find the LuaCs configuration API.");
            return;
        }
        try
        {
            harmony.Patch(execute, prefix: new HarmonyMethod(typeof(GunsmithLuaHooks), nameof(BeforeExecute)));
            harmony.Patch(stop, postfix: new HarmonyMethod(typeof(GunsmithLuaHooks), nameof(Detach)));
        }
        catch (Exception ex)
        {
            DebugConsole.AddWarning($"[GunsmithFramework] LuaCs reload hooks unavailable: {ex.GetBaseException().Message}");
        }
    }

    private static void BeforeExecute()
    {
        // LuaCs can reset all callbacks without replacing its EventService instance.
        Clear();
        OnPackagesSorted();
    }

    private static void Attach()
    {
        try
        {
            if (instance?.GetValue(null) is not { } setup || hook?.GetValue(setup) is not { } owner || owner == registeredOwner) { return; }
            var methods = hook.PropertyType.GetMethods();
            var add = methods.Single(m => m.Name == "Add" && m.GetParameters().Length == 4);
            var remove = methods.Single(m => m.Name == "Remove");
            var callback = AccessTools.Method(typeof(GunsmithLuaHooks), nameof(Receive))
                .CreateDelegate(add.GetParameters()[2].ParameterType);
            add.Invoke(owner, [Register, Register, callback, null]);
            Track(owner, Register, name => remove.Invoke(owner, [name, name]));
            var call = methods.Single(m => m.Name == "Call" && !m.IsGenericMethod);
            call.Invoke(owner, ["GunsmithFrameworkExportLegacyConfigs", Array.Empty<object>()]);
        }
        catch (Exception ex)
        {
            DebugConsole.AddWarning($"[GunsmithFramework] LuaCs configuration bridge: {ex.GetBaseException().Message}");
        }
    }

    private static object Receive(object[] args)
    {
        try
        {
            if (args.OfType<string>().FirstOrDefault() is not { } json) { return false; }
            GunsmithConfigFile.RegisterLegacy(JsonNode.Parse(json)!.AsObject());
            return true;
        }
        catch (Exception ex)
        {
            DebugConsole.AddWarning($"[GunsmithFramework] Legacy configuration rejected: {ex.GetBaseException().Message}");
            return false;
        }
    }

    private static void Detach()
    {
        Clear();
        GunsmithConfigFile.ClearLegacy();
        GunsmithConfigFile.Refresh();
    }

    internal static void Track(object owner, string hookName, Action<string> remove)
    {
        if (!ReferenceEquals(registeredOwner, owner)) { Clear(); }
        registeredOwner = owner;
        registeredName = hookName;
        unregister = remove;
    }

    internal static void Clear()
    {
        try { if (registeredName != null) { unregister?.Invoke(registeredName); } }
        catch (Exception ex) { DebugConsole.AddWarning($"[GunsmithFramework] LuaCs cleanup: {ex.GetBaseException().Message}"); }
        registeredName = null;
        registeredOwner = null;
        unregister = null;
    }
}
