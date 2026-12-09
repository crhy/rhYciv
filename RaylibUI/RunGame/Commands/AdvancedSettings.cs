using JetBrains.Annotations;
using RhyCiv.Engine;
using RhyCiv.Engine.IO;
using Model;
using Model.Controls;
using Model.Images;
using Model.Input;
using RaylibUI.Initialization;

namespace RaylibUI.RunGame.Commands;

/// <summary>
/// The settings that are not part of ordinary play: the rules the player opts
/// into, and the development menus.
/// <para>
/// All of them are off until they are asked for, and all are remembered
/// between sessions, so turning the cheat menu on once is enough. The rules
/// are the ones that change the game itself -- pollution left on the map long
/// enough will start changing terrain, a unit bought through diplomacy can
/// be moved the turn it is bought, and giving the units in one area their
/// orders together changes the order the game walks the army in -- so none
/// is something to have happen to somebody who has not chosen it.
/// </para>
/// </summary>
[UsedImplicitly]
public class AdvancedSettings(GameScreen gameScreen) : IGameCommand
{
    public string Id => CommandIds.AdvancedSettings;

    public Shortcut[] ActivationKeys { get; set; } = [new(Key.A, ctrl: true)];

    public CommandStatus Status => CommandStatus.Normal;

    public bool Update()
    {
        return true;
    }

    public void Action()
    {
        gameScreen.ShowPopup("ADVANCEDSETTINGS", DialogClick,
            checkboxStates: (List<bool>)
            [
                Settings.GlobalWarmingEnabled, Settings.CheatMenuEnabled, Settings.EditorMenuEnabled,
                Settings.BoughtUnitsMoveAtOnce, Settings.NearbyUnitsFirstEnabled,
                Settings.MapOverlayNotificationsEnabled, false,
                Settings.InterfaceFont == InterfaceFontStyle.Classic
            ]);
    }

    private void DialogClick(string button, int _, IList<bool>? checkboxes, IDictionary<string, string>? _2)
    {
        if (button != Labels.Ok || checkboxes is not { Count: >= 8 })
        {
            return;
        }

        // Not a setting so much as a button that looks like one: ticking it puts
        // the tutorial back for somebody who wants to see it again, and it is
        // unticked the next time this dialog opens because it has already happened.
        if (checkboxes[6])
        {
            Settings.ForgetTutorials();
        }

        var menusChanged = Settings.CheatMenuEnabled != checkboxes[1] ||
                           Settings.EditorMenuEnabled != checkboxes[2];

        Settings.SetAdvancedSettings(checkboxes[0], checkboxes[1], checkboxes[2],
            checkboxes[3], checkboxes[4], checkboxes[5]);

        var classicSerif = checkboxes[7];
        var fontChanged = Settings.InterfaceFont == InterfaceFontStyle.Classic != classicSerif;

        Settings.SetInterfaceFont(classicSerif ? InterfaceFontStyle.Classic : InterfaceFontStyle.Sans);

        if (fontChanged)
        {
            // Re-bake the atlases for the newly chosen typeface; the interface reads
            // the same font slots, so the next frame picks up the swap without
            // rebuilding any window.
            Helpers.LoadFonts();
        }

        if (menusChanged)
        {
            gameScreen.RebuildMenus();
        }
    }

    public bool Checked => false;
    public MenuCommand? Command { get; set; }
    public string ErrorDialog => string.Empty;
    public DialogImageElements? ErrorImage => null;
    public string? Name => "Advanced Settings";
}
