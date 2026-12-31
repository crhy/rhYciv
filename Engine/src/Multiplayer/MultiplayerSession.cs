using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.Events;
using RhyCiv.Engine.IO;
using RhyCiv.Engine.Production;
using RhyCiv.Engine.SaveLoad;
using RhyCiv.Engine.SaveLoad.SavFile;
using RhyCiv.Engine.Units;
using Model.Core;
using Model.Core.Advances;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.GoodyHuts.Outcomes;
using Model.Core.Mapping;
using Model.Core.Player;
using Model.Core.Production;
using Model.Core.Units;

namespace RhyCiv.Engine.Multiplayer;

/// <summary>
/// Native multiplayer for rhYciv (matrix rows 14-15 of docs/CIV2-UI-ADDITIONS.md):
/// a host keeps the true game, every player connects over TCP, and each turn the
/// players' orders are collected, applied, and resolved on the host, which then
/// sends the whole game back as a save. The legacy patches this replaces were the
/// DirectPlay compatibility patch and the simultaneous-move fix for the Windows
/// executable; the native replacement is this session plus the clients' order
/// submission.
/// </summary>
public interface IMultiplayerSession
{
    int CivId { get; }
}

/// <summary>
/// What a client sends when it connects: it wants a civilisation, and the host
/// chooses which one.
/// </summary>
public record MultiplayerHello
{
    public string Kind { get; init; } = "hello";
}

/// <summary>
/// The whole game as a save, with the civilisation the receiver plays. Sent by the
/// host when a client joins and after every turn.
/// </summary>
public record MultiplayerState
{
    public string Kind { get; init; } = "state";
    public int Civ { get; init; }
    public int Turn { get; init; }
    public string Save { get; init; } = string.Empty;
}

/// <summary>
/// One unit's order: where it is to go, or what stance to take. A unit is named by
/// its place among its civilisation's living units, which is what a save carries and
/// what both sides agree on; the engine's own unit ids differ between the game a
/// host has been playing and the game a client hydrates.
/// </summary>
public record MultiplayerUnitOrder(int Index, int Order, int X, int Y, int Map);

/// <summary>
/// One city's project, named by its title and its place in the game's city list.
/// </summary>
public record MultiplayerCityOrder(int Index, string Title);

/// <summary>
/// A civilisation's whole turn: its units' orders and its cities' projects.
/// </summary>
public record MultiplayerOrders
{
    public string Kind { get; init; } = "orders";
    public int Civ { get; init; }
    public List<MultiplayerUnitOrder> Units { get; init; } = [];
    public List<MultiplayerCityOrder> Cities { get; init; } = [];

    /// <summary>
    /// What the game as it stands says this civilisation has decided: every unit
    /// with a movement or stance order, and every city's current project.
    /// </summary>
    public static MultiplayerOrders FromGame(IGame game, Civilization civ)
    {
        var units = new List<MultiplayerUnitOrder>();
        var living = civ.Units.Where(unit => !unit.Dead).ToList();
        for (var i = 0; i < living.Count; i++)
        {
            var unit = living[i];
            switch ((OrderType)unit.Order)
            {
                case OrderType.GoTo:
                    units.Add(new MultiplayerUnitOrder(i, (int)OrderType.GoTo,
                        unit.GoToX, unit.GoToY, unit.GoToMapIndex));
                    break;
                case OrderType.Fortify:
                case OrderType.Sleep:
                case OrderType.Automate:
                    units.Add(new MultiplayerUnitOrder(i, (int)(OrderType)unit.Order,
                        unit.X, unit.Y, unit.CurrentLocation?.Z ?? 0));
                    break;
            }
        }

        var cities = new List<MultiplayerCityOrder>();
        for (var i = 0; i < game.AllCities.Count; i++)
        {
            var city = game.AllCities[i];
            if (city.Owner.Id == civ.Id)
            {
                cities.Add(new MultiplayerCityOrder(i, city.ItemInProduction?.Title ?? string.Empty));
            }
        }

        return new MultiplayerOrders { Civ = civ.Id, Units = units, Cities = cities };
    }
}

/// <summary>
/// The player a civilisation has while it is not the one being played at the
/// keyboard: everything the turn asks of a player is absorbed without a question,
/// so the host can resolve a remote player's turn the moment their orders land.
/// </summary>
public class HeadlessPlayer : IPlayer
{
    public HeadlessPlayer(Civilization civ)
    {
        Civilization = civ;
    }

    public Civilization Civilization { get; }
    public Tile ActiveTile { get; set; } = null!;
    public Unit? ActiveUnit { get; set; }
    public List<Unit> WaitingList { get; } = [];
    public IInterfaceCommands Ui { get; set; } = NullInterfaceCommands.Instance;

    public void CivilDisorder(City city) { }
    public void OrderRestored(City city) { }
    public void WeLoveTheKingStarted(City city) { }
    public void WeLoveTheKingCanceled(City city) { }
    public void CantMaintain(City city, Improvement improvement) { }
    public void SelectNewAdvance(List<Advance> possibilities) { }
    public void CantProduce(City city, IProductionOrder? newItem) { }
    public void CityProductionComplete(City city) { }
    public void NotifyImprovementEnabled(TerrainImprovement improvement, int level) { }
    public void MapChanged(List<Tile> tiles) { }
    public void WaitingAtEndOfTurn() { }
    public void NotifyAdvanceResearched(int advance) { }
    public void AdvanceDiscoveredByRival(string notice) { }
    public void FoodShortage(City city) { }
    public void CityGrowthHalted(City city) { }
    public void CityPolluted(City city, Tile square) { }
    public void GlobalWarming(int squaresChanged) { }
    public void WonderBegun(City city, Improvement wonder) { }
    public void WonderNearlyComplete(City city, Improvement wonder) { }
    public void WonderCompleted(City city, Improvement wonder) { }
    public void WonderLost(City city, Improvement wonder, City builtIn) { }
    public void WonderCaptured(City city, Improvement wonder) { }
    public void CivilizationDestroyed() { }
    public void CivilizationVictorious() { }
    public void CityDecrease(City city) { }
    public void TurnStart(int turnNumber) { }
    public void SetUnitActive(Unit? unit, bool move) => ActiveUnit = unit;
    public void UnitLost(Unit unit, Unit? killedBy) { }
    public void UnitsLost(List<Unit> deadUnits, Unit? killedBy = null) { }
    public void UnitMoved(Unit unit, Tile tileTo, Tile tileFrom) { }
    public void CombatHappened(CombatEventArgs args) { }
    public void MoveBlocked(Unit unit, BlockedReason reason, Unit? causedBy = null) { }
    public void GoodyHutTriggered(Unit unit, GoodyHutOutcomeResult outcome) { }
    public void SelectTechFromConquest(List<Advance> techs) { }
    public void CityLost(City city) { }
    public void CityCaptured(City city) { }
    public void ContactMade(Civilization other) { }
    public void NuclearStrike(Tile target, Civilization attacker) { }
    public void BarbarianUprising(Tile where, bool fromTheSea) { }
    public void WarDeclared(Civilization aggressor) { }
    public void ProposalReceived(Civilization from, DiplomaticProposal proposal) { }
    public void CaravanArrived(Unit caravan, City city) { }
    public void DiplomatArrived(Unit diplomat, Tile target) { }
    public void ChooseGovernment(IList<int> availableGovernments) { }
    public void GovernmentAvailable(int government) { }
}

/// <summary>
/// The host: keeps the true game, takes one client per joining player, collects
/// each player's orders, and resolves the turn on the host. The state sent back is
/// the game itself, written exactly as a save is written, so a client that joins
/// mid-game hydrates the same world the host is playing.
/// </summary>
public class MultiplayerHost : IMultiplayerSession
{
    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private Socket _listener = null!;
    private int _port;
    private readonly Game _game;
    private readonly Rules _rules;
    private readonly Ruleset _ruleset;
    private readonly Dictionary<int, MultiplayerOrders> _orders = [];
    private readonly Dictionary<int, NetworkStream> _clients = [];
    private readonly object _lock = new();
    private int _nextAssignable;

    public MultiplayerHost(Game game, Rules rules, Ruleset ruleset)
    {
        _game = game;
        _rules = rules;
        _ruleset = ruleset;
    }

    /// <summary>The port the listener took, once started.</summary>
    public int Port => _port;

    /// <summary>The civilisation the host itself plays.</summary>
    public int CivId => _game.GetPlayerCiv.Id;

    /// <summary>How many remote players the host waits for before calling a full
    /// table. One is enough to play; more join as they like.</summary>
    public int ExpectedPlayers { get; set; } = 1;

    public int JoinedCount { get { lock (_lock) { return _clients.Count; } } }

    /// <summary>
    /// Waits until at least one remote player's orders have arrived, so a caller
    /// resolving a turn does not resolve it before the orders it must apply.
    /// </summary>
    public async Task<bool> UntilOrdersArrive(int timeoutMilliseconds = 5000)
    {
        var started = Stopwatch.StartNew();
        while (started.ElapsedMilliseconds < timeoutMilliseconds)
        {
            lock (_orders)
            {
                if (_orders.Count > 0)
                {
                    return true;
                }
            }

            await Task.Delay(50);
        }

        return false;
    }

    /// <summary>
    /// Begins listening. A port of 0 takes whatever is free, which is what a test
    /// and a host that does not care about the number want.
    /// </summary>
    public void Start(int port = 0)
    {
        _listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        _listener.Bind(new IPEndPoint(IPAddress.Any, port));
        _port = ((IPEndPoint)_listener.LocalEndPoint!).Port;
        _listener.Listen(4);
        Task.Run(AcceptLoop);
    }

    private async Task AcceptLoop()
    {
        while (true)
        {
            Socket client;
            try
            {
                client = await _listener.AcceptAsync();
            }
            catch
            {
                return;
            }

            _ = HandleClient(client);
        }
    }

    private async Task HandleClient(Socket client)
    {
        var civId = -1;
        try
        {
            using (client)
            {
                var stream = new NetworkStream(client, true);
                var hello = await ReadLine(stream);
                if (hello == null || !IsKind(hello, "hello"))
                {
                    return;
                }

                var civ = NextAssignableCivilization();
                if (civ == null)
                {
                    return;
                }

                civId = civ.Id;
                civ.PlayerType = PlayerType.Local;
                _game.ConnectPlayer(new HeadlessPlayer(civ));
                lock (_lock)
                {
                    _clients[civ.Id] = stream;
                }

                await WriteLine(stream, StateFor(civ.Id));
                await ReadOrdersLoop(stream, civ.Id);
            }
        }
        catch
        {
            // A client that drops mid-game is out; the host carries on without them.
        }
        finally
        {
            if (civId >= 0)
            {
                lock (_lock)
                {
                    _clients.Remove(civId);
                }
            }
        }
    }

    private Civilization? NextAssignableCivilization()
    {
        lock (_lock)
        {
            while (_nextAssignable < _game.AllCivilizations.Count)
            {
                var civ = _game.AllCivilizations[_nextAssignable++];
                if (civ.Id == CivId || civ.PlayerType == PlayerType.Barbarians ||
                    _clients.ContainsKey(civ.Id))
                {
                    continue;
                }

                return civ;
            }

            return null;
        }
    }

    private async Task ReadOrdersLoop(NetworkStream stream, int civId)
    {
        while (true)
        {
            var line = await ReadLine(stream);
            if (line == null)
            {
                return;
            }

            if (IsKind(line, "orders"))
            {
                var orders = JsonSerializer.Deserialize<MultiplayerOrders>(line, Wire);
                if (orders != null)
                {
                    lock (_orders)
                    {
                        _orders[civId] = orders;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Resolves one turn: applies every remote player's orders, walks the turn past
    /// the remote civilisations with their headless players, and sends the whole
    /// game back to everyone. Called by the host's End Turn after the host's own
    /// civilisation has been processed.
    /// </summary>
    public void SubmitTurn()
    {
        List<MultiplayerOrders> collected;
        lock (_orders)
        {
            collected = _orders.Values.ToList();
            _orders.Clear();
        }

        foreach (var orders in collected)
        {
            ApplyOrders(orders);
        }

        AdvancePastRemoteCivilizations();
        BroadcastState();
    }

    /// <summary>
    /// Puts one civilisation's orders into the game: unit destinations and stances
    /// exactly as the client's own game had them, and each city's project through
    /// the engine's own change of project, guarded the same way the City Status
    /// advisor guards it.
    /// </summary>
    public void ApplyOrders(MultiplayerOrders orders)
    {
        var civ = _game.AllCivilizations.FirstOrDefault(candidate => candidate.Id == orders.Civ);
        var living = civ?.Units.Where(unit => !unit.Dead).ToList() ?? [];

        foreach (var order in orders.Units)
        {
            if (order.Index < 0 || order.Index >= living.Count)
            {
                continue;
            }

            var unit = living[order.Index];

            switch ((OrderType)order.Order)
            {
                case OrderType.GoTo:
                    var map = _game.Maps[order.Map];
                    if (!map.IsValidTileC2(order.X, order.Y))
                    {
                        break;
                    }

                    var destination = map.TileC2(order.X, order.Y);
                    unit.Order = (int)OrderType.GoTo;
                    unit.GoToX = order.X;
                    unit.GoToY = order.Y;
                    unit.GoToMapIndex = order.Map;
                    var path = RhyCiv.Engine.Units.Path.CalculatePathBetween(_game, unit.CurrentLocation,
                        destination, unit.Domain, unit.MaxMovePoints, unit.Owner, unit.Alpine,
                        unit.IgnoreZonesOfControl);
                    path?.Follow(_game, unit);
                    break;
                case OrderType.Fortify:
                    unit.Order = (int)OrderType.Fortify;
                    break;
                case OrderType.Sleep:
                    unit.Order = (int)OrderType.Sleep;
                    break;
                case OrderType.Automate:
                    unit.Order = (int)OrderType.Automate;
                    break;
            }
        }

        foreach (var cityOrder in orders.Cities)
        {
            if (cityOrder.Index < 0 || cityOrder.Index >= _game.AllCities.Count)
            {
                continue;
            }

            var city = _game.AllCities[cityOrder.Index];
            // The project is named by its title, and the host's own rules supply
            // the order: a save written with another game's order objects would
            // not find them when it is read back.
            var next = ProductionOrder.GetAll(_rules)
                .FirstOrDefault(order => order.Title == cityOrder.Title && order.IsValidBuild(city));
            if (next != null && !ReferenceEquals(next, city.ItemInProduction))
            {
                city.ChangeProduction(next, _rules);
            }
        }
    }

    private void AdvancePastRemoteCivilizations()
    {
        var hostCivId = CivId;
        var safety = Math.Max(16, _game.AllCivilizations.Count * 4);
        while (safety-- > 0)
        {
            var active = _game.ActivePlayer?.Civilization;
            if (active == null || active.Id == hostCivId)
            {
                return;
            }

            if (active.PlayerType == PlayerType.Barbarians || active.PlayerType == PlayerType.Ai)
            {
                _game.ChoseNextCiv();
                continue;
            }

            // A remote human civilisation: its turn is resolved here, with the
            // headless player absorbing whatever the turn asks of its owner.
            _game.ProcessEndOfTurn();
            _game.ChoseNextCiv();
        }
    }

    private MultiplayerState StateFor(int civId) => new()
    {
        Civ = civId,
        Turn = _game.TurnNumber,
        Save = Convert.ToBase64String(StateBytes()),
    };

    private byte[] StateBytes()
    {
        using var stream = new MemoryStream();
        new GameSerializer().Write(stream, _game, _ruleset,
            new Dictionary<string, string> { ["Zoom"] = "0" });
        return stream.ToArray();
    }

    private void BroadcastState()
    {
        List<KeyValuePair<int, NetworkStream>> clients;
        lock (_lock)
        {
            clients = _clients.ToList();
        }

        foreach (var (civId, stream) in clients.Select(pair => (pair.Key, pair.Value)))
        {
            try
            {
                stream.Write(JsonSerializer.SerializeToUtf8Bytes(StateFor(civId), Wire));
                stream.Write("\n"u8.ToArray());
            }
            catch
            {
                // A client that has gone away misses this turn's state; the next
                // one it asks for gets the game as it stands.
            }
        }
    }

    private static async Task<string?> ReadLine(NetworkStream stream)
    {
        var buffer = new List<byte>();
        var one = new byte[1];
        while (true)
        {
            var read = await stream.ReadAsync(one);
            if (read == 0)
            {
                return buffer.Count == 0 ? null : Encoding.UTF8.GetString(buffer.ToArray());
            }

            if (one[0] == (byte)'\n')
            {
                return Encoding.UTF8.GetString(buffer.ToArray());
            }

            buffer.Add(one[0]);
        }
    }

    private static async Task WriteLine(NetworkStream stream, object message)
    {
        await stream.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(message, Wire));
        await stream.WriteAsync("\n"u8.ToArray());
    }

    private static bool IsKind(string line, string kind) =>
        line.Contains($"\"kind\":\"{kind}\"", StringComparison.Ordinal);
}

/// <summary>
/// A player at someone else's table: connects, takes the civilisation the host
/// gives it, plays its turns by sending orders, and lives on the game the host
/// sends back after every turn.
/// </summary>
public class MultiplayerClient : IMultiplayerSession
{
    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly Ruleset _ruleset;

    public int CivId { get; }

    private MultiplayerClient(TcpClient client, NetworkStream stream, int civId, Ruleset ruleset)
    {
        _client = client;
        _stream = stream;
        _stream.ReadTimeout = 120_000;
        CivId = civId;
        _ruleset = ruleset;
    }

    /// <summary>
    /// Connects, asks for a civilisation, and takes the first state the host sends:
    /// the game as it stands, with the civilisation chosen for this player.
    /// </summary>
    public static async Task<(MultiplayerClient Client, int Turn, IGame Game)> Connect(
        string address, int port, Ruleset ruleset)
    {
        var client = new TcpClient(address, port);
        var stream = client.GetStream();
        await stream.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new MultiplayerHello(), Wire));
        await stream.WriteAsync("\n"u8.ToArray());

        var state = await ReadState(stream);
        var game = Hydrate(state, ruleset);
        return (new MultiplayerClient(client, stream, state.Civ, ruleset), state.Turn, game);
    }

    /// <summary>
    /// The next state the host sends after a turn: the whole game, hydrated the
    /// same way a save is loaded.
    /// </summary>
    public (int Turn, IGame Game) ReceiveState()
    {
        var state = ReadStateSync(_stream);
        return (state.Turn, Hydrate(state, _ruleset));
    }

    /// <summary>
    /// One game from one state. The rules are parsed fresh every time: the game's
    /// constructor runs the ruleset's scripts over the rules it is given, and
    /// running them twice over the same rules would add the same improvement
    /// effect to it twice.
    /// </summary>
    private static IGame Hydrate(MultiplayerState state, Ruleset ruleset) =>
        new JsonSavFile().LoadGame(Convert.FromBase64String(state.Save), ruleset,
            RulesParser.ParseRules(ruleset));

    /// <summary>
    /// Sends this civilisation's orders for the turn just ended.
    /// </summary>
    public void SendOrders(MultiplayerOrders orders)
    {
        _stream.Write(JsonSerializer.SerializeToUtf8Bytes(orders, Wire));
        _stream.Write("\n"u8.ToArray());
    }

    private static async Task<MultiplayerState> ReadState(NetworkStream stream)
    {
        var line = await ReadLineAsync(stream);
        return DeserializeState(line);
    }

    private static MultiplayerState ReadStateSync(NetworkStream stream)
    {
        var line = ReadLineSync(stream);
        return DeserializeState(line);
    }

    private static MultiplayerState DeserializeState(string line) =>
        JsonSerializer.Deserialize<MultiplayerState>(line, Wire)
        ?? throw new InvalidOperationException("the host sent nothing playable");

    private static async Task<string> ReadLineAsync(NetworkStream stream)
    {
        var buffer = new List<byte>();
        var one = new byte[1];
        while (true)
        {
            var read = await stream.ReadAsync(one);
            if (read == 0)
            {
                throw new InvalidOperationException("the host closed the connection");
            }

            if (one[0] == (byte)'\n')
            {
                return Encoding.UTF8.GetString(buffer.ToArray());
            }

            buffer.Add(one[0]);
        }
    }

    private static string ReadLineSync(NetworkStream stream)
    {
        var buffer = new List<byte>();
        var one = new byte[1];
        while (true)
        {
            var read = stream.Read(one);
            if (read == 0)
            {
                throw new InvalidOperationException("the host closed the connection");
            }

            if (one[0] == (byte)'\n')
            {
                return Encoding.UTF8.GetString(buffer.ToArray());
            }

            buffer.Add(one[0]);
        }
    }
}