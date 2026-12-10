var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddSingleton<CommandQueue>();
builder.Services.AddHostedService<CafeService>();
var app = builder.Build();

app.MapGet("/", () => "Hello World!");
app.MapHub<CafeHub>("/cafe");  

app.Run();
