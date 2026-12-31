using Model.Controls;
using Model.Core;
using Model.InterfaceActions;
using RhyCiv.Engine.IO;
using RhyCiv.Engine.Net;

namespace RhyCiv.UI.Classic.Dialogs.Multiplayer;

/// <summary>
/// Where to join a game being hosted: the machine holding it, and the port it is
/// listening on.
/// </summary>
public class MultiplayerJoin : BaseDialogHandler
{
    public const string Title = "MULTIPLAYERJOIN";

    public MultiplayerJoin() : base(Title)
    {
    }

    public override ICivDialogHandler UpdatePopupData(Dictionary<string, PopupBox> popups)
    {
        var res = base.UpdatePopupData(popups);
        res.Dialog.TextBoxes = new List<TextBoxDefinition>
        {
            new() { Index = 0, Name = "Address", CharLimit = 60, InitialValue = "localhost", Width = 220 },
            new() { Index = 1, Name = "Port", CharLimit = 6, InitialValue = MultiplayerSession.DefaultPort.ToString(), Width = 80 }
        };
        return res;
    }

    public override IInterfaceAction HandleDialogResult(DialogResult result,
        Dictionary<string, ICivDialogHandler> civDialogHandlers, ClassicInterface civ2Interface)
    {
        if (result.SelectedButton == Labels.Cancel)
        {
            return civDialogHandlers[MultiplayerMenu.Title].Show(civ2Interface);
        }

        var address = result.TextValues?.TryGetValue("Address", out var typed) == true &&
                      !string.IsNullOrWhiteSpace(typed)
            ? typed
            : "localhost";

        var port = result.TextValues?.TryGetValue("Port", out var typedPort) == true &&
                   int.TryParse(typedPort, out var parsed)
            ? parsed
            : MultiplayerSession.DefaultPort;

        return civ2Interface.JoinMultiplayerGame(address, port);
    }
}