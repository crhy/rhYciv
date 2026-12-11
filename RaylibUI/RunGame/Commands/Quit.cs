using Model.Input;
using RhyCiv.Engine;
using RhyCiv.Engine.IO;
using Model.Controls;
using JetBrains.Annotations;

namespace RaylibUI.RunGame.Commands;

/// <summary>
/// What Ok on the quit dialog does: back to the main menu, or off to the desktop.
/// </summary>
public enum QuitChoice
{
    MainMenu,
    Desktop
}

[UsedImplicitly]
public class Quit(GameScreen gameScreen)
    : AlwaysOnCommand(gameScreen, CommandIds.QuitGame, [new Shortcut(Key.Q, ctrl: true)])
{
    public override void Action()
    {
        // ReSharper disable once StringLiteralTypo
        GameScreen.ShowPopup("REALLYQUIT", DialogClick);
    }

    private void DialogClick(string button, int option, IList<bool>? _, IDictionary<string, string>? _2)
    {
        if (!Confirms(button))
        {
            return;
        }

        switch (ChoiceFor(option))
        {
            case QuitChoice.MainMenu:
                GameScreen.Main.ReloadMain();
                break;
            case QuitChoice.Desktop:
                GameScreen.Main.Close();
                break;
        }
    }

    /// <summary>
    /// Whether the clicked button is the dialog's Ok. The dialog's buttons are the
    /// ruleset's own text, and a ruleset's labels can name Ok another way -- a
    /// labels.txt renames Labels.Ok -- so comparing the clicked text with
    /// Labels.Ok exactly lets a differently-named Ok fall through: the popup
    /// closes and the game carries on, which reads as Quit doing nothing. This
    /// dialog offers Ok and Cancel and nothing else, so anything that is not
    /// Cancel is Ok.
    /// </summary>
    internal static bool Confirms(string button) =>
        !string.Equals(button, Labels.Cancel, StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(button, "Cancel", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What Ok does for the option the dialog reports. The dialog offers "Quit to
    /// the main menu" first and "Quit to the desktop" second, with the desktop
    /// one preselected, so Ok leaves the game unless the player picked the menu.
    /// Any option that is neither -- no choice carried at all, which is what
    /// happened when the dialog's options were never offered and the click had no
    /// answer to carry -- still leaves the game: Ok must never be a silent no-op.
    /// </summary>
    internal static QuitChoice ChoiceFor(int option) => option switch
    {
        0 => QuitChoice.MainMenu,
        _ => QuitChoice.Desktop
    };
}