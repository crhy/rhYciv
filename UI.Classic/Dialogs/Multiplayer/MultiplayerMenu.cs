using Model.Controls;
using Model.InterfaceActions;
using RhyCiv.Engine.IO;

namespace RhyCiv.UI.Classic.Dialogs.Multiplayer;

/// <summary>
/// The choice a networked game starts with: hold a world open for a rival, or
/// join one being held elsewhere.
/// </summary>
public class MultiplayerMenu : BaseDialogHandler
{
    public const string Title = "MULTIPLAYER";

    public MultiplayerMenu() : base(Title)
    {
    }

    public override IInterfaceAction HandleDialogResult(DialogResult result,
        Dictionary<string, ICivDialogHandler> civDialogHandlers, ClassicInterface civ2Interface)
    {
        if (result.SelectedButton == Labels.Cancel)
        {
            return civDialogHandlers[MainMenu.Title].Show(civ2Interface);
        }

        return result.SelectedIndex switch
        {
            0 => civ2Interface.StartMultiplayerHostGame(),
            _ => civDialogHandlers[MultiplayerJoin.Title].Show(civ2Interface)
        };
    }
}