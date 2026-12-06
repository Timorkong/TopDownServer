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
ConfigService config = new ConfigService();
config.Load(Path.Combine(AppContext.BaseDirectory, "Config", "Json"));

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

app.MapGet("/config/hero/{id:int}", (int id) =>
{
    cfg.Hero hero = config.GetHero(id);
    return hero == null
        ? Results.NotFound()
        : Results.Json(new { hero.Id, hero.Name, hero.Hp, hero.Atk, hero.MoveSpeed });
});

app.MapGet("/config/gameconst", () =>
{
    cfg.GameConst gameConst = config.GetGameConst();
    return gameConst == null
        ? Results.NotFound()
        : Results.Json(new
        {
            gameConst.PlayerMoveSpeed,
            gameConst.DodgeCooldown,
            gameConst.FireInterval,
            gameConst.AimRadius,
            gameConst.DefaultHeroId,
        });
});

Console.WriteLine("[Server] listening on http://0.0.0.0:7777/ws");
app.Run();
