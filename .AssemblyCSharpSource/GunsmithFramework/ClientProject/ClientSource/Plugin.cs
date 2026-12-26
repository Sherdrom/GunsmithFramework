using Barotrauma.Items.Components;
using Microsoft.Xna.Framework.Input;
using System.Xml.Linq;

namespace GunsmithFramework;

public partial class GunsmithFramework
{
    private static GunsmithKeySetting? openKey, quickOpenKey;

    partial void InitializePlatform()
    {
        var settings = PluginServiceProvider.GetService<ISettingsService>();
        var defaults = XElement.Load(Path.Combine(Package!.Dir, "ConfigClient.xml")).Element("Settings");
        GunsmithKeySetting Register(string name)
        {
            var element = defaults?.Elements("Setting").FirstOrDefault(e => (string?)e.Attribute("Name") == name);
            var key = new GunsmithKeySetting(name, element?.GetAttributeKeyOrMouse("Value", Keys.F1) ?? Keys.F1);
            settings.RegisterSetting(key);
            return key;
        }
        openKey = Register("OpenKey");
        quickOpenKey = Register("QuickOpenKey");
        GunsmithApi.Initialize();
        GunsmithQuickPartItemSpawner.BeginQuickSlotMutation = GunsmithHiddenQuickSlotsPatch.BeginQuickSlotMutation;
        GunsmithQuickPartItemSpawner.EndQuickSlotMutation = GunsmithHiddenQuickSlotsPatch.EndQuickSlotMutation;
        GunsmithPartChangeClient.Register();
        PluginServiceProvider.GetService<IDebugConsole>().RegisterCommand(
            "GunsmithFrameworkDebugState", "Inspect the held Gunsmith weapon", CommandFlags.DoNotRelayToServer,
            _ => GunsmithRuntime.DebugState(HeldWeapon(Character.Controlled)));
    }

    private static Item? HeldWeapon(Character? character)
    {
        if (character?.Inventory is not { } inventory) { return null; }
        var item = inventory.GetItemInLimbSlot(InvSlotType.RightHand);
        if (!GunsmithRuntime.IsWeapon(item)) { item = inventory.GetItemInLimbSlot(InvSlotType.LeftHand); }
        return GunsmithRuntime.IsWeapon(item) ? item : null;
    }

    [HarmonyPatch(typeof(Character), nameof(Character.ControlLocalPlayer))]
    private static class OpenGunsmith
    {
        [HarmonyPostfix]
        private static void Postfix(Character __instance)
        {
            bool shift = PlayerInput.KeyDown(Keys.LeftShift) || PlayerInput.KeyDown(Keys.RightShift);
            if ((shift ? quickOpenKey : openKey)?.Binding.IsHit() == true && HeldWeapon(__instance) is { } weapon)
            {
                GunsmithRuntime.Open(weapon, null, shift);
            }
        }
    }

    partial void DisposePlatform()
    {
        openKey?.Revert();
        openKey = quickOpenKey = null;
        GunsmithApi.Dispose();
    }
}

internal sealed class GunsmithKeySetting : StringSetting
{
    private static GUIButton? listening;
    private readonly KeyOrMouse defaultKey;
    internal KeyOrMouse Binding { get; private set; }

    internal GunsmithKeySetting(string name, KeyOrMouse key)
        : base(name.ToIdentifier(), key.ToString(), TextManager.Get($"GunsmithFramework.{name}.DisplayName"))
    {
        defaultKey = Binding = key;
        ToolTip = TextManager.Get($"GunsmithFramework.{name}.ToolTip");
        ShowInUI = true;
        SyncMode = SettingSyncMode.NoSync;
    }

    public override void Load(XElement element)
    {
        Binding = element.GetAttributeKeyOrMouse("value", defaultKey);
        Value = Binding.ToString();
    }

    public override void ResetToDefault()
    {
        base.ResetToDefault();
        Binding = defaultKey;
        listening = null;
    }

    public override void Apply()
    {
        base.Apply();
        Binding = Enum.TryParse(Value, out Keys key) ? new KeyOrMouse(key) :
            Enum.TryParse(Value, out MouseButton mouse) ? new KeyOrMouse(mouse) : defaultKey;
        listening = null;
    }

    public override void Revert()
    {
        base.Revert();
        listening = null;
    }

    public override void CreateUI()
    {
        MainUI = new GUIFrame(new RectTransform((1f, 0.1f), null), style: null);
        _ = new GUITextBlock(new RectTransform((0.65f, 1f), MainUI.RectTransform), Label, font: GUIStyle.SmallFont);
        var button = new GUIButton(new RectTransform((0.35f, 1f), MainUI.RectTransform, Anchor.TopRight),
            PendingValue, style: "GUITextBoxNoIcon") { ToolTip = ToolTip! };
        button.OnClicked = (btn, _) =>
        {
            listening = listening == btn ? null : btn;
            return true;
        };
        _ = new GUICustomComponent(new RectTransform(Vector2.Zero, MainUI.RectTransform), onUpdate: (_, _) =>
        {
            if (listening == button)
            {
                Keys key = PlayerInput.GetKeyboardState.GetPressedKeys().FirstOrDefault(PlayerInput.KeyHit);
                if (key != Keys.None)
                {
                    if (key != Keys.Escape) { PendingValue = key.ToString(); }
                    listening = null;
                }
                else if (PlayerInput.PrimaryMouseButtonClicked() && GUI.MouseOn is GUIButton other && other != button)
                {
                    listening = null;
                }
                else
                {
                    foreach (MouseButton mouse in Enum.GetValues<MouseButton>())
                    {
                        if (mouse == MouseButton.None || (mouse == MouseButton.PrimaryMouse && GUI.MouseOn == button)) { continue; }
                        if (!new KeyOrMouse(mouse).IsHit()) { continue; }
                        PendingValue = mouse.ToString();
                        listening = null;
                        break;
                    }
                }
            }
            button.Selected = listening == button;
            button.Text = button.Selected ? "..." : PendingValue;
        });
    }
}
