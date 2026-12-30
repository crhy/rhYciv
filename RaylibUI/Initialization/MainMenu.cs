using RhyCiv.Engine;
using RhyCiv.Engine.IO;
using Model;
using Model.Core;
using Model.InterfaceActions;
using Model.Interface;
using RaylibUtils;
using RhyCiv.UI.Classic;
using Model.Controls;
using Raylib_CSharp.Rendering;
using Raylib_CSharp.Colors;
using RaylibUI.BasicTypes.Controls;
using RaylibUI.Controls;

namespace RaylibUI.Initialization;

public class MainMenu : BaseScreen
{
    private readonly Action _shutdownApp;
    private readonly Action<IGame, IDictionary<string, string?>?> _startGame;
    private IInterfaceAction _currentAction;
    private List<ImagePanel> _imagePanels = new();
    private ScreenBackground? _background;
    
    private SoundData? _sndMenuLoop;

    public MainMenu(Main main, Action shutdownApp, Action<IGame, IDictionary<string, string?>?> startGame, Sound soundManager) : base(main)
    {
        _shutdownApp = shutdownApp;
        _startGame = startGame;
        
        InterfaceChanged(soundManager);

        _currentAction = main.ActiveInterface.GetInitialAction();
        ProcessAction(_currentAction);
        StartMainMenuTest();
    }

    // RHYCIV_MAINMENU_TEST=NAME (or a zero-based index) chooses that main-menu
    // option and presses its first button a couple of seconds after start, so the
    // screen an option leads to can be reached headlessly - the Load Game file
    // dialog included. It prints the action the option produced and, for a file
    // dialog, the directory the dialog was handed and whether that directory
    // exists, which is what decides the fallback below.
    private void StartMainMenuTest()
    {
        var wanted = Environment.GetEnvironmentVariable("RHYCIV_MAINMENU_TEST");
        if (string.IsNullOrWhiteSpace(wanted))
        {
            return;
        }

        MainWindow.Schedule("mainmenu-test", TimeSpan.FromSeconds(2), () =>
        {
            var options = new[] { "New game", "Load map", "Custom world", "Load scenario", "Load game", "Quick start" };
            var index = int.TryParse(wanted, out var pos) ? pos : Array.IndexOf(options, wanted);
            if (index < 0 || index >= options.Length)
            {
                Console.WriteLine($"mainmenu-test: no option '{wanted}'");
                return;
            }

            var action = MainWindow.ActiveInterface.ProcessDialog(_currentAction.Name,
                new Model.Controls.DialogResult(Labels.Ok, index));
            Console.WriteLine($"mainmenu-test: '{wanted}' -> {action.GetType().Name}");
            if (action is Model.InterfaceActions.FileAction fileAction)
            {
                Console.WriteLine($"mainmenu-test: InitialDirectory='{fileAction.FileInfo.InitialDirectory}' " +
                                  $"exists={Directory.Exists(fileAction.FileInfo.InitialDirectory)}");
            }
            ProcessAction(action);
        });
    }

    private void ProcessAction(IInterfaceAction action)
    {
        _currentAction = action;
        switch (action)
        {
            case StartGame start:
                _sndMenuLoop?.Stop();
                _startGame(start.Game, start.ViewData);
                break;
            case ExitAction:
                _shutdownApp();
                break;
            case MenuAction menuAction:
            {
                var menu = menuAction.DialogElement;
                UpdateDecorations(menu);


                    ShowDialog(new CivDialog(MainWindow, menu, HandleButtonClick));
                    break;
            }
            case FileAction fileAction:
                _imagePanels.Clear();
                
                var initialDirectory = Directory.Exists(fileAction.FileInfo.InitialDirectory)
                    ? fileAction.FileInfo.InitialDirectory
                    : Settings.GameDataPath;
                ShowDialog(new FileDialog(MainWindow,fileAction.FileInfo.Title, initialDirectory, (fileName) =>
                {
                    return fileAction.FileInfo.Filters.Any(filter => filter.IsMatch(fileName));
                }, HandleFileSelection));
                break;
        }
    }

    private bool HandleFileSelection(string? fileName)
    {
        DialogResult res;
        if (!string.IsNullOrWhiteSpace(fileName))
        {
            res = new DialogResult("Ok", 0,
                TextValues: new Dictionary<string, string> { { "FileName", fileName } });
        }
        else
        {
            res = new DialogResult("Cancel", 1);
        }

        ProcessAction(MainWindow.ActiveInterface.ProcessDialog(_currentAction.Name, res));
        return true;
    }

    private void UpdateDecorations(DialogElements dialog)
    {
        var existingPanels = _imagePanels.ToList();
        var newPanels = new List<ImagePanel>();
        foreach (var d in dialog.Decorations)
        {
            var key = d.Image.GetKey();
            var existing = existingPanels.FirstOrDefault(p => p.Key == key);
            if (existing != null)
            {
                existingPanels.Remove(existing);
                newPanels.Add(existing);
                existing.Location = d.Location;
            }
            else
            {
                var panel = new ImagePanel(MainWindow.ActiveInterface, key, d.Image, d.Location);
                newPanels.Add(panel);
            }
        }
        _imagePanels = newPanels;
    }



    private void HandleButtonClick(string button, int selectedIndex, IList<bool>? checkboxStates,
        IDictionary<string, string>? textBoxValues)
    {
        if (_currentAction.Name == RhyCiv.UI.Classic.Dialogs.MainMenu.Title && button == Labels.Cancel)
        {
            _shutdownApp();
            return;
        }

        ProcessAction(MainWindow.ActiveInterface.ProcessDialog(_currentAction.Name,
            new DialogResult(button, selectedIndex, checkboxStates, TextValues: textBoxValues)));

    }

    public override void Draw(bool pulse)
    {
        _sndMenuLoop?.MusicUpdateCall();
        
        var screenWidth = DisplayScale.Width;
        var screenHeight = DisplayScale.Height;

        var titleImg = MainWindow.ActiveInterface.ScenTitleImage;
        if (titleImg != null)
        {
            var titleTexture = TextureCache.GetImage(titleImg, MainWindow.ActiveInterface);
            Graphics.ClearBackground(_background?.Background ?? new Color(143, 123, 99, 255));
            Graphics.DrawTexture(titleTexture, (screenWidth - titleTexture.Width) / 2, (screenHeight - titleTexture.Height) / 2, Color.White);
        }
        else if (_background is not { } background)
        {
            Graphics.ClearBackground(new Color(143, 123, 99, 255));
        }
        else
        {
            Graphics.ClearBackground(background.Background);
            Graphics.DrawTexture(background.CentreImage, (screenWidth - background.CentreImage.Width) / 2, (screenHeight - background.CentreImage.Height) / 2, Color.White);
        }
        foreach (var panel in _imagePanels)
        {
            if (titleImg == null)
                panel.Draw();
        }

        DrawMusicProgress(screenWidth, screenHeight);
        
        base.Draw(pulse);
    }

    private void DrawMusicProgress(int screenWidth, int screenHeight)
    {
        if (_sndMenuLoop is not { IsMusicLoaded: true } music)
        {
            return;
        }

        const int width = 250;
        const int height = 28;
        var x = screenWidth - width - 8;
        var y = screenHeight - height - 8;
        Graphics.DrawRectangle(x, y, width, height, new Color(0, 0, 0, 190));
        Graphics.DrawRectangle(x + 2, y + height - 5, width - 4, 3, new Color(63, 63, 63, 255));
        Graphics.DrawRectangle(x + 2, y + height - 5,
            (int)((width - 4) * music.MusicProgress), 3, new Color(255, 223, 79, 255));

        var elapsed = TimeSpan.FromSeconds(music.MusicElapsed);
        var duration = TimeSpan.FromSeconds(music.MusicDuration);
        var label = $"♪ {music.DisplayName}  {elapsed:m\\:ss}/{duration:m\\:ss}";
        const int fontSize = 16;
        var textSize = TextRendering.Measure(Fonts.Arial, label, fontSize, 0f);
        TextRendering.Draw(Fonts.Arial, label,
            new System.Numerics.Vector2(x + 7, y + (height - textSize.Y) / 2f - 1),
            fontSize, 0f, Color.White);
    }

    public override void InterfaceChanged(Sound soundManager)
    {
        _sndMenuLoop?.Stop();
        _sndMenuLoop = soundManager.PlayCiv2DefaultSound("MENULOOP",true);

        _background = CreateBackgroundImage();
    }

    public ScreenBackground? CreateBackgroundImage()
    {
        var backGroundImage = MainWindow.ActiveInterface.PicSources["backgroundImage"][0];
        if (backGroundImage != null)
        {
            var img = Images.ExtractBitmap(backGroundImage, MainWindow.ActiveInterface);
            var colour = img.GetColor(0, 0);
            return new ScreenBackground(colour, TextureCache.GetImage(backGroundImage, MainWindow.ActiveInterface));
        }

        return null;
    }
}
