using Model.Core;
using RhyCiv.Engine;
using RhyCiv.Engine.IO;
using RhyCiv.UI.Classic.Dialogs.FileDialogs;

namespace RhyCiv.Tests.Dialogs;

/// <summary>
/// rq07 item 9: the main menu offers Load map, Load scenario and Load game, and
/// each was reported to open a file chooser titled "Select Map To Load".
/// <para>
/// The three handlers are discovered by reflection and each sets its own title in
/// <c>UpdatePopupData</c>; <c>FileDialogHandler.Show</c> then copies that title
/// onto the <c>FileAction</c> the main menu turns into a <c>FileDialog</c>. This
/// pins the mapping so a future edit cannot collapse the three back onto one.
/// </para>
/// </summary>
public class LoadDialogTitlesTests
{
    [Fact]
    public void EachLoadEntryTitlesItsOwnChooser()
    {
        Labels.UpdateLabels(null);
        var popup = new Dictionary<string, PopupBox>();

        var loadGame = (LoadGame)new LoadGame().UpdatePopupData(popup);
        var loadMap = (LoadMap)new LoadMap().UpdatePopupData(popup);
        var loadScenario = (LoadScenario)new LoadScenario().UpdatePopupData(popup);

        Assert.Equal(Labels.For(LabelIndex.SelectGameToLoad), loadGame.Title);
        Assert.Equal(Labels.For(LabelIndex.SelectMapToLoad), loadMap.Title);
        Assert.Equal(Labels.For(LabelIndex.SelectScenarioToLoad), loadScenario.Title);

        Assert.NotEqual(loadMap.Title, loadGame.Title);
        Assert.NotEqual(loadScenario.Title, loadGame.Title);
        Assert.DoesNotContain("Map", loadGame.Title);
        Assert.DoesNotContain("Scenario", loadGame.Title);
    }
}