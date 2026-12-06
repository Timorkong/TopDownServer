using System.Net.WebSockets;
using TopDown.Server;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://0.0.0.0:7777");

var app = builder.Build();
app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(20),
});

GameServer game = new GameServer();

app.Map("/ws", async context =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsync("websocket required");
        return;
    }

    using WebSocket socket = await context.WebSockets.AcceptWebSocketAsync();
    await game.HandleConnection(socket, context.RequestAborted);
});

app.MapGet("/", () => Results.Text("TopDown server OK"));

Console.WriteLine("[Server] listening on http://0.0.0.0:7777/ws");
app.Run();
