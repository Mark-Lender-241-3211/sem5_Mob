using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using Checkers.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Checkers.Server;

public enum MatchMode { Menu, Network, Computer, Exhibition }

public record Command(string Type, int From = -1, int To = -1, int Revision = -1,
                      string? Mode = null, int BlackLevel = 1, int WhiteLevel = 0);
public record State(string Board, bool WhiteTurn, bool YouWhite, bool Active,
    Step[] Moves, int[] Captured, int Forced, Step? Last, int Revision, string? Outcome,
    bool Ready, bool OtherReady, string? Message, bool Paused, Analysis? LastBot,
    string Mode, int BlackLevel, int WhiteLevel, string[] Invitations, bool CanOfferDraw,
    bool? DrawOfferedByWhite, int Repetitions, bool BothKings);

public sealed class MatchServer : IAsyncDisposable
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim gate = new(1,1);
    private readonly CancellationTokenSource stop = new();
    private readonly WebApplication app;
    private MatchMode mode;
    private Difficulty blackLevel, whiteLevel;
    private bool Exhibition => mode == MatchMode.Exhibition;
    private bool BotTurn => Exhibition || (mode == MatchMode.Computer && !game.Current.White);
    private bool paused;
    private Analysis? lastBot;
    private readonly string hostKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    public string GuestKey { get; private set; } = NewKey();
    private static string NewKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
    public string HostPage => $"http://127.0.0.1:{Port}/#{hostKey}";
    private string[] links = [];
    public int Port { get; private set; }
    public Uri HostUri => new($"ws://127.0.0.1:{Port}/play/{hostKey}");
    public string Invitation(string ip) => $"http://{ip}:{Port}/#{GuestKey}";

    private WebSocket? white, black;
    private bool whiteReady, blackReady;
    private Game game = new();
    private int revision;
    private bool Active => mode != MatchMode.Menu && white != null && (mode != MatchMode.Network || black != null);

    public MatchServer(MatchMode mode = MatchMode.Menu, Difficulty blackLevel = Difficulty.Normal,
                       Difficulty whiteLevel = Difficulty.Normal, int port = 0)
    {
        this.mode = mode;
        this.blackLevel = blackLevel;
        this.whiteLevel = whiteLevel;
        var builder = WebApplication.CreateSlimBuilder(Array.Empty<string>());
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Any, port));
        app = builder.Build();
        app.UseWebSockets(new WebSocketOptions
        {
            KeepAliveInterval = TimeSpan.FromSeconds(10), KeepAliveTimeout = TimeSpan.FromSeconds(15)
        });
        void Asset(string path, string name, string mime)
        {
            using var stream = typeof(MatchServer).Assembly.GetManifestResourceStream("Checkers." + name)!;
            using var reader = new StreamReader(stream);
            string content = reader.ReadToEnd();
            app.MapGet(path, () => Results.Content(content, mime + "; charset=utf-8"));
        }
        Asset("/", "index.html", "text/html");
        Asset("/game.js", "game.js", "text/javascript");
        Asset("/style.css", "style.css", "text/css");
        app.MapGet("/play/{key}", HandleAsync);
    }

    public async Task StartAsync()
    {
        await app.StartAsync();
        var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!;
        Port = new Uri(addresses.Addresses.Single()).Port;
        if (mode == MatchMode.Network) MakeInvitations();
    }

    private void MakeInvitations()
    {
        try
        {
            links = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .OrderByDescending(n => n.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(a => Invitation(a.Address.ToString())).Distinct().Append(Invitation("127.0.0.1")).ToArray();
        }
        catch (Exception e) when (e is NetworkInformationException or IOException or UnauthorizedAccessException or PlatformNotSupportedException or SocketException)
        {
            Console.Error.WriteLine("Доступна локальная партия: " + e.Message);
            links = [Invitation("127.0.0.1")];
        }
    }

    private void ChangeMode(MatchMode next)
    {
        black?.Abort();
        black = null;
        mode = next;
        GuestKey = NewKey();
        links = [];
        if (mode == MatchMode.Network) MakeInvitations();
        Reset();
    }

    private async Task HandleAsync(HttpContext context)
    {
        string? key = context.Request.RouteValues["key"] as string;
        bool host = key == hostKey && context.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip);
        if (!context.WebSockets.IsWebSocketRequest || (!host && (mode != MatchMode.Network || key != GuestKey)))
        {
            context.Response.StatusCode = 403;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        try
        {
            await gate.WaitAsync(stop.Token);
            try
            {
                if (host ? white != null : black != null || white == null || mode != MatchMode.Network || key != GuestKey)
                {
                    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    await socket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation,
                        "Сервер занят или игрок вышел", limit.Token);
                    return;
                }
                if (host) white = socket; else black = socket;
                Reset();
                await Broadcast();
                if (Exhibition) _ = ComputerTurn(revision);
            }
            finally { gate.Release(); }

            while (socket.State == WebSocketState.Open && !stop.IsCancellationRequested)
            {
                Command? command = await Receive<Command>(socket, stop.Token);
                if (command == null) break;
                await gate.WaitAsync(stop.Token);
                try
                {
                    // Приостановить можно и в момент, когда бот уже закончил следующий шаг.
                    if (socket != (host ? white : black)) break;
                    bool control = host && (command.Type == "menu" || (Exhibition && command.Type == "pause"));
                    bool start = host && mode == MatchMode.Menu && command.Type == "start";
                    if (!control && (command.Revision != revision || (!Active && !start)))
                        await SendState(socket, host, "Позиция изменилась. Выбери ход заново.");
                    else if (!Process(command, host))
                        await SendState(socket, host, "Сейчас этот ход невозможен.");
                    else
                    {
                        revision++;
                        await Broadcast(command.Type == "decline" ? "Предложение ничьей отклонено." : null);
                        if (BotTurn && !paused && game.Outcome == null)
                            _ = ComputerTurn(revision);
                    }
                }
                finally { gate.Release(); }
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or JsonException or IOException) { }
        finally
        {
            await gate.WaitAsync();
            try
            {
                if (socket == white || socket == black)
                {
                    if (socket == white) { white = null; ChangeMode(MatchMode.Menu); }
                    else { black = null; Reset(); }
                    if (!stop.IsCancellationRequested) await Broadcast();
                }
            }
            finally { gate.Release(); }
            if (socket.State == WebSocketState.CloseReceived)
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                try { await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", limit.Token); }
                catch (Exception e) when (e is WebSocketException or OperationCanceledException) { }
            }
        }
    }

    private void Reset()
    {
        game = new Game();
        whiteReady = blackReady = false;
        paused = false;
        lastBot = null;
        revision++;
    }

    private bool Process(Command command, bool isWhite)
    {
        if (isWhite && command.Type == "menu") { ChangeMode(MatchMode.Menu); return true; }
        if (isWhite && mode == MatchMode.Menu && command.Type == "start")
        {
            if (command.BlackLevel is < 0 or > 2 || command.WhiteLevel is < 0 or > 2) return false;
            var next = command.Mode switch
            {
                "Network" => MatchMode.Network, "Computer" => MatchMode.Computer,
                "Exhibition" => MatchMode.Exhibition, _ => MatchMode.Menu
            };
            if (next == MatchMode.Menu) return false;
            blackLevel = (Difficulty)command.BlackLevel;
            whiteLevel = (Difficulty)command.WhiteLevel;
            ChangeMode(next);
            return true;
        }
        if (command.Type == "again" && game.Outcome != null)
        {
            if (isWhite) whiteReady = true; else blackReady = true;
            if (whiteReady && (mode != MatchMode.Network || blackReady)) Reset();
            return true;
        }
        if (game.Outcome != null) return false;
        if (mode == MatchMode.Network)
        {
            if (command.Type == "offer") return game.OfferDraw(isWhite);
            if (command.Type is "accept" or "decline")
                return game.ReplyDraw(isWhite, command.Type == "accept");
        }
        if (Exhibition)
        {
            switch (command.Type)
            {
                case "pause": paused = true; return true;
                case "resume" when paused: paused = false; return true;
                case "step" when paused: return PlayBotStep();
                default: return false;
            }
        }
        if (command.Type == "resign") { game.Resign(isWhite); return true; }
        return command.Type == "move" && game.Current.White == isWhite &&
               game.TryMove(command.From, command.To);
    }

    private bool PlayBotStep()
    {
        var bot = new Bot(game.Current.White ? whiteLevel : blackLevel);
        lastBot = bot.Choose(game.Current, stop.Token);
        return game.TryMove(lastBot.Step.From, lastBot.Step.To);
    }

    private async Task ComputerTurn(int expected)
    {
        try
        {
            while (true)
            {
                await Task.Delay(Exhibition ? 900 : 420, stop.Token);
                await gate.WaitAsync(stop.Token);
                try
                {
                    if (expected != revision || !Active || game.Outcome != null || paused || !BotTurn) return;
                    if (!PlayBotStep()) return;
                    expected = ++revision;
                    await Broadcast();
                }
                finally { gate.Release(); }
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task Broadcast(string? message = null)
    {
        if (white != null) await SendState(white, true, message);
        if (black != null) await SendState(black, false, message);
    }

    private async Task SendState(WebSocket socket, bool host, string? message = null)
    {
        var p = game.Current;
        var state = new State(p.Board, p.White, host, Active,
            !Exhibition && Active && host == p.White && game.Outcome == null ? p.Legal.ToArray() : [],
            Enumerable.Range(0,64).Where(p.IsTaken).ToArray(), p.Forced, game.Last,
            revision, game.Outcome, host ? whiteReady : blackReady, host ? blackReady : whiteReady, message, paused, lastBot,
            mode.ToString(), (int)blackLevel, (int)whiteLevel, host && !Active ? links : [],
            Active && mode == MatchMode.Network && host == p.White && game.CanOfferDraw,
            game.DrawOfferedByWhite, game.Repetitions, game.BothKings);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try { await Send(socket, state, limit.Token); }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or IOException)
        { socket.Abort(); }
    }

    public static Task Send<T>(WebSocket socket, T value, CancellationToken token) =>
        socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(value, Json)),
                         WebSocketMessageType.Text, true, token);

    public static async Task<T?> Receive<T>(WebSocket socket, CancellationToken token) where T : class
    {
        var buffer = new byte[typeof(T) == typeof(Command) ? 1024 : 65536];
        int used = 0;
        while (used < buffer.Length)
        {
            var data = await socket.ReceiveAsync(buffer.AsMemory(used), token);
            if (data.MessageType != WebSocketMessageType.Text) return null;
            used += data.Count;
            if (data.EndOfMessage) return JsonSerializer.Deserialize<T>(buffer.AsSpan(0,used), Json);
        }
        return null;
    }

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try { await app.StopAsync(timeout.Token); }
        catch (OperationCanceledException) { }
        await app.DisposeAsync();
    }
}
