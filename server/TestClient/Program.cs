using Microsoft.AspNetCore.SignalR.Client;

var connection = new HubConnectionBuilder()
    .WithUrl("http://localhost:5009/cafe")
    .Build();


// When the server sends "EventRaised", print the text
connection.On<string>("EventRaised", text => Console.WriteLine(text));

await connection.StartAsync();
Console.WriteLine("Connected! Press Enter to quit.");
Console.ReadLine();