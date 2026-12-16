var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddSingleton<RoomManager>();
builder.Services.AddHostedService<RoomService>();
var app = builder.Build();

app.MapGet("/", () => "Hello World!");
app.MapHub<CafeHub>("/cafe");

app.Run();
