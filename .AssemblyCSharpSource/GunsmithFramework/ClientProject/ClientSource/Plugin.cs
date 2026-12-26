using Barotrauma.Items.Components;
using Microsoft.Xna.Framework.Input;
using System.Xml.Linq;

namespace GunsmithFramework;

public partial class GunsmithFramework
{
    private static GunsmithKeySetting? openKey, quickOpenKey;
    private ISettingsService? settings;
    private readonly ConditionalWeakTable<GUIComponent, object?> settingsRows = new();

    partial void InitializePlatform()
    {
        settings = PluginServiceProvider.GetService<ISettingsService>();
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
        settings.OverrideUI = content =>
        {
            var header = new GUITextBlock(new RectTransform((1f, 0.06f), content.RectTransform),
                TextManager.Get("GunsmithFramework.OpenKey.DisplayCategory").Fallback("Gunsmith Framework"),
                font: GUIStyle.SubHeadingFont, textAlignment: Alignment.CenterLeft);
            settingsRows.Add(header, null);
            settingsRows.Add(openKey.AddRow(content), null);
            settingsRows.Add(quickOpenKey.AddRow(content), null);
        };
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
        if (settings != null) { settings.OverrideUI = null; }
        settings = null;
        foreach (var (row, _) in settingsRows) { row.RectTransform.Parent = null; }
        settingsRows.Clear();
        openKey?.Revert();
        openKey = quickOpenKey = null;
        GunsmithApi.Dispose();
    }
}

internal sealed class GunsmithKeySetting : StringSetting
{
    private static GunsmithKeySetting? listening;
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
        Binding = ParseBinding(Value);
        listening = null;
    }

    private KeyOrMouse ParseBinding(string value) =>
        Enum.TryParse(value, out Keys key) ? new KeyOrMouse(key) :
        Enum.TryParse(value, out MouseButton mouse) ? new KeyOrMouse(mouse) : defaultKey;

    internal LocalizedString DisplayBinding
    {
        get
        {
            var name = ParseBinding(PendingValue).Name;
            return Identifier == "QuickOpenKey" ? "Shift + " + name : name;
        }
    }

    public override void Revert()
    {
        base.Revert();
        listening = null;
    }

    internal GUILayoutGroup AddRow(GUIFrame content)
    {
        listening = null;
        var row = new GUILayoutGroup(new RectTransform((1f, 0.07f), content.RectTransform),
            isHorizontal: true, childAnchor: Anchor.CenterLeft) { Stretch = true };
        _ = new GUITextBlock(new RectTransform((0.6f, 1f), row.RectTransform), Label,
            textAlignment: Alignment.CenterLeft) { ToolTip = ToolTip!, AutoScaleHorizontal = true };
        var button = new GUIButton(new RectTransform((0.4f, 1f), row.RectTransform),
            DisplayBinding, style: "GUITextBoxNoIcon") { ToolTip = ToolTip! };
        button.TextBlock.AutoScaleHorizontal = true;
        button.OnClicked = (_, _) =>
        {
            listening = listening == this ? null : this;
            return true;
        };
        string? displayed = PendingValue;
        _ = new GUICustomComponent(new RectTransform(Vector2.Zero, row.RectTransform), onUpdate: (_, _) =>
        {
            button.Enabled = CanClientEdit;
            if (listening == this && !button.Enabled) { listening = null; }
            if (listening == this)
            {
                Keys key = PlayerInput.GetKeyboardState.GetPressedKeys().FirstOrDefault(k =>
                    k is not (Keys.LeftShift or Keys.RightShift) && PlayerInput.KeyHit(k));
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
            button.Selected = listening == this;
            string? next = button.Selected ? null : PendingValue;
            if (displayed == next) { return; }
            displayed = next;
            button.Text = button.Selected ? TextManager.Get("GunsmithFramework.PressKey") : DisplayBinding;
        }) { IgnoreLayoutGroups = true };
        return row;
    }
}
