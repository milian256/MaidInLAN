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
    var text = Console.ReadLine();
    if (int.TryParse(text, out var customerId))
    {
        await connection.InvokeAsync("TakeOrder", customerId);
    }
}