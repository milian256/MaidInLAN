using MaidInLAN.Core;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
// level.json is exported from the game (see docs): the places to build on and the walkable floor.
var levelPath = Path.Combine(AppContext.BaseDirectory, "level.json");
var level = LevelData.FromJson(File.ReadAllText(levelPath));
builder.Services.AddSingleton(level);
builder.Services.AddSingleton<RoomManager>();
builder.Services.AddHostedService<RoomService>();
var app = builder.Build();

app.MapGet("/", () => "Hello World!");
app.MapHub<CafeHub>("/cafe");

app.Run();
