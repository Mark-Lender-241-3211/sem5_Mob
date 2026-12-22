using System.Diagnostics;
using Checkers.Server;

await using var server = new MatchServer();
await server.StartAsync();
Console.WriteLine("Русские шашки. Открой на этом компьютере:");
Console.WriteLine(server.HostPage);
Console.WriteLine("Другу передай ссылку из меню сетевой игры. Остановка сервера: Ctrl+C.");
if (!args.Contains("--no-browser"))
{
    try { Process.Start(new ProcessStartInfo(server.HostPage) { UseShellExecute = true }); }
    catch (Exception) { Console.WriteLine("Открой ссылку вручную в браузере."); }
}
var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
Console.CancelKeyPress += (_, e) => { e.Cancel = true; done.TrySetResult(); };
await done.Task;
