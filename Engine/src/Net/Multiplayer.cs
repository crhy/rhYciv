using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using RhyCiv.Engine.SaveLoad;
using RhyCiv.Engine.SaveLoad.SavFile;
using Model.Core;
using Model.Core.GameRules;

namespace RhyCiv.Engine.Net;

/// <summary>
/// One networked game of rhYciv: a host waiting for a rival, or a client that
/// has joined one.
/// <para>
/// The whole game crosses at every turn boundary, written with the save format
/// the game already uses, because a turn-based game only has to agree at the
/// boundary and a second wire format would be a second thing to keep in step
/// with the rules. What makes the two machines agree is that each side reads the
/// state the other wrote: the civilisation the receiver plays is the one marked
/// as the human civilisation in the state that arrived, so the seat, the turn and
/// the map all follow from the save rather than from a parallel protocol.
/// </para>
/// <para>
/// Only the host runs the computer civilisations' turns. The random number
/// generator is not part of the save, so a machine that replayed the computer
/// turns would diverge from the one that started them; the rival therefore plays
/// its own civilisation and sends the world straight back.
/// </para>
/// </summary>
public sealed class MultiplayerSession : IDisposable
{
    /// <summary>The port a host listens on and a joiner is asked for unless told otherwise.</summary>
    public const int DefaultPort = 48123;

    private const int Protocol = 1;
    private const int MaximumFrameBytes = 64 * 1024 * 1024;
    private static readonly TimeSpan JoinTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan TurnTimeout = TimeSpan.FromMinutes(60);

    private TcpClient _connection;
    private NetworkStream _stream;
    private readonly Task<TcpClient>? _pendingRival;
    private readonly TcpListener? _listener;
    private readonly int _port;
    private bool _accepted;

    private MultiplayerSession(TcpClient connection)
    {
        _connection = connection;
        _stream = connection.GetStream();
        _stream.ReadTimeout = (int)TurnTimeout.TotalMilliseconds;
        _accepted = true;
        SayHello();
    }

    private MultiplayerSession(Task<TcpClient> pendingRival, TcpListener listener, int port)
    {
        _pendingRival = pendingRival;
        _listener = listener;
        _port = port;
        _connection = null!;
        _stream = null!;
    }

    /// <summary>
    /// Start listening for one rival, without waiting for them. The host keeps
    /// playing while they join; the connection is taken over at the first turn
    /// boundary, by <see cref="AcceptRival"/>.
    /// </summary>
    public static MultiplayerSession Listen(int port = DefaultPort)
    {
        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        return new MultiplayerSession(listener.AcceptTcpClientAsync(), listener, port);
    }

    /// <summary>Listen for one rival and wait for them to arrive.</summary>
    public static MultiplayerSession Host(int port = DefaultPort)
    {
        var session = Listen(port);
        session.AcceptRival();
        return session;
    }

    /// <summary>Join a game being hosted at an address.</summary>
    public static MultiplayerSession Join(string address, int port = DefaultPort)
    {
        var connection = new TcpClient();
        connection.Connect(address, port);
        return new MultiplayerSession(connection);
    }

    /// <summary>
    /// Take the rival's connection once they have arrived. Called before the
    /// first frame crosses, so a host that starts a game and is joined later still
    /// exchanges turns.
    /// </summary>
    public void AcceptRival()
    {
        if (_accepted)
        {
            return;
        }

        if (!_pendingRival!.Wait(JoinTimeout))
        {
            _listener!.Stop();
            throw new TimeoutException($"nobody joined on port {_port} within {JoinTimeout.TotalMinutes} minutes");
        }

        _connection = _pendingRival.Result;
        _stream = _connection.GetStream();
        _stream.ReadTimeout = (int)TurnTimeout.TotalMilliseconds;
        _listener!.Stop();
        _accepted = true;
        SayHello();
    }

    private void SayHello()
    {
        Send(new { t = "hello", protocol = Protocol });
    }

    /// <summary>
    /// Send the world as the rival will read it.
    /// <para>
    /// The civilisation the receiver plays has to be the human civilisation of
    /// the state that arrives, because that is what seats them and sets whose
    /// turn is next. So the state is written with the rival seated and this
    /// machine's own civilisation turned back into a computer one, and the seat
    /// is put back afterwards so this machine keeps playing its own.
    /// </para>
    /// </summary>
    public void SendState(Game game, Ruleset ruleset, int rivalCivId)
    {
        var mine = game.GetPlayerCiv ??
                   throw new InvalidOperationException("the game has no civilisation for this machine to play");
        var rival = game.AllCivilizations[rivalCivId];

        game.SetHumanPlayer(rival.Id);

        byte[] save;
        try
        {
            using var stream = new MemoryStream();
            new GameSerializer().Write(stream, game, ruleset, new Dictionary<string, string>());
            save = stream.ToArray();
        }
        finally
        {
            game.SetHumanPlayer(mine.Id);
            rival.PlayerType = PlayerType.Remote;
        }

        Send(new
        {
            t = "state",
            protocol = Protocol,
            turn = game.TurnNumber,
            sender = mine.Id,
            save = Convert.ToBase64String(save)
        });
    }

    /// <summary>
    /// Take the world the rival has sent back, loaded and ready to seat.
    /// <para>
    /// The civ id that sent it is the civilisation on the other machine, which
    /// is the one the rotation has to be resumed from.
    /// </para>
    /// </summary>
    public IncomingState ReceiveState(Ruleset ruleset, Rules rules)
    {
        var frame = Receive();

        if (frame.GetProperty("t").GetString() != "state")
        {
            throw new InvalidDataException("the rival sent something that was not a game state");
        }

        var save = frame.GetProperty("save").GetString();
        if (string.IsNullOrEmpty(save))
        {
            throw new InvalidDataException("the rival sent an empty game state");
        }

        var savFile = new JsonSavFile();
        var game = savFile.LoadGame(Convert.FromBase64String(save), ruleset, rules);

        return new IncomingState(
            (Game)game,
            savFile.ViewData.ToDictionary(pair => pair.Key, pair => (string?)pair.Value),
            frame.GetProperty("sender").GetInt32());
    }

    public void Dispose()
    {
        _listener?.Stop();

        if (!_accepted)
        {
            return;
        }

        _stream.Dispose();
        _connection.Dispose();
    }

    private void Send(object payload)
    {
        AcceptRival();

        var json = JsonSerializer.SerializeToUtf8Bytes(payload);
        var header = new byte[4];
        header[0] = (byte)(json.Length >> 24);
        header[1] = (byte)(json.Length >> 16);
        header[2] = (byte)(json.Length >> 8);
        header[3] = (byte)json.Length;

        _stream.Write(header);
        _stream.Write(json);
        _stream.Flush();
    }

    private JsonElement Receive()
    {
        AcceptRival();

        while (true)
        {
            var header = new byte[4];
            ReadExact(header);
            var length = (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3];

            if (length <= 0 || length > MaximumFrameBytes)
            {
                throw new InvalidDataException($"the rival sent a frame of {length} bytes");
            }

            var buffer = new byte[length];
            ReadExact(buffer);

            using var document = JsonDocument.Parse(buffer);
            var frame = document.RootElement.Clone();

            // The greeting each end sends when it connects. It is not a turn, so
            // it is checked and passed over rather than offered to the caller.
            if (frame.GetProperty("t").GetString() == "hello")
            {
                var protocol = frame.GetProperty("protocol").GetInt32();
                if (protocol != Protocol)
                {
                    throw new InvalidDataException($"the rival speaks protocol {protocol}, this game speaks {Protocol}");
                }

                continue;
            }

            return frame;
        }
    }

    private void ReadExact(byte[] buffer)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var got = _stream.Read(buffer, read, buffer.Length - read);
            if (got <= 0)
            {
                throw new IOException("the rival's connection closed");
            }

            read += got;
        }
    }
}

/// <summary>A game state as it arrived from the other machine.</summary>
/// <param name="Game">The loaded game, seated on the civilisation that sent it.</param>
/// <param name="ViewData">The view settings the state was written with.</param>
/// <param name="SenderCivId">The civilisation on the machine that sent it.</param>
public readonly record struct IncomingState(Game Game, IDictionary<string, string?> ViewData, int SenderCivId);

/// <summary>
/// The networked game this process is playing, and the civilisation held by the
/// other machine. Null and unset for every ordinary game, which is what makes the
/// turn boundary a no-op there.
/// </summary>
public static class MultiplayerGame
{
    public static MultiplayerSession? Session { get; set; }

    /// <summary>The civilisation the other machine plays.</summary>
    public static int RivalCivId { get; set; } = -1;

    /// <summary>
    /// Hand the world to the rival and take their answer back, putting it on
    /// screen. Called at the end of every turn of a networked game.
    /// </summary>
    public static void ExchangeTurn(Game game, Ruleset ruleset, Rules rules,
        Action<IGame, IDictionary<string, string?>?> show)
    {
        var session = Session ??
                      throw new InvalidOperationException("this game is not being played over a network");

        session.SendState(game, ruleset, RivalCivId);

        var incoming = session.ReceiveState(ruleset, rules);
        RivalCivId = incoming.SenderCivId;

        // The rotation picks up after the civilisation that has just been played,
        // so the computer civilisations after it take their turn once and the ones
        // before it are not run a second time.
        incoming.Game.ResumeRotationFrom(incoming.SenderCivId);

        show(incoming.Game, incoming.ViewData);
    }
}