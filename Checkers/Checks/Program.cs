using System.Net.WebSockets;
using Checkers.Core;
using Checkers.Server;

static void Assert(bool test, string note)
{
    if (!test) throw new InvalidOperationException(note);
}

static Position PositionOf(string pieces, bool white = true)
{
    var board = new string('.',64).ToCharArray();
    foreach (string mark in pieces.Split(' '))
        board[Square(mark[1..])] = mark[0];
    return new Position(new string(board), white);
}
static int Square(string name) => (8 - (name[1]-'0')) * 8 + name[0]-'a';
static bool Move(Game g, string a, string b) => g.TryMove(Square(a),Square(b));

var g = new Game();
Assert(!g.CanOfferDraw && !g.OfferDraw(true), "Рано предлагать ничью");
Assert(g.Current.Legal.Count == 7 && !Move(g,"a3","c5") && Move(g,"a3","b4"), "Начало игры");
g = new Game(PositionOf("wc5 bb4 wg3"));
Assert(!Move(g,"g3","f4") && Move(g,"c5","a3") && g.Outcome != null, "Обязательное взятие назад");
g = new Game(PositionOf("wb6 bc7 bf6 wa1"));
Assert(Move(g,"b6","d8") && g.Current.Board[Square("d8")] == 'W' &&
    g.Current.Forced == Square("d8") && g.Current.IsTaken(Square("c7")), "Дамка в ходе серии");
Assert(!Move(g,"a1","b2") && Move(g,"d8","h4") && g.Outcome != null &&
       g.Current.Board.Count(c => c != '.') == 2, "Продолжение боя дамкой");
g = new Game(PositionOf("Wd4 bc3 bf6"));
Assert(Move(g,"d4","b2") && !g.Current.White && g.Current.Board[Square("f6")] == 'b', "Турецкий удар");
g = new Game(PositionOf("wa3 bb4 bd6 bf4 we3"));
Assert(Move(g,"e3","g5"), "Можно выбрать короткое взятие");
g = new Game(PositionOf("wa3 bb4 bd6"));
Assert(Move(g,"a3","c5") && !Move(g,"c5","b6") && Move(g,"c5","e7"), "Серия прыжков");
g = new Game(PositionOf("Wa1 Bh6"));
Assert(g.CanOfferDraw && !g.OfferDraw(false) && g.OfferDraw(true), "Ничья при двух дамках");
Assert(!g.ReplyDraw(true,true) && g.ReplyDraw(false,false) && !g.CanOfferDraw, "Только соперник отвечает, один раз за ход");
for(int cycle = 0; cycle < 2; cycle++)
{
    Assert(Move(g,"a1","b2") && Move(g,"h6","g5") && Move(g,"b2","a1") && Move(g,"g5","h6"), "Повтор");
    Assert(g.Repetitions == cycle + 2 && g.CanOfferDraw == (cycle == 0), "Число появлений позиции");
}
Assert(g.Outcome?.StartsWith("Ничья") == true, "Троекратное повторение");
g = new Game(PositionOf("wa1 ba3 bb2",false));
Assert(Move(g,"a3","b2") == false, "Занятое поле");
g = new Game(PositionOf("wa1 bb2 bc3"));
Assert(g.Outcome?.Contains("чёрные") == true, "Блокировка");
Console.WriteLine("OK: базовые правила, дамки, серии, блокировка, ничья.");

// При c3–d4 чёрные немедленно заберут последнюю шашку e5:c3.
var trap = PositionOf("wc3 be5");
foreach (var level in Enum.GetValues<Difficulty>())
{
    var pick = new Bot(level).Choose(trap);
    int depth = level switch { Difficulty.Easy => 1, Difficulty.Normal => 4, _ => 6 };
    Assert(pick.Depth == depth && trap.Legal.Contains(pick.Step), "Глубина и законность шага");
    if (level != Difficulty.Easy) Assert(pick.Step.To == Square("b4"), "Бот пропустил поражение в один ход");
    Console.WriteLine($"{level}: c3 → {pick.Step.To}, глубина {pick.Depth}, оценка {pick.Score}, узлов {pick.Nodes}");
}
var combo = new Bot(Difficulty.Easy).Choose(PositionOf("wa3 bb4 bd6"));
Assert(combo.Score >= 50000, "Оценка должна учитывать всю серию взятий");

using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
var token = timeout.Token;
async Task<ClientWebSocket> Connect(Uri uri)
{
    var client = new ClientWebSocket();
    client.Options.Proxy = null;
    await client.ConnectAsync(uri,token);
    return client;
}
async Task<State> Read(ClientWebSocket client) =>
    await MatchServer.Receive<State>(client,token) ?? throw new Exception("Сервер закрыл соединение");
Task Send(ClientWebSocket client, State state, string type, int from=-1, int to=-1) =>
    MatchServer.Send(client,new Command(type,from,to,state.Revision),token);

await using (var server = new MatchServer(MatchMode.Network))
{
    await server.StartAsync();
    using var white = await Connect(server.HostUri);
    State a = await Read(white);
    Assert(!a.Active,"Ожидание");
    var guestUri = new Uri($"ws://127.0.0.1:{server.Port}/play/{server.GuestKey}");
    using var black = await Connect(guestUri);
    a = await Read(white);
    State b = await Read(black);
    Assert(a.Active && a.YouWhite && !b.YouWhite && a.Moves.Length == 7 && b.Moves.Length == 0,"Назначение цветов");
    using var third = await Connect(guestUri);
    Assert(await MatchServer.Receive<State>(third,token) == null && third.CloseStatus == WebSocketCloseStatus.PolicyViolation,"Третий игрок");
    await Send(black,b,"move",40,33);
    Assert((await Read(black)).Message != null,"Ход вне очереди");
    await Send(white,a,"move",-3,1000);
    Assert((await Read(white)).Message != null,"Проверка координат");
    await Send(white,a,"move",40,33);
    var old = b;
    a = await Read(white); b = await Read(black);
    Assert(a.Board == b.Board && b.Board[33] == 'w' && !b.WhiteTurn,"Доски после белого хода");
    await Send(black,old,"move",17,24);
    Assert((await Read(black)).Message != null,"Устаревший ход");
    await Send(black,b,"move",17,24);
    a = await Read(white); b = await Read(black);
    Assert(a.Board == b.Board && a.WhiteTurn && a.Board[24]=='b',"Доски после чёрного хода");
    await Send(black,b,"resign");
    a = await Read(white); b = await Read(black);
    Assert(a.Outcome == b.Outcome && a.Outcome?.Contains("белые")==true,"Сдача");
    await Send(white,a,"again");
    a = await Read(white); b = await Read(black);
    Assert(a.Ready && b.OtherReady && a.Outcome!=null,"Ждём второго игрока");
    await Send(black,b,"again");
    a = await Read(white); b = await Read(black);
    Assert(a.Outcome == null && a.Board==Position.Initial && a.Board==b.Board,"Реванш");
    await black.CloseAsync(WebSocketCloseStatus.NormalClosure,"",token);
    Assert(!(await Read(white)).Active,"Отключение");
    using var newBlack = await Connect(guestUri);
    a = await Read(white); b = await Read(newBlack);
    Assert(a.Active && b.Active && a.Board==b.Board,"Новое подключение");
    await Send(white,a,"offer");
    Assert((await Read(white)).Message != null,"Нельзя предлагать ничью в дебюте");
    var demo = new Random(15);
    for (int i = 0; i < 250 && !a.CanOfferDraw && !b.CanOfferDraw && a.Outcome == null; i++)
    {
        var current = a.WhiteTurn ? a : b;
        var step = current.Moves[demo.Next(current.Moves.Length)];
        await Send(a.WhiteTurn ? white : newBlack,current,"move",step.From,step.To);
        a = await Read(white); b = await Read(newBlack);
    }
    Assert(a.CanOfferDraw != b.CanOfferDraw,"Право на предложение у одного игрока");
    bool byWhite = a.WhiteTurn;
    await Send(byWhite ? white : newBlack,a,"offer");
    a = await Read(white); b = await Read(newBlack);
    Assert(a.DrawOfferedByWhite == byWhite && b.DrawOfferedByWhite == byWhite,"Оба видят предложение");
    await Send(byWhite ? newBlack : white,b,"accept");
    a = await Read(white); b = await Read(newBlack);
    Assert(a.Outcome == b.Outcome && a.Outcome?.Contains("соглашению")==true,"Соглашение");
    await Send(white,a,"again");
    a = await Read(white); b = await Read(newBlack);
    await Send(newBlack,b,"again");
    a = await Read(white); b = await Read(newBlack);
    Assert(a.Outcome == null && !a.CanOfferDraw && b.DrawOfferedByWhite == null,"Реванш после ничьей");
    Console.WriteLine("OK: предложение, соглашение о ничьей и реванш.");
    // Полная игра через два отдельных соединения, с проверкой каждой позиции.
    int n = 0;
    var rnd = new Random(15);
    while (a.Outcome == null && n++ < 500)
    {
        var current = a.WhiteTurn ? a : b;
        var step = current.Moves[rnd.Next(current.Moves.Length)];
        await Send(a.WhiteTurn ? white : newBlack,current,"move",step.From,step.To);
        a = await Read(white); b = await Read(newBlack);
        Assert(a.Board==b.Board && a.Revision==b.Revision && a.Outcome==b.Outcome && a.Message==null, "Синхронизация");
    }
    Assert(a.Outcome!=null,"Завершение партии");
    Console.WriteLine($"OK: сеть, 2 клиента, проверки сервера, реванш, выход. {n} шагов: {a.Outcome}.");
}
await using (var server = new MatchServer(MatchMode.Computer))
{
    await server.StartAsync();
    using var player = await Connect(server.HostUri);
    var s = await Read(player);
    await Send(player,s,"move",40,33);
    s = await Read(player);
    Assert(!s.WhiteTurn,"Очередь компьютера");
    s = await Read(player);
    Assert(s.WhiteTurn && s.Last != null && s.Moves.Length>0,"Бот ответил");
    await Send(player,s,"resign");
    s = await Read(player);
    await Send(player,s,"again");
    s = await Read(player);
    Assert(s.Board == Position.Initial && s.Outcome == null,"Реванш с ботом");
}
Console.WriteLine("OK: игра против компьютера.");

await using (var server = new MatchServer(MatchMode.Exhibition, Difficulty.Hard, Difficulty.Easy))
{
    await server.StartAsync();
    using var viewer = await Connect(server.HostUri);
    var s = await Read(viewer);
    Assert(s.Active && s.Moves.Length == 0, "Зрителю недоступны ходы");
    s = await Read(viewer);
    Assert(s.LastBot is { White: true, Depth: 1 } && !s.WhiteTurn, "Автостарт белых");
    await Send(viewer,s,"pause");
    s = await Read(viewer);
    Assert(s.Paused, "Пауза");
    await Send(viewer,s,"resign");
    s = await Read(viewer);
    Assert(s.Message != null && s.Outcome == null, "Зритель не может сдаться");
    await Task.Delay(1050, token);
    await Send(viewer,s,"step");
    s = await Read(viewer);
    Assert(s.Paused && s.WhiteTurn && s.LastBot is { White: false, Depth: > 1 }, "Одиночный шаг чёрных");
    await Send(viewer,s,"resume");
    s = await Read(viewer);
    Assert(!s.Paused, "Возобновление");
    s = await Read(viewer);
    Assert(s.LastBot is { White: true }, "Автоигра после паузы");
    await Send(viewer,s,"pause");
    s = await Read(viewer);
    int steps = 3;
    while (s.Outcome == null && steps++ < 500)
    {
        await Send(viewer,s,"step");
        var next = await Read(viewer);
        Assert(next.Paused && next.Moves.Length == 0 && next.LastBot?.White == s.WhiteTurn &&
               next.Revision == s.Revision + 1 && next.LastBot.Step == next.Last, "Пошаговая партия");
        s = next;
    }
    Assert(s.Outcome != null, "Боты завершили партию");
    Console.WriteLine($"OK: наблюдение, пауза, пошаговая игра, {steps} шагов: {s.Outcome}.");
    await Send(viewer,s,"again");
    s = await Read(viewer);
    Assert(s.Board == Position.Initial && !s.Paused && s.LastBot == null, "Реванш ботов");
    Assert((await Read(viewer)).LastBot is { White: true }, "Первый шаг после реванша");
}
