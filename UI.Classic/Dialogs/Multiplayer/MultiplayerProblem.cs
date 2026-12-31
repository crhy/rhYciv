using Model.Controls;
using Model.Core;
using Model.InterfaceActions;

namespace RhyCiv.UI.Classic.Dialogs.Multiplayer;

/// <summary>
/// A networked game could not be started or joined, and why. Shown in place of
/// the game, because the alternative is a menu that appears to have done nothing.
/// </summary>
public class MultiplayerProblem : BaseDialogHandler
{
    public const string Title = "MULTIPLAYERPROBLEM";

    /// <summary>What went wrong, set before the dialog is shown.</summary>
    public static string Reason { get; set; } = string.Empty;

    public MultiplayerProblem() : base(Title)
    {
    }

    public override IInterfaceAction Show(ClassicInterface activeInterface)
    {
        Dialog.Title = "Multiplayer";
        Dialog.Text = ["The game could not be started.", "", Reason];
        Dialog.LineStyles = [TextStyles.Left];
        return new MenuAction(Dialog);
    }

    public override IInterfaceAction HandleDialogResult(DialogResult result,
        Dictionary<string, ICivDialogHandler> civDialogHandlers, ClassicInterface civ2Interface)
    {
        return civ2Interface.GetInitialAction();
    }
}