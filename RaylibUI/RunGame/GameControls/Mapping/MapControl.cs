using System.Numerics;
using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.Events;
using RhyCiv.Engine.IO;
using RhyCiv.Engine.MapObjects;
using Raylib_CSharp.Transformations;
using Raylib_CSharp.Textures;
using RaylibUI.BasicTypes.Controls;
using RaylibUI.RunGame.GameControls.Mapping.Views;
using RaylibUI.RunGame.GameModes;
using Model;
using Model.Core;
using Model.Core.Mapping;
using Model.Interface;
using Raylib_CSharp.Rendering;
using Raylib_CSharp.Colors;
using Raylib_CSharp.Fonts;
using Raylib_CSharp.Interact;
using RaylibUI.Controls;
using Raylib_CSharp.Collision;
using Path = RhyCiv.Engine.Units.Path;

namespace RaylibUI.RunGame.GameControls.Mapping;

public class MapControl : BaseControl
{
    public override bool CanFocus => true;
    private readonly GameScreen _gameScreen;
    private readonly IGame _game;
    private Texture2D? _backgroundImage;
    private int _viewWidth,_viewHeight;
    private Padding _padding;
    private HeaderLabel? _headerLabel;
    private IUserInterface _active;
    private Button _zoomInButton, _zoomOutButton;
    private float _zoomBtnScale;
    private bool _middlePanning, _middleMoved, _middleReset;
    private Vector2 _middleDrag;
    private readonly List<CityData> _cityDetails = new();
    private PathPreviewKey? _pathPreviewKey;
    private Path? _pathPreview;
    private Tile? _zocCulpritTile;
    private DateTime _zocCulpritUntil;

    private readonly Queue<IGameView> _animationQueue = new();
    private IGameView _currentView;
    
    public MapControl(GameScreen gameScreen, IGame game, Rectangle initialBounds, LocalPlayer player) : base(gameScreen)
    {
        Location = new(initialBounds.X, initialBounds.Y);
        Width = (int)initialBounds.Width;
        Height = (int)initialBounds.Height;
        _currentBounds = initialBounds;
        _gameScreen = gameScreen;
        _game = game;
        _active = gameScreen.MainWindow.ActiveInterface;
        
        _headerLabel = new HeaderLabel(gameScreen, _active.Look, $"{_game.GetPlayerCiv.Adjective} {Labels.For(LabelIndex.Map)}", 
            fontSize: _active.Look.HeaderLabelFontSizeNormal);

        _padding = _active.GetPadding(_headerLabel?.TextSize.Y ?? 0, false);

        _zoomBtnScale = _padding.Top > 30 ? 1.4f : 1.0f;   // MGE=1.4f, ToT=1.0f
        _zoomInButton = new Button(Controller, String.Empty, backgroundImage: _active.PicSources["zoomIn"][0], imageScale: _zoomBtnScale);
        _zoomOutButton = new Button(Controller, String.Empty, backgroundImage: _active.PicSources["zoomOut"][0], imageScale: _zoomBtnScale);
        _zoomInButton.Click += (_, _) =>
        {
            if (_gameScreen.Zoom < GameScreen.MaximumZoom)
                _gameScreen.TriggerMapEvent(new MapEventArgs(MapEventType.ZoomChange) { Zoom = _gameScreen.Zoom + 1 });
        };
        _zoomOutButton.Click += (_, _) =>
        {
            if (_gameScreen.Zoom > GameScreen.MinimumZoom)
                _gameScreen.TriggerMapEvent(new MapEventArgs(MapEventType.ZoomChange) { Zoom = _gameScreen.Zoom - 1 });
        };
        SetDimensions();
        Controls = [_headerLabel, _zoomInButton, _zoomOutButton];

        _currentView =
            _gameScreen.ActiveMode.GetDefaultView(gameScreen, null, _viewHeight, _viewWidth, ForceRedraw);

        gameScreen.OnMapEvent += MapEventTriggered;
        player.OnUnitEvent += UnitEventTriggered;
        Click += OnClick;
        MouseDown += OnMouseDown;
    }

    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        var tile = GetTileAtMousePosition();
        if(tile == null) return;
        _gameScreen.ActiveMode.MouseDown(tile);
    }

    /// <summary>
    /// How many moves may be waiting to be watched at once.
    /// <para>
    /// Every move the player can see is composed into a small film the moment the
    /// engine reports it, and every rival civilisation now plays its whole turn on
    /// one press of End Turn. Without a limit, a turn in which a dozen visible
    /// units marched past would build a dozen films before the frame ended, and
    /// then hold the player watching them for several seconds. Past this many the
    /// move is simply not animated: the map is redrawn instead, so the units are
    /// still where they should be.
    /// </para>
    /// </summary>
    private const int MaxQueuedAnimations = 12;

    /// <summary>
    /// How long the ring around the enemy whose zone of control refused a move
    /// stays up (#157): long enough to outlast reading the dialog that names the
    /// same enemy.
    /// </summary>
    private const int ZocCulpritRingSeconds = 8;

    private void UnitEventTriggered(object sender, UnitEventArgs e)
    {
        switch (e.EventType)
        {
            // Unit movement animation event was raised
            case UnitEventType.MoveCommand:
            {
                if (e is MovementEventArgs mo)
                {
                    if (_animationQueue.Count >= MaxQueuedAnimations)
                    {
                        _gameScreen.ForceRedraw();
                        break;
                    }

                    _animationQueue.Enqueue(new MoveAnimation(_gameScreen, mo, _animationQueue.LastOrDefault(_currentView), _viewHeight, _viewWidth, ForceRedraw));
                }

                break;
            }
            case UnitEventType.Attack:
            {
                if (e is CombatEventArgs combatEventArgs)
                {
                    if (_animationQueue.Count >= MaxQueuedAnimations)
                    {
                        _gameScreen.ForceRedraw();
                        break;
                    }

                    _animationQueue.Enqueue(new AttackAnimation(_gameScreen, combatEventArgs, _animationQueue.LastOrDefault(_currentView), _viewHeight, _viewWidth, ForceRedraw));
                }
                break;
            }
            case UnitEventType.MovementBlocked:
            {
                if (e is MovementBlockedEventArgs blocked && blocked.Reason == BlockedReason.Zoc &&
                    blocked.CausedBy is { CurrentLocation: { } culpritTile })
                {
                    // The zone of control has no art of its own, so the enemy that
                    // owns it is ringed on the map for a few seconds (#157): the
                    // dialog names the same enemy, the ring shows where it stands.
                    _zocCulpritTile = culpritTile;
                    _zocCulpritUntil = DateTime.Now.AddSeconds(ZocCulpritRingSeconds);
                    _gameScreen.ForceRedraw();
                }
                break;
            }
            case UnitEventType.NewUnitActivated:
            {
                _gameScreen.SetViewAnchor(null);
                //animType = AnimationType.Waiting;
                //if (IsActiveSquareOutsideMapView) MapViewChange(Map.ActiveXY);
                //UpdateMap();
                break;
            }
        }
    }

    public override void OnResize()
    {
        if (Bounds.Equals(_currentBounds)) return;
        _currentBounds = Bounds;
        base.OnResize();

        SetDimensions();
        NextView();
        //ShowTile(_selectedTile);
    }

    private void SetDimensions()
    {
        _headerLabel.Visible = !_gameScreen.ToTPanelLayout;
        _zoomInButton.Visible = !_gameScreen.ToTPanelLayout;
        _zoomOutButton.Visible = !_gameScreen.ToTPanelLayout;

        _padding = _gameScreen.ToTPanelLayout ?
            _active.GetPadding(0, false) :
            _active.GetPadding(_headerLabel.TextSize.Y, false);

        _backgroundImage?.Unload();
        _backgroundImage = ImageUtils.PaintDialogBase(_active, Width, Height, _padding, noWallpaper:true);

        if (!_gameScreen.ToTPanelLayout)
        {
            _headerLabel.Location = new(100, 0);
            _headerLabel.Width = Width - 200;
            _headerLabel.Height = _padding.Top;
            _zoomInButton.Location = new(11, 7);
            _zoomInButton.Width = _zoomInButton.GetPreferredWidth();
            _zoomInButton.Height = _zoomInButton.GetPreferredHeight();
            _zoomOutButton.Location = new(11 + _zoomInButton.Width + 2, 7);
            _zoomOutButton.Width = _zoomOutButton.GetPreferredWidth();
            _zoomOutButton.Height = _zoomOutButton.GetPreferredHeight();
        }

        _viewWidth = Width - _padding.Left - _padding.Right;
        _viewHeight = Height - _padding.Top - _padding.Bottom;
    }

    public void RefreshResolution()
    {
        if (Math.Abs(_currentView.RenderScale - DisplayScale.Factor) <= 0.001f)
        {
            return;
        }

        ForceRedraw = true;
        NextView();
    }

    

    private void OnClick(object? sender, MouseEventArgs mouseEventArgs)
    {
        try
        {
            _gameScreen.Focused = this;
            var tile = GetTileAtMousePosition();
            if (tile == null)
            {
                return;
            }

            _gameScreen.SetViewAnchor(null);

            if (_gameScreen.ActiveMode.MapClicked(tile, mouseEventArgs.Button))
            {
                _gameScreen.ForceRedraw();
                MapViewChange(tile);
            }
        }
        finally
        {
            _gameScreen.ActiveMode.MouseClear();
        }
    }

    private Tile? GetTileAtMousePosition() => TileAtScreenPosition(GetRelativeMousePosition());

    /// <summary>
    /// The square under a point of the view, given in the view's own coordinates
    /// -- inside the padding rather than outside it.
    /// </summary>
    internal Tile? TileAtViewPosition(Vector2 inView) =>
        TileAtScreenPosition(inView + new Vector2(_padding.Left, _padding.Top));

    private Tile? TileAtScreenPosition(Vector2 clickPosition)
    {
        if (clickPosition.X < _padding.Left + _padding.Right || clickPosition.X > _viewWidth + _padding.Left + _padding.Right || clickPosition.Y < _padding.Top || clickPosition.Y > _padding.Top + _viewHeight)
        {
            return null;
        }

        var map = _gameScreen.CurrentMap;
        var dim = _gameScreen.TileCache.GetDimensions(map, _gameScreen.Zoom);
        var clickedTilePosition = clickPosition - new Vector2(_padding.Left, _padding.Top) + _currentView.Offsets;
        var y = Math.DivRem((int)clickedTilePosition.Y, dim.HalfHeight, out var yRemainder);
        var odd = y % 2 == 1;
        var clickX = (int)(odd ? clickedTilePosition.X - dim.HalfWidth : clickedTilePosition.X);
        if (clickX < 0)
        {
            if (map.Flat)
            {
                clickX = 0;
            }
            else
            {
                clickX += dim.TotalWidth;
            }
        }
        else if (clickX > dim.TotalWidth)
        {
            if (map.Flat)
            {
                clickX = dim.TotalWidth - 1;
            }
            else
            {
                clickX -= dim.TotalWidth;
            }
        }

        var x = Math.DivRem(clickX, dim.TileWidth, out var xRemainder);

        if (xRemainder < dim.HalfWidth && y > 0)
        {
            if (yRemainder *  dim.HalfWidth + xRemainder *  dim.HalfHeight < dim.DiagonalCut)
            {
                y -= 1;
                if (!odd)
                {
                    x -= 1;
                    if (x < 0)
                    {
                        x = map.Flat ? 0 : map.Tile.GetLength(0) - 1;
                    }
                }
            }
        }
        else if (xRemainder > dim.HalfWidth)
        {
            if ((dim.TileWidth - xRemainder) *  dim.HalfHeight + yRemainder *  dim.HalfWidth < dim.DiagonalCut)
            {
                y -= 1;
                if (odd)
                {
                    x += 1;
                    if (x == map.Tile.GetLength(0))
                    {
                        if (map.Flat)
                        {
                            x -= 1;
                        }
                        else
                        {
                            x = 0;
                        }
                    }
                }
            }
        }

        if (0 <= y && y < map.Tile.GetLength(1))
        {
            x = Utils.WrapNumber(2 * x + _currentView.Xshift, 2 * map.XDim) / 2;
            return map.Tile[x, y];
        }

        return null;
    }

    private void MapViewChange(Tile tile)
    {
        if(_currentView.IsDefault && _currentView.Location != tile)
        {
            NextView();
        }
    }

    private void MapEventTriggered(object sender, MapEventArgs e)
    {
        switch (e.EventType)
        {
            case MapEventType.MinimapViewChanged:
                {
                    _gameScreen.SetViewAnchor(null);
                    ForceRedraw = true;
                    if (_currentView.IsDefault)
                    {
                        if (_gameScreen.ActiveMode != _gameScreen.ViewPiece)
                        {
                            _gameScreen.ActiveMode = _gameScreen.ViewPiece;
                        }

                        if (_gameScreen.Player.ActiveTile != _currentView.Location)
                        {
                            MapViewChange(_gameScreen.Player.ActiveTile);
                        }
                    }

                    break;
                }
            case MapEventType.ZoomChange:
                {
                    _gameScreen.Zoom = e.Zoom;
                    _gameScreen.ForceRedraw();
                    NextView();
                }
                break;
            default: break;
        }
    }

    // City name and population size on the map. The number is deliberately close to
    // the name rather than two thirds of it.
    //
    // Civ II keeps a city's name about the width of the city it labels: the label
    // is an annotation on the tile, not a banner over the scene. The old sizing
    // floored the name at 20 and froze it from zoom 2 up, so at the default zoom a
    // long name ran to more than twice the tile width - the rc1 screenshot has
    // "Avaricum" drawn very large beside its city. Now the name is fitted to what
    // is left of a fixed multiple of the city's drawn width after the population
    // box and the gap, so the whole label stays proportional to the tile at every
    // zoom, down to the fitted floor.
    //
    // 28/23 was reported as too big (#120) after 22/18 with a floor of 16 had been
    // reported as unreadable (#38); the width fit replaces that tug-of-war with a
    // proportion, and the zoom cap still keeps close zoom from magnifying the
    // preferred size.
    private const int CityNameFontBase = 24;
    private const int CitySizeFontBase = 19;
    private const int MapLabelZoomCap = 2;

    // The whole label - name plus population box - may take this multiple of the
    // city's drawn footprint. The city sprite and the tile share the same logical
    // width, so this is a tile proportion.
    private const float CityLabelWidthInTiles = 1.5f;

    /// <summary>
    /// The name's preferred font size at a zoom: it tracks the zoom over the first
    /// steps and then holds. The width fit in <see cref="Draw"/> may still shrink
    /// it; it never grows past the held size.
    /// </summary>
    internal static int CityLabelPreferredFontSize(int zoom) =>
        CityNameFontBase.ZoomScale(Math.Clamp(zoom, 0, MapLabelZoomCap));

    /// <summary>
    /// The width the whole city label may take at a zoom: a fixed multiple of the
    /// city's drawn footprint, so the label scales with the tile it annotates
    /// instead of freezing while the tile moves.
    /// </summary>
    internal static float CityLabelWidthBudget(Vector2 logicalSize, int zoom) =>
        logicalSize.X.ZoomScale(zoom) * CityLabelWidthInTiles;

    private Rectangle _currentBounds;

    private DateTime _animationStart;
    public override void Draw(bool pulse)
    {
        if (_middlePanning && !Input.IsMouseButtonDown(MouseButton.Middle))
        {
            _middlePanning = false;
            _middleReset = false;
        }

        if (!Input.IsMouseButtonDown(MouseButton.Left))
        {
            _gameScreen.ActiveMode.MouseClear();
        }

        // A redraw that has been asked for is done at once rather than on the
        // animation clock. The static view of the map ticks once every two seconds,
        // so anything that changed it other than the player's own move -- ground
        // coming into view, a city founded, a unit lost, the grid switched on --
        // could sit unseen for that long. Waiting to be shown what you have just
        // done is most of what a laggy game feels like. A move being played out is
        // left alone: it is short, and cutting it off mid-step looks worse than the
        // wait it saves.
        var redrawNow = _forceRedraw && _currentView.IsDefault;
        if (redrawNow || _animationStart.AddMilliseconds(_currentView.Interval) < DateTime.Now)
        {
            if (redrawNow || _currentView.Finished())
            {
                NextView();
            }
            else
            {
                _currentView.Next();
            }

            _animationStart = DateTime.Now;
        }

        var paddedLoc = new Vector2(Location.X + _padding.Left, Location.Y + _padding.Top);
        Graphics.DrawTextureEx(_currentView.BaseImage, paddedLoc, 0f, 1f / _currentView.RenderScale,
            Color.White);

        _cityDetails.Clear();

        var zoom = _gameScreen.Zoom;
        foreach (var element in _currentView.Elements)
        {
            if (element is CityData data)
            {
                element.Draw(element.Location + paddedLoc, scale: ImageUtils.ZoomScale(zoom));
                _cityDetails.Add(data);

                // The population box is drawn with the name below, so the two can be
                // laid out as one label rather than colliding.
            }
            else if (element.IsTerrain || !_currentView.ActionTiles.Contains(element.Tile) || element.Tile.IsCityPresent)
            {
                element.Draw(element.Location + paddedLoc, isShaded: element.IsShaded, scale: ImageUtils.ZoomScale(zoom));
            }
        }

        DrawZocCulpritRing(paddedLoc, zoom);

        foreach (var cityData in _cityDetails)
        {
            var name = cityData.Name;

            var size = cityData.Size.ToString();
            var sizeFontSize = Math.Clamp(CitySizeFontBase.ZoomScale(zoom),
                TextRendering.MinimumFittedFontSize,
                CitySizeFontBase.ZoomScale(Math.Clamp(zoom, 0, MapLabelZoomCap)));
            var sizeTextSize = TextRendering.Measure(Fonts.TnRbold, size, sizeFontSize, 0);
            var boxPadding = Math.Max(2f, sizeFontSize * 0.22f);
            var boxSize = sizeTextSize + new Vector2(boxPadding * 2f, 0f);
            var gap = Math.Max(2f, sizeFontSize * 0.25f);

            // The name takes what is left of the label budget after the population
            // box and the gap, shrunk to fit and never below the fitted floor; the
            // whole label then stays within CityLabelWidthInTiles of the city's
            // drawn width at every zoom.
            var nameBudget = CityLabelWidthBudget(cityData.LogicalSize, zoom) - boxSize.X - gap;
            var fontSize = TextRendering.FitFontSize(_active.Look.DefaultFont, name,
                CityLabelPreferredFontSize(zoom), Math.Max(0f, nameBudget),
                spacing: 1f, minimumSize: TextRendering.MinimumFittedFontSize);
            var textSize = TextRendering.Measure(_active.Look.DefaultFont, name, fontSize, 1);

            // Name and population are laid out as one label and centred together on
            // the city's logical footprint, rather than the number being dropped at a
            // fixed offset that landed on top of the name once both grew with zoom.
            var totalWidth = textSize.X + gap + boxSize.X;
            var anchor = paddedLoc + cityData.Location +
                         new Vector2(cityData.LogicalSize.X.ZoomScale(zoom) / 2f,
                             cityData.LogicalSize.Y.ZoomScale(zoom));
            var textPosition = anchor - new Vector2(totalWidth / 2f, textSize.Y / 2f);

            global::RaylibUI.TextRendering.DrawWithShadow(_active.Look.DefaultFont, name, textPosition, fontSize, 1, cityData.Color.TextColour, Color.Black, new Vector2(1, 1));

            var boxLocation = new Vector2(textPosition.X + textSize.X + gap,
                textPosition.Y + (textSize.Y - boxSize.Y) / 2f);
            Graphics.DrawRectangle((int)boxLocation.X, (int)boxLocation.Y, (int)boxSize.X, (int)boxSize.Y,
                cityData.Color.TextColour);
            Graphics.DrawRectangleLines((int)boxLocation.X - 1, (int)boxLocation.Y - 1,
                (int)boxSize.X + 2, (int)boxSize.Y + 2, Color.Black);
            global::RaylibUI.TextRendering.Draw(Fonts.TnRbold, size,
                boxLocation + new Vector2(boxPadding, 0f), sizeFontSize, 0, Color.Black);
        }

        foreach (var animation in _currentView.CurrentAnimations)
        {
            animation.Draw(animation.Location + paddedLoc, scale: ImageUtils.ZoomScale(zoom));
        }

        DrawPathPreview(paddedLoc);

        if (_backgroundImage != null)
            Graphics.DrawTextureEx(_backgroundImage.Value, Location, 0f, 1f, Color.White);

        base.Draw(pulse);
        DrawQuickInfo();
    }

    /// <summary>
    /// Rings the square the enemy whose zone of control refused the move stands
    /// on (#157). The zone itself is invisible; the ring gives it a visible owner
    /// for a few seconds while the dialog naming the same enemy is read. The ring
    /// follows the tile, so zooming and panning keep it on the culprit.
    /// </summary>
    private void DrawZocCulpritRing(Vector2 paddedLoc, int zoom)
    {
        if (_zocCulpritTile is not { } tile || DateTime.Now >= _zocCulpritUntil)
        {
            return;
        }

        var map = _gameScreen.CurrentMap;
        if (!map.MapRevealed && !tile.IsVisible(_gameScreen.VisibleCivId))
        {
            return;
        }

        var dim = _gameScreen.TileCache.GetDimensions(map, zoom);
        var pos = ZocRingPosition(tile, _currentView.Xshift, _currentView.Offsets, dim, map.XDim);
        Graphics.DrawRectangleLines((int)(pos.X + paddedLoc.X), (int)(pos.Y + paddedLoc.Y),
            dim.TileWidth, dim.TileHeight, new Color(255, 255, 0, 255));
    }

    /// <summary>
    /// Where a tile sits in the view's own pixels: its column times the tile
    /// width, plus half a tile on the odd rows, less the view's offset - the same
    /// arithmetic the map view uses for its elements. Extracted so the ring's
    /// placement can be pinned without a GL context.
    /// </summary>
    internal static Vector2 ZocRingPosition(Tile tile, int xshift, Vector2 offsets, MapDimensions dim, int mapXDim) =>
        new Vector2(Utils.WrapNumber(tile.XIndex - xshift / 2, mapXDim) * dim.TileWidth + tile.Odd * dim.HalfWidth,
            tile.Y * dim.HalfHeight) - offsets;

    /// <summary>
    /// Whether the map still has movement or a battle to play out. A message that
    /// arrives while an enemy is crossing the screen waits for it: the point of
    /// showing the move at all is that the player gets to see what happened before
    /// being told about it.
    /// </summary>
    public bool IsPlayingBack => _animationQueue.Count > 0 || !_currentView.IsDefault;

    /// <summary>
    /// Where the next view must put the map so the point under the pointer stays
    /// under the pointer, or null when the next view is free to place itself.
    /// </summary>
    private Vector2? _zoomOffsets;

    public override bool OnMouseWheel(float amount)
    {
        if (!IsControlDown())
        {
            return false;
        }

        // Zoom about the pointer: work out which point of the map is under the
        // cursor now, and where that same point will be once the tiles are their
        // new size, and ask the next view to put the map exactly there.
        //
        // Anchoring on the square under the cursor and letting the view centre it
        // was not the same thing and looked worse: the square jumped to the middle
        // of the screen on the first step of the wheel, and everything else on the
        // map swung around it.
        ZoomAbout(GetRelativeMousePosition() - new Vector2(_padding.Left, _padding.Top),
            _gameScreen.Zoom + (amount > 0 ? 1 : -1));
        return true;
    }

    /// <summary>
    /// Changes the zoom while holding one point of the view still.
    /// </summary>
    /// <param name="pointer">
    /// Where to hold the map still, in the view's own coordinates. A point outside
    /// the view is taken to mean the middle of it, which is what a wheel event that
    /// arrives with the pointer over the menu bar should do.
    /// </param>
    /// <param name="nextZoom">The zoom level to change to.</param>
    /// <remarks>
    /// Separate from the wheel handler so it can be driven without a mouse. A zoom
    /// fault is about what changes between one step and the next, which cannot be
    /// seen in a single frame and cannot be produced by starting the game at a
    /// fixed zoom -- and synthetic wheel events do not reach the window.
    /// </remarks>
    internal void ZoomAbout(Vector2 pointer, int nextZoom)
    {
        nextZoom = Math.Clamp(nextZoom, GameScreen.MinimumZoom, GameScreen.MaximumZoom);
        if (nextZoom == _gameScreen.Zoom)
        {
            return;
        }

        var map = _gameScreen.CurrentMap;
        var currentDimensions = _gameScreen.TileCache.GetDimensions(map, _gameScreen.Zoom);
        var nextDimensions = _gameScreen.TileCache.GetDimensions(map, nextZoom);

        if (pointer.X < 0 || pointer.Y < 0 || pointer.X > _viewWidth || pointer.Y > _viewHeight)
        {
            pointer = new Vector2(_viewWidth / 2f, _viewHeight / 2f);
        }

        var onTheMap = pointer + _currentView.Offsets;
        var afterZoom = new Vector2(
            onTheMap.X * nextDimensions.HalfWidth / Math.Max(1f, currentDimensions.HalfWidth),
            onTheMap.Y * nextDimensions.HalfHeight / Math.Max(1f, currentDimensions.HalfHeight));
        _zoomOffsets = afterZoom - pointer;

        // #144: zooming must not stop the active troop blinking. The old
        // anchoring stopped the view chasing the active unit, which left the
        // unit off-screen and appeared to make it stop blinking/being active.
        // Keep the current anchor (usually null = follow active unit) on zoom
        // so the troop stays visible and blinking; the player can still pan
        // manually if they want to look elsewhere.
        // _gameScreen.SetViewAnchor(nextZoom > 0 ? TileAtViewPosition(pointer) ?? _gameScreen.ViewAnchor : null);

        _gameScreen.TriggerMapEvent(new MapEventArgs(MapEventType.ZoomChange) { Zoom = nextZoom });
    }

    public override void OnMouseMove(Vector2 moveAmount)
    {
        base.OnMouseMove(moveAmount);

        if (Input.IsMouseButtonPressed(MouseButton.Middle))
        {
            _middleReset = IsControlDown();
            _middlePanning = !_middleReset && GetTileAtMousePosition() != null;
            _middleMoved = false;
            _middleDrag = Vector2.Zero;
            if (_middleReset)
            {
                _gameScreen.TriggerMapEvent(new MapEventArgs(MapEventType.ZoomChange) { Zoom = 0 });
            }
        }

        if (_middlePanning && Input.IsMouseButtonDown(MouseButton.Middle))
        {
            _middleDrag += moveAmount;
            PanByAccumulatedDrag();
        }

        if (Input.IsMouseButtonReleased(MouseButton.Middle))
        {
            if (_middlePanning && !_middleMoved && GetTileAtMousePosition() is { } tile)
            {
                _gameScreen.SetViewAnchor(tile);
                NextView();
            }
            _middlePanning = false;
            _middleReset = false;
        }
    }

    private void PanByAccumulatedDrag()
    {
        var map = _gameScreen.CurrentMap;
        var dimensions = _gameScreen.TileCache.GetDimensions(map, _gameScreen.Zoom);
        var columnStep = (int)(_middleDrag.X / Math.Max(1, dimensions.TileWidth));
        var rowStep = (int)(_middleDrag.Y / Math.Max(1, dimensions.HalfHeight));
        if (columnStep == 0 && rowStep == 0)
        {
            return;
        }

        var anchor = _gameScreen.ViewAnchor ?? _currentView.Location;
        var column = anchor.XIndex - columnStep;
        column = map.Flat
            ? Math.Clamp(column, 0, map.XDim - 1)
            : Utils.WrapNumber(column, map.XDim);
        var row = Math.Clamp(anchor.Y - rowStep, 0, map.YDim - 1);
        var nextAnchor = map.Tile[column, row];

        _middleDrag.X -= columnStep * dimensions.TileWidth;
        _middleDrag.Y -= rowStep * dimensions.HalfHeight;
        _middleMoved = true;
        _gameScreen.SetViewAnchor(nextAnchor);
        NextView();
    }

    private void DrawQuickInfo()
    {
        if (!IsControlDown() || GetTileAtMousePosition() is not { } tile)
        {
            return;
        }

        var lines = new List<string> { tile.Name };
        if (tile.CityHere is { } city)
        {
            lines.Add($"{city.Name} — size {city.Size}");
            lines.Add($"Food {city.SurplusHunger:+#;-#;0}  Shields {city.Production}  Trade {city.Trade}");
        }
        else if (tile.UnitsHere.FirstOrDefault(unit => !unit.Dead) is { } unit)
        {
            lines.Add($"{unit.Owner.Adjective} {unit.Name}{(unit.Veteran ? " (Veteran)" : "")}");
            lines.Add($"HP {unit.RemainingHitpoints}/{unit.HitpointsBase}  Moves {unit.MovePoints}/{unit.MaxMovePoints}");
        }

        var fontSize = 16;
        var lineHeight = 20;
        var width = lines.Max(line => TextRendering.Measure(_active.Look.DefaultFont, line, fontSize, 1).X) + 18;
        var mouse = Input.GetMousePosition();
        var x = Math.Min(mouse.X + 14, DisplayScale.Width - width - 6);
        var y = Math.Min(mouse.Y + 14, DisplayScale.Height - lines.Count * lineHeight - 12);
        Graphics.DrawRectangle((int)x, (int)y, (int)width, lines.Count * lineHeight + 8,
            new Color(255, 255, 224, 245));
        Graphics.DrawRectangleLines((int)x, (int)y, (int)width, lines.Count * lineHeight + 8, Color.Black);
        for (var i = 0; i < lines.Count; i++)
        {
            global::RaylibUI.TextRendering.Draw(_active.Look.DefaultFont, lines[i],
                new Vector2(x + 8, y + 4 + i * lineHeight), fontSize, 1, Color.Black);
        }
    }

    private void DrawPathPreview(Vector2 paddedLocation)
    {
        // Shift shows a route on demand; a Go To press that has been held long
        // enough shows the route it is about to take, so the player can see where
        // the unit will go before letting go of the button.
        var armed = _gameScreen.ActiveMode == _gameScreen.Moving &&
                    _gameScreen.Moving is MovingPieces { GotoArmed: true };
        if ((!IsShiftDown() && !armed) || GetTileAtMousePosition() is not { } destination)
        {
            return;
        }

        if (_gameScreen.ActiveMode == _gameScreen.Moving && _gameScreen.Player.ActiveUnit is { } unit)
        {
            if (destination == unit.CurrentLocation)
            {
                return;
            }

            var unitPath = GetPreviewPath(new PathPreviewKey(unit.CurrentLocation, destination, unit.Domain,
                    unit.MaxMovePoints, unit.Owner.Id, unit.Alpine, unit.IgnoreZonesOfControl, true),
                () => Path.CalculatePathBetween(_gameScreen.Game, unit.CurrentLocation, destination,
                    unit.Domain, unit.MaxMovePoints, unit.Owner, unit.Alpine, unit.IgnoreZonesOfControl));
            DrawPath(unit.CurrentLocation, unitPath, paddedLocation, Color.White);
            return;
        }

        if (_gameScreen.Player.ActiveTile.CityHere is not { } city)
        {
            return;
        }

        if (destination == city.Location)
        {
            foreach (var route in city.TradeRoutes.Take(3))
            {
                if (route.Destination < 0 || route.Destination >= _gameScreen.Game.AllCities.Count)
                {
                    continue;
                }

                var partner = _gameScreen.Game.AllCities[route.Destination];
                if (partner.Location.Map != city.Location.Map)
                {
                    continue;
                }

                var tradePath = Path.CalculatePathBetween(_gameScreen.Game, city.Location, partner.Location,
                    UnitGas.Ground, _gameScreen.Game.Rules.Cosmic.MovementMultiplier, city.Owner,
                    alpine: false, ignoreZoc: true, mustBeVisible: false);
                DrawPath(city.Location, tradePath, paddedLocation, new Color(255, 223, 79, 255));
            }
            return;
        }

        var roadPath = GetPreviewPath(new PathPreviewKey(city.Location, destination, UnitGas.Ground,
                _gameScreen.Game.Rules.Cosmic.MovementMultiplier, city.Owner.Id, false, true, true),
            () => Path.CalculatePathBetween(_gameScreen.Game, city.Location, destination,
                UnitGas.Ground, _gameScreen.Game.Rules.Cosmic.MovementMultiplier, city.Owner,
                alpine: false, ignoreZoc: true));
        DrawPath(city.Location, roadPath, paddedLocation, new Color(79, 223, 255, 255));
    }

    private Path? GetPreviewPath(PathPreviewKey key, Func<Path?> factory)
    {
        if (_pathPreviewKey != key)
        {
            _pathPreviewKey = key;
            _pathPreview = factory();
        }
        return _pathPreview;
    }

    private void DrawPath(Tile start, Path? path, Vector2 paddedLocation, Color color)
    {
        if (path == null)
        {
            return;
        }

        var dimensions = _gameScreen.TileCache.GetDimensions(_gameScreen.CurrentMap, _gameScreen.Zoom);
        var previous = TileCenter(start, dimensions) + paddedLocation;
        foreach (var tile in path.Tiles)
        {
            var next = TileCenter(tile, dimensions) + paddedLocation;
            Graphics.DrawLineEx(previous, next, 3f, Color.Black);
            Graphics.DrawLineEx(previous, next, 1f, color);
            previous = next;
        }
    }

    private Vector2 TileCenter(Tile tile, MapDimensions dimensions)
    {
        var column = Utils.WrapNumber(tile.XIndex - _currentView.Xshift / 2, tile.Map.XDim);
        return new Vector2(
            column * dimensions.TileWidth + tile.Odd * dimensions.HalfWidth + dimensions.HalfWidth,
            tile.Y * dimensions.HalfHeight + dimensions.HalfHeight) - _currentView.Offsets;
    }

    private static bool IsControlDown() =>
        Input.IsKeyDown(KeyboardKey.LeftControl) || Input.IsKeyDown(KeyboardKey.RightControl);

    private static bool IsShiftDown() =>
        Input.IsKeyDown(KeyboardKey.LeftShift) || Input.IsKeyDown(KeyboardKey.RightShift);

    private void NextView()
    {
        _pathPreviewKey = null;
        _pathPreview = null;

        IGameView nextView;
        if (_animationQueue.Count > 0)
        {
            // An animation was composed before this redraw was asked for, so it
            // carries the old terrain. Taking it here used to drop the request on
            // the floor -- reading ForceRedraw clears it -- which left the base
            // image at the previous zoom while the units and cities drawn over it
            // scaled to the new one. Hand the request on to the next view instead.
            nextView = _animationQueue.Dequeue();
        }
        else if (_zoomOffsets is { } zoomed)
        {
            // A zoom about the pointer, which says exactly where the map goes.
            _zoomOffsets = null;
            _ = ForceRedraw;

            // The mode keeps its own view across the zoom. Replacing it with a
            // plain static one put the map where the pointer asked for but stopped
            // the active unit blinking and took the selection off it, so zooming in
            // to look at where you were going lost the unit you were moving.
            nextView = _gameScreen.ViewAnchor is { } zoomAnchor
                ? new StaticView(_gameScreen, _currentView, _viewHeight, _viewWidth,
                    forceRedraw: true, zoomAnchor, zoomed)
                : _gameScreen.ActiveMode.GetDefaultView(_gameScreen, _currentView, _viewHeight,
                    _viewWidth, forceRedraw: true, zoomed);
        }
        else
        {
            var force = ForceRedraw;
            nextView = _gameScreen.ViewAnchor is { } anchor
                ? new StaticView(_gameScreen, _currentView, _viewHeight, _viewWidth, force, anchor)
                : _gameScreen.ActiveMode.GetDefaultView(_gameScreen, _currentView, _viewHeight, _viewWidth, force);
        }

        if (nextView != _currentView)
        {
            _currentView.Dispose();
            _currentView = nextView;
        }
    }

    private readonly record struct PathPreviewKey(Tile Start, Tile Destination, UnitGas Domain,
        int Movement, int OwnerId, bool Alpine, bool IgnoreZoc, bool MustBeVisible);

    private bool _forceRedraw;

    internal bool ForceRedraw
    {
        private get
        {
            var s = _forceRedraw;
            _forceRedraw = false;
            return s;
        }
        set => _forceRedraw = value;
    }
}
