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
        if (button != Labels.Ok)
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