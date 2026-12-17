using System.Diagnostics;

// Load test for the online café: many fake players (bots) host and join cafés and play at the same time.
// It measures what a player would notice: how long joining takes, whether snapshots keep arriving
// 10 times per second, and how long the server takes to answer a command.
//
// Usage (from the repository root, with the server running):
//   dotnet run --project server/MaidInLAN.Server -c Release
//   dotnet run --project server/LoadTest -c Release -- [options]
//
// Run with --help for the options. Exit code 0 = passed, 1 = failed, 2 = wrong arguments.

var options = LoadTestOptions.Parse(args);
if (options == null) return 2;

var url = new Uri(options.Url);
if (!url.IsLoopback && !options.AllowRemote)
{
    Console.WriteLine($"{url} is not this computer. A load test takes all café slots of that server and slows it");
    Console.WriteLine("down for real players. Add --allow-remote if you really mean it.");
    return 2;
}

Console.WriteLine($"Load test: {options.Rooms} cafés × {options.PlayersPerRoom} players = {options.Rooms * options.PlayersPerRoom} bots, " +
                  $"{options.Seconds} s, against {url}");

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true; // finish nicely and still print the results
    stop.Cancel();
};

// ---- 1. Join: one host per café, then the others join with its code ----
var bots = new List<Bot>();
var playing = new List<Bot>();
var rooms = new List<(string Code, List<Bot> Bots)>();
int botNumber = 0;
var joinClock = Stopwatch.StartNew();

var hosts = Enumerable.Range(0, options.Rooms).Select(_ => new Bot(++botNumber, url, options)).ToList();
bots.AddRange(hosts);
var codes = await Task.WhenAll(hosts.Select(h => h.HostAsync(stop.Token)));

var joinTasks = new List<Task>();
for (int r = 0; r < hosts.Count; r++)
{
    if (codes[r] is not string code) continue;
    var roomBots = new List<Bot> { hosts[r] };
    rooms.Add((code, roomBots));
    for (int p = 1; p < options.PlayersPerRoom; p++)
    {
        var bot = new Bot(++botNumber, url, options);
        bots.Add(bot);
        joinTasks.Add(bot.JoinAsync(code, stop.Token).ContinueWith(t =>
        {
            if (t.Result != null) lock (roomBots) roomBots.Add(bot);
        }));
    }
}
await Task.WhenAll(joinTasks);
foreach (var room in rooms) playing.AddRange(room.Bots);

Console.WriteLine($"Joined: {playing.Count} of {bots.Count} bots in {rooms.Count} cafés ({joinClock.Elapsed.TotalSeconds:0.0} s). " +
                  string.Join(", ", rooms.Select(r => $"{r.Code}: {r.Bots.Count}")));

// ---- 2. Play ----
if (playing.Count > 0)
{
    stop.CancelAfter(TimeSpan.FromSeconds(options.Seconds));
    var progress = Task.Run(async () =>
    {
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(10), stop.Token);
                int snapshots = playing.Sum(b => b.Stats.Snapshots);
                int served = rooms.Sum(r => r.Bots[0].LastOrdersServed);
                Console.WriteLine($"  {joinClock.Elapsed.TotalSeconds,5:0} s: {snapshots} snapshots received, {served} orders served");
            }
        }
        catch (OperationCanceledException) { }
    });
    // Task.Run: every bot gets its own loop, so a busy bot can't hold up the others.
    await Task.WhenAll(playing.Select(b => Task.Run(() => b.PlayAsync(stop.Token))).Append(progress));
}

// ---- 3. Results ----
return Report.Print(options, bots, playing, rooms) ? 0 : 1;

public class LoadTestOptions
{
    public string Url { get; set; } = "http://localhost:5009/cafe";
    public int Rooms { get; set; } = 5;          // the server allows 5 (RoomManager.MaxRooms)
    public int PlayersPerRoom { get; set; } = 4; // the server allows 4 (CafeRoom.MaxPlayers)
    public int Seconds { get; set; } = 60;
    public int ThinkMs { get; set; } = 800;      // average pause between two actions of one bot
    public bool AllowRemote { get; set; }

    // Pass limits: what a player would start to notice.
    public double MinSnapshotsPerSecond { get; set; } = 9;    // the server sends 10
    public double MaxSnapshotGapMs { get; set; } = 500;       // a freeze of half a second is visible
    public double MaxCommandP95Ms { get; set; } = 250;

    public static LoadTestOptions? Parse(string[] args)
    {
        var o = new LoadTestOptions();
        for (int i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
            try
            {
                switch (args[i])
                {
                    case "--url": o.Url = Next(); break;
                    case "--rooms": o.Rooms = int.Parse(Next()); break;
                    case "--players": o.PlayersPerRoom = int.Parse(Next()); break;
                    case "--seconds": o.Seconds = int.Parse(Next()); break;
                    case "--think-ms": o.ThinkMs = int.Parse(Next()); break;
                    case "--allow-remote": o.AllowRemote = true; break;
                    case "--max-command-ms": o.MaxCommandP95Ms = double.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture); break;
                    case "-h" or "--help": PrintHelp(); return null;
                    default: throw new ArgumentException($"Unknown option {args[i]}");
                }
            }
            catch (Exception e) when (e is ArgumentException or FormatException)
            {
                Console.WriteLine(e.Message);
                PrintHelp();
                return null;
            }
        }
        if (o.Rooms < 1 || o.PlayersPerRoom < 1 || o.Seconds < 1 || o.ThinkMs < 0)
        {
            Console.WriteLine("--rooms, --players and --seconds must be at least 1.");
            return null;
        }
        return o;
    }

    private static void PrintHelp() => Console.WriteLine("""
        Options:
          --url URL          hub address (default http://localhost:5009/cafe)
          --rooms N          cafés to open (default 5, the server's limit)
          --players N        players per café, host included (default 4, the server's limit)
          --seconds N        how long the bots play (default 60)
          --think-ms N       average pause between two actions of one bot (default 800, at least 50 is used)
          --max-command-ms N fail if 95% of commands take longer than this (default 250)
          --allow-remote     needed for any server that is not this computer

        More cafés or players than the server allows are refused; the test reports that
        as "refused" and expects it, so you can also use it to check the limits.
        """);
}

public static class Report
{
    /// <summary>Prints the results. True = the server passed.</summary>
    public static bool Print(LoadTestOptions o, List<Bot> all, List<Bot> playing, List<(string Code, List<Bot> Bots)> rooms)
    {
        Console.WriteLine();
        Console.WriteLine("==== Results ====");

        var refusals = all.SelectMany(b => b.Stats.JoinRefusals).GroupBy(r => r).ToList();
        var errors = all.SelectMany(b => b.Stats.Errors).ToList();
        int expectedBots = Math.Min(o.Rooms, 5) * Math.Min(o.PlayersPerRoom, 4);

        Console.WriteLine($"Bots playing:      {playing.Count} of {all.Count} (the server's limits allow {expectedBots})");
        foreach (var r in refusals) Console.WriteLine($"  refused {r.Count()}×: {r.Key}");

        if (playing.Count == 0)
        {
            Console.WriteLine(refusals.Count > 0
                ? "No bot got into a café. If the server is full: cafés from an earlier run stay open for 3 minutes\n" +
                  "after their last player leaves. Wait, or restart the server."
                : "No bot got into a café. Is the server running?");
            foreach (var e in errors.Take(5)) Console.WriteLine($"  {e}");
            Console.WriteLine("FAILED");
            return false;
        }

        var joinMs = playing.Select(b => b.Stats.JoinMs).ToList();
        var gaps = playing.SelectMany(b => b.Stats.SnapshotGapsMs).ToList();
        var bytes = playing.SelectMany(b => b.Stats.SnapshotBytes).ToList();
        var commandMs = playing.SelectMany(b => b.Stats.CommandMs).ToList();
        var rates = playing.Select(b => b.Stats.SnapshotsPerSecond).ToList();
        var done = playing.SelectMany(b => b.Stats.CommandsDone)
            .GroupBy(kv => kv.Key).ToDictionary(g => g.Key, g => g.Sum(kv => kv.Value));
        int rejected = playing.Sum(b => b.Stats.Rejected);
        int unanswered = playing.Sum(b => b.Stats.Unanswered);
        int disconnects = all.Sum(b => b.Stats.Disconnects);

        Console.WriteLine($"Join time:         {Describe(joinMs, "ms")}");
        Console.WriteLine($"Snapshots/s:       lowest bot {rates.Min():0.0}, average {rates.Average():0.0} (server sends 10)");
        Console.WriteLine($"Snapshot gaps:     {Describe(gaps, "ms")} (100 ms is perfect)");
        if (bytes.Count > 0) Console.WriteLine($"Snapshot size:     average {bytes.Average() / 1024:0.0} KB, largest {bytes.Max() / 1024.0:0.0} KB");
        Console.WriteLine($"Command answered:  {Describe(commandMs, "ms")} (send → event, includes up to 33 ms waiting for the next tick)");
        Console.WriteLine($"Commands worked:   {string.Join(", ", done.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key} {kv.Value}"))}");
        Console.WriteLine($"Commands refused:  {rejected} (normal: another bot was faster)");
        Console.WriteLine($"No answer in 5 s:  {unanswered}");
        Console.WriteLine($"Messages sent:     {playing.Sum(b => b.Stats.MessagesSent)}, events received: {playing.Sum(b => b.Stats.Events)}");
        Console.WriteLine($"Cafés:             {string.Join(", ", rooms.Select(r => $"{r.Code} ${r.Bots[0].LastMoney} / {r.Bots[0].LastOrdersServed} served"))}");
        Console.WriteLine($"Disconnects:       {disconnects}");
        Console.WriteLine($"Errors:            {errors.Count}");
        foreach (var e in errors.GroupBy(e => e).Take(5)) Console.WriteLine($"  {e.Count()}× {e.Key}");

        // ---- Verdict ----
        var problems = new List<string>();
        if (playing.Count < Math.Min(all.Count, expectedBots))
            problems.Add("fewer bots got in than the limits allow (cafés left over from an earlier run? they close 3 minutes after emptying)");
        if (disconnects > 0) problems.Add($"{disconnects} connection(s) dropped");
        if (errors.Count > 0) problems.Add($"{errors.Count} error(s)");
        if (rates.Min() < o.MinSnapshotsPerSecond) problems.Add($"a bot got only {rates.Min():0.0} snapshots/s (limit {o.MinSnapshotsPerSecond})");
        if (gaps.Count > 0 && gaps.Max() > o.MaxSnapshotGapMs) problems.Add($"a snapshot gap of {gaps.Max():0} ms (limit {o.MaxSnapshotGapMs})");
        if (commandMs.Count > 0 && Percentile(commandMs, 95) > o.MaxCommandP95Ms)
            problems.Add($"95% of commands took up to {Percentile(commandMs, 95):0} ms (limit {o.MaxCommandP95Ms})");
        if (unanswered > 0) problems.Add($"{unanswered} command(s) never answered");

        Console.WriteLine();
        if (problems.Count == 0)
        {
            Console.WriteLine("PASSED");
            return true;
        }
        Console.WriteLine("FAILED:");
        foreach (var p in problems) Console.WriteLine($"  - {p}");
        return false;
    }

    private static string Describe(List<double> values, string unit) => values.Count == 0
        ? "no data"
        : $"median {Percentile(values, 50):0} {unit}, 95% {Percentile(values, 95):0} {unit}, 99% {Percentile(values, 99):0} {unit}, max {values.Max():0} {unit}";

    private static double Percentile(List<double> values, double percent)
    {
        var sorted = values.OrderBy(v => v).ToList();
        int index = (int)Math.Ceiling(percent / 100 * sorted.Count) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
    }
}
