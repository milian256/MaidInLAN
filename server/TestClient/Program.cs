using MaidInLAN.Core;
using Microsoft.AspNetCore.SignalR.Client;

// Usage:  dotnet run -- [server url] create
//         dotnet run -- [server url] join ABCD
string url = args.Length > 0 && args[0].StartsWith("http") ? args[0] : "http://localhost:5009/cafe";
string[] rest = args.Where(a => !a.StartsWith("http")).ToArray();

var connection = new HubConnectionBuilder().WithUrl(url).Build();
connection.On<CafeEvent>("Event", e => Console.WriteLine($"{e.Message} (customer {e.CustomerId})"));

// Print when the phase or the ready count changes (snapshots come 10 times a second)
string lastLine = "";
connection.On<CafeState>("Snapshot", state =>
{
    var humans = state.Players.Where(p => p.Id < StaffRules.FirstStaffActorId && !p.IsAway).ToList();
    string line = $"[day {state.Day}, {state.Phase}] ready {humans.Count(p => p.IsReady)}/{humans.Count}, staff {state.Staff.Count}";
    if (line != lastLine) Console.WriteLine(line);
    lastLine = line;
});

await connection.StartAsync();

var result = rest.Length > 1 && rest[0] == "join"
    ? await connection.InvokeAsync<JoinResult>("JoinRoom", rest[1], Guid.NewGuid().ToString())
    : await connection.InvokeAsync<JoinResult>("CreateRoom", Guid.NewGuid().ToString());

if (!result.Ok)
{
    Console.WriteLine("Could not enter: " + result.Error);
    return;
}
Console.WriteLine($"In café {result.Code} as player {result.PlayerId}. Commands: take N, pickup, serve N, ready");

while (true)
{
    string? line = Console.ReadLine();
    if (line == null) break; // input closed
    var words = line.Split(' ');
    int number = 0;
    if (words.Length > 1) int.TryParse(words[1], out number);

    if (words[0] == "take") await connection.InvokeAsync("TakeOrder", number);
    if (words[0] == "pickup") await connection.InvokeAsync("PickUpOrder");
    if (words[0] == "serve") await connection.InvokeAsync("ServeOrder", number);
    if (words[0] == "ready") await connection.InvokeAsync("SetReady", true);
}
