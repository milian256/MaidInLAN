using Microsoft.AspNetCore.SignalR.Client;

var connection = new HubConnectionBuilder()
    .WithUrl("http://localhost:5009/cafe")
    .Build();


// When the server sends "EventRaised", print the text
connection.On<string>("EventRaised", text => Console.WriteLine(text));

await connection.StartAsync();
Console.WriteLine("Connected! Type a customer number and press Enter to take their order.");

while (true)
{
    var words = (Console.ReadLine() ?? "").Split(' ');   // "take 1" becomes "take" and "1"
    int number = 0;
    if (words.Length > 1) int.TryParse(words[1], out number);

    if (words[0] == "take") await connection.InvokeAsync("TakeOrder", number);
    if (words[0] == "pickup") await connection.InvokeAsync("PickUpOrder");
    if (words[0] == "serve") await connection.InvokeAsync("ServeOrder", number);
}