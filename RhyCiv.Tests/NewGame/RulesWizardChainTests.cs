using Model.Controls;
using Model.Core;
using Model.InterfaceActions;
using RhyCiv.Engine;
using RhyCiv.UI.Classic.Dialogs;
using RhyCiv.UI.Classic.Dialogs.NewGame;

namespace RhyCiv.Tests.NewGame;

/// <summary>
/// The new-game wizard's rules step (issue #47). The dialog that alters the rules
/// is superfluous for now: the ADVANCED six-checkbox dialog never came up when
/// "Advanced options" was clicked, and with that route gone the RULES screen was
/// left offering an option that did nothing. The chain skips the rules step
/// entirely -- BARBARITY advances straight to GENDER -- and the SelectRules and
/// AdvancedRules handlers stay in the tree so the step can be restored later.
/// </summary>
public class RulesWizardChainTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(),
        "rhyciv-tests-" + Guid.NewGuid().ToString("N"));

    public RulesWizardChainTests()
    {
        // Never the player's own configuration: remembering an answer writes it out.
        Settings.DataFolder = () => _folder;
    }

    public void Dispose()
    {
        Settings.DataFolder = () => Path.Combine(Path.GetTempPath(), "rhyciv-tests-unset");
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static Dictionary<string, ICivDialogHandler> BuildWizard()
    {
        var popups = new Dictionary<string, PopupBox>
        {
            ["BARBARITY"] = new() { Name = "BARBARITY", Title = "Barbarian activity", Options = ["Villages only"], Button = ["OK", "Cancel"] },
            ["RULES"] = new() { Name = "RULES", Title = "Game rules", Options = ["Standard conquest", "Advanced options"], Button = ["OK", "Cancel"] },
            ["GENDER"] = new() { Name = "GENDER", Title = "Leader", Options = ["Male", "Female"], Button = ["OK", "Cancel"] },
            ["MAINMENU"] = new() { Name = "MAINMENU", Title = "rhYciv", Options = ["New game"], Button = ["OK", "Exit"] },
        };

        var handlers = new Dictionary<string, ICivDialogHandler>
        {
            ["BARBARITY"] = new Barbarity(),
            ["RULES"] = new SelectRules(),
            ["GENDER"] = new SelectGender(),
            ["MAINMENU"] = new MainMenu(),
        };

        foreach (var handler in handlers.Values)
        {
            handler.UpdatePopupData(popups);
        }

        return handlers;
    }

    [Fact]
    public void BarbarityAdvancesStraightToGenderSkippingTheRulesStep()
    {
        var handlers = BuildWizard();

        var action = handlers["BARBARITY"].HandleDialogResult(new DialogResult("Ok", 0), handlers, null);

        var menu = Assert.IsType<MenuAction>(action);
        Assert.Equal(SelectGender.Title, menu.DialogElement.Name);
    }

    [Fact]
    public void RulesScreenNeverOpensTheAdvancedDialog()
    {
        var handlers = BuildWizard();

        var action = handlers["RULES"].HandleDialogResult(new DialogResult("Ok", 1), handlers, null);

        var menu = Assert.IsType<MenuAction>(action);
        Assert.Equal(SelectGender.Title, menu.DialogElement.Name);
    }
}