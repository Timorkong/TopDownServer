using System.Collections.Concurrent;
using System.Net.WebSockets;
using Google.Protobuf;
using TopDown.Proto;

namespace TopDown.Server;

public sealed class ClientSession
{
    public WebSocket Socket;
    public string PlayerId = string.Empty;
    public string Nickname = string.Empty;
    public string RoomId = string.Empty;
    public bool Ready;
    public int Seat = -1;
    public readonly SemaphoreSlim SendLock = new SemaphoreSlim(1, 1);

    public async Task SendAsync(ServerMessage message, CancellationToken cancellationToken)
    {
        byte[] payload = message.ToByteArray();
        await SendLock.WaitAsync(cancellationToken);
        try
        {
            await FrameCodec.SendAsync(Socket, payload, cancellationToken);
        }
        finally
        {
            SendLock.Release();
        }
    }
}

public sealed class Room
{
    public string Id;
    public string Name;
    public int MaxPlayers = 4;
    public RoomState State = RoomState.Waiting;
    public string HostId;
    public long CreatedAt;
    public int Seed;
    public int Frame;
    public readonly List<ClientSession> Members = new List<ClientSession>();
    public readonly Dictionary<int, List<PlayerFrameInput>> Pending = new Dictionary<int, List<PlayerFrameInput>>();
    public readonly object Sync = new object();
    public CancellationTokenSource Loop;

    public List<PlayerFrameInput> TakeInputs(int frame)
    {
        lock (Sync)
        {
            if (Pending.TryGetValue(frame, out List<PlayerFrameInput> inputs))
            {
                Pending.Remove(frame);
                return inputs;
            }
        }

        return new List<PlayerFrameInput>();
    }

    public void StoreInputs(int frame, IEnumerable<PlayerFrameInput> inputs)
    {
        lock (Sync)
        {
            Pending[frame] = new List<PlayerFrameInput>(inputs);
            if (Pending.Count > 120)
            {
                int oldest = int.MaxValue;
                foreach (int key in Pending.Keys)
                {
                    if (key < oldest) oldest = key;
                }
                if (oldest != int.MaxValue) Pending.Remove(oldest);
            }
        }
    }
}

public static class FrameCodec
{
    private const int MaxFrameBytes = 1024 * 1024;

    public static async Task<byte[]> ReadAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        byte[] header = new byte[4];
        if (!await ReadExactAsync(socket, header, 0, 4, cancellationToken)) return null;

        int length = (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3];
        if (length <= 0 || length > MaxFrameBytes) return null;

        byte[] payload = new byte[length];
        return await ReadExactAsync(socket, payload, 0, length, cancellationToken) ? payload : null;
    }

    public static async Task SendAsync(WebSocket socket, byte[] payload, CancellationToken cancellationToken)
    {
        byte[] frame = new byte[4 + payload.Length];
        int length = payload.Length;
        frame[0] = (byte)(length >> 24);
        frame[1] = (byte)(length >> 16);
        frame[2] = (byte)(length >> 8);
        frame[3] = (byte)length;
        Buffer.BlockCopy(payload, 0, frame, 4, payload.Length);

        await socket.SendAsync(new ArraySegment<byte>(frame), WebSocketMessageType.Binary, true, cancellationToken);
    }

    private static async Task<bool> ReadExactAsync(WebSocket socket, byte[] buffer, int offset, int count,
        CancellationToken cancellationToken)
    {
        int read = 0;
        while (read < count)
        {
            WebSocketReceiveResult result = await socket.ReceiveAsync(
                new ArraySegment<byte>(buffer, offset + read, count - read), cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close) return false;
            read += result.Count;
        }

        return true;
    }
}

public sealed class GameServer
{
    private readonly Dictionary<string, Room> rooms = new Dictionary<string, Room>(StringComparer.OrdinalIgnoreCase);
    private readonly object roomsLock = new object();
    private readonly HashSet<ClientSession> sessions = new HashSet<ClientSession>();
    private readonly object sessionsLock = new object();
    private int playerCounter;

    public async Task HandleConnection(WebSocket socket, CancellationToken cancellationToken)
    {
        ClientSession session = new ClientSession { Socket = socket };
        Console.WriteLine("[Server] client connected");

        try
        {
            while (socket.State == WebSocketState.Open)
            {
                byte[] payload = await FrameCodec.ReadAsync(socket, cancellationToken);
                if (payload == null) break;

                ClientMessage message;
                try
                {
                    message = ClientMessage.Parser.ParseFrom(payload);
                }
                catch (Exception exception)
                {
                    Console.WriteLine("[Server] bad message: " + exception.Message);
                    continue;
                }

                await Dispatch(session, message, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (WebSocketException exception)
        {
            Console.WriteLine("[Server] websocket closed: " + exception.Message);
        }
        finally
        {
            await RemoveFromRoomAsync(session, cancellationToken);
            RemoveSession(session);
            Console.WriteLine("[Server] client disconnected: " + session.PlayerId);
        }
    }

    private async Task Dispatch(ClientSession session, ClientMessage message, CancellationToken cancellationToken)
    {
        switch (message.PayloadCase)
        {
            case ClientMessage.PayloadOneofCase.Login:
                await Login(session, message.Login, cancellationToken);
                break;

            case ClientMessage.PayloadOneofCase.ListRooms:
                await Send(session, new ServerMessage { RoomList = BuildRoomList() }, cancellationToken);
                break;

            case ClientMessage.PayloadOneofCase.CreateRoom:
                await CreateRoom(session, message.CreateRoom, cancellationToken);
                break;

            case ClientMessage.PayloadOneofCase.JoinRoom:
                await JoinRoom(session, message.JoinRoom, cancellationToken);
                break;

            case ClientMessage.PayloadOneofCase.LeaveRoom:
                await RemoveFromRoomAsync(session, cancellationToken);
                await Send(session, new ServerMessage
                {
                    RoomOp = new RoomOperationResponse { Code = 0, Message = "left" }
                }, cancellationToken);
                break;

            case ClientMessage.PayloadOneofCase.SetReady:
                await SetReady(session, message.SetReady, cancellationToken);
                break;

            case ClientMessage.PayloadOneofCase.StartBattle:
                await StartBattle(session, cancellationToken);
                break;

            case ClientMessage.PayloadOneofCase.FrameInput:
                StoreFrameInput(session, message.FrameInput);
                break;

            default:
                await SendError(session, 400, "unknown message", cancellationToken);
                break;
        }
    }

    private async Task Login(ClientSession session, LoginRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(session.PlayerId))
        {
            session.PlayerId = "P" + Interlocked.Increment(ref playerCounter);
            string nickname = string.IsNullOrWhiteSpace(request.Nickname) ? "Player" : request.Nickname.Trim();
            session.Nickname = nickname.Length > 16 ? nickname.Substring(0, 16) : nickname;
            lock (sessionsLock) sessions.Add(session);
            Console.WriteLine("[Server] login " + session.PlayerId + " " + session.Nickname);
        }

        await Send(session, new ServerMessage
        {
            Login = new LoginResponse
            {
                Code = 0,
                PlayerId = session.PlayerId,
                DisplayName = session.Nickname,
                Message = "ok",
            }
        }, cancellationToken);
    }

    private async Task CreateRoom(ClientSession session, CreateRoomRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(session.PlayerId))
        {
            await SendError(session, 401, "login required", cancellationToken);
            return;
        }

        if (!string.IsNullOrEmpty(session.RoomId))
        {
            await SendError(session, 409, "already in room", cancellationToken);
            return;
        }

        Room room;
        lock (roomsLock)
        {
            string roomName = string.IsNullOrWhiteSpace(request.Name)
                ? session.Nickname + " 的房间"
                : request.Name.Trim();
            if (roomName.Length > 20) roomName = roomName.Substring(0, 20);

            room = new Room
            {
                Id = NewRoomId(),
                Name = roomName,
                MaxPlayers = 4,
                HostId = session.PlayerId,
                CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                Seed = Random.Shared.Next(1, int.MaxValue),
            };
            rooms[room.Id] = room;
        }

        JoinRoomInternal(room, session);
        await Send(session, new ServerMessage
        {
            RoomOp = new RoomOperationResponse { Code = 0, Message = "created", Room = BuildRoomInfo(room) }
        }, cancellationToken);
        await BroadcastRoom(room, cancellationToken);
        await BroadcastLobby(cancellationToken);
    }

    private async Task JoinRoom(ClientSession session, JoinRoomRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(session.PlayerId))
        {
            await SendError(session, 401, "login required", cancellationToken);
            return;
        }

        if (!string.IsNullOrEmpty(session.RoomId))
        {
            await SendError(session, 409, "already in room", cancellationToken);
            return;
        }

        Room room;
        lock (roomsLock)
        {
            rooms.TryGetValue(request.RoomId ?? string.Empty, out room);
        }

        if (room == null)
        {
            await SendError(session, 404, "room not found", cancellationToken);
            return;
        }

        string joinError = null;
        lock (room.Sync)
        {
            if (room.State == RoomState.InBattle) joinError = "battle already started";
            else if (room.Members.Count >= room.MaxPlayers || FindFreeSeat(room) < 0) joinError = "room full";
        }

        if (joinError != null)
        {
            await SendError(session, 409, joinError, cancellationToken);
            return;
        }

        JoinRoomInternal(room, session);
        await Send(session, new ServerMessage
        {
            RoomOp = new RoomOperationResponse { Code = 0, Message = "joined", Room = BuildRoomInfo(room) }
        }, cancellationToken);
        await BroadcastRoom(room, cancellationToken);
        await BroadcastLobby(cancellationToken);
    }

    private void JoinRoomInternal(Room room, ClientSession session)
    {
        lock (room.Sync)
        {
            if (!room.Members.Contains(session)) room.Members.Add(session);
            session.RoomId = room.Id;
            session.Ready = false;
            session.Seat = FindFreeSeat(room);
        }
    }

    private static int FindFreeSeat(Room room)
    {
        for (int seat = 0; seat < room.MaxPlayers; seat++)
        {
            bool used = false;
            foreach (ClientSession member in room.Members)
            {
                if (member.Seat == seat) { used = true; break; }
            }
            if (!used) return seat;
        }
        return -1;
    }

    private async Task SetReady(ClientSession session, SetReadyRequest request, CancellationToken cancellationToken)
    {
        Room room = FindRoom(session);
        if (room == null)
        {
            await SendError(session, 404, "not in room", cancellationToken);
            return;
        }

        lock (room.Sync)
        {
            session.Ready = request.Ready;
        }

        await BroadcastRoom(room, cancellationToken);
        await BroadcastLobby(cancellationToken);
    }

    private async Task StartBattle(ClientSession session, CancellationToken cancellationToken)
    {
        Room room = FindRoom(session);
        if (room == null)
        {
            await SendError(session, 404, "not in room", cancellationToken);
            return;
        }

        List<ClientSession> members;
        lock (room.Sync)
        {
            if (room.HostId != session.PlayerId)
            {
                SendError(session, 403, "only host can start", cancellationToken).GetAwaiter().GetResult();
                return;
            }

            if (room.State != RoomState.Waiting)
            {
                SendError(session, 409, "already started", cancellationToken).GetAwaiter().GetResult();
                return;
            }

            foreach (ClientSession member in room.Members)
            {
                if (!member.Ready && member.PlayerId != room.HostId)
                {
                    SendError(session, 409, "not all players ready", cancellationToken).GetAwaiter().GetResult();
                    return;
                }
            }

            room.State = RoomState.InBattle;
            members = new List<ClientSession>(room.Members);
        }

        BattleStart start = new BattleStart
        {
            RoomId = room.Id,
            Seed = room.Seed,
        };

        List<PlayerInfo> players = new List<PlayerInfo>();
        List<ClientSession> ordered = new List<ClientSession>(members);
        ordered.Sort((a, b) =>
        {
            int ah = a.PlayerId == room.HostId ? 0 : 1;
            int bh = b.PlayerId == room.HostId ? 0 : 1;
            return ah.CompareTo(bh);
        });
        foreach (ClientSession member in ordered)
        {
            players.Add(ToPlayerInfo(member, room));
        }

        foreach (ClientSession member in members)
        {
            BattleStart copy = start.Clone();
            copy.Players.AddRange(players);
            await Send(member, new ServerMessage { BattleStart = copy }, cancellationToken);
        }

        await BroadcastRoom(room, cancellationToken);
        await BroadcastLobby(cancellationToken);
        room.Loop = new CancellationTokenSource();
        _ = Task.Run(() => BattleLoop(room, room.Loop.Token));
        Console.WriteLine("[Server] battle started room=" + room.Id + " seed=" + room.Seed);
    }

    private async Task BattleLoop(Room room, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                int frame;
                List<ClientSession> members;
                lock (room.Sync)
                {
                    if (room.Members.Count == 0) break;
                    frame = ++room.Frame;
                    members = new List<ClientSession>(room.Members);
                }

                FramePacket packet = new FramePacket { Frame = frame };
                packet.Inputs.AddRange(room.TakeInputs(frame));

                foreach (ClientSession member in members)
                {
                    try
                    {
                        await member.SendAsync(new ServerMessage { Frame = packet }, cancellationToken);
                    }
                    catch (Exception)
                    {
                        // 单个客户端断线不阻塞帧循环
                    }
                }

                await Task.Delay(33, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void StoreFrameInput(ClientSession session, FrameInput input)
    {
        Room room = FindRoom(session);
        if (room == null || room.State != RoomState.InBattle) return;

        room.StoreInputs(input.Frame, input.Inputs);
    }

    private async Task RemoveFromRoomAsync(ClientSession session, CancellationToken cancellationToken)
    {
        Room room = FindRoom(session);
        if (room == null)
        {
            session.RoomId = string.Empty;
            session.Seat = -1;
            session.Ready = false;
            return;
        }

        bool empty;
        lock (room.Sync)
        {
            room.Members.Remove(session);
            empty = room.Members.Count == 0;

            if (!empty && room.HostId == session.PlayerId)
            {
                ClientSession newHost = room.Members[0];
                foreach (ClientSession member in room.Members)
                {
                    if (member.Seat < newHost.Seat) newHost = member;
                }
                room.HostId = newHost.PlayerId;
            }
        }

        session.RoomId = string.Empty;
        session.Seat = -1;
        session.Ready = false;

        if (empty)
        {
            lock (roomsLock)
            {
                rooms.Remove(room.Id);
            }

            room.Loop?.Cancel();
            room.Loop?.Dispose();
            Console.WriteLine("[Server] room deleted: " + room.Id);
        }
        else
        {
            await BroadcastRoom(room, cancellationToken);
        }

        await BroadcastLobby(cancellationToken);
    }

    private void RemoveSession(ClientSession session)
    {
        lock (sessionsLock) sessions.Remove(session);
    }

    private async Task BroadcastLobby(CancellationToken cancellationToken)
    {
        RoomListPush push = new RoomListPush();
        push.Rooms.AddRange(BuildRoomList().Rooms);

        List<ClientSession> targets;
        lock (sessionsLock) targets = new List<ClientSession>(sessions);

        foreach (ClientSession session in targets)
        {
            try
            {
                await session.SendAsync(new ServerMessage { RoomListPush = push }, cancellationToken);
            }
            catch (Exception)
            {
            }
        }
    }

    private Room FindRoom(ClientSession session)
    {
        if (string.IsNullOrEmpty(session.RoomId)) return null;

        lock (roomsLock)
        {
            return rooms.TryGetValue(session.RoomId, out Room room) ? room : null;
        }
    }

    private async Task BroadcastRoom(Room room, CancellationToken cancellationToken)
    {
        List<ClientSession> members;
        RoomInfo info = BuildRoomInfo(room, out members);
        foreach (ClientSession member in members)
        {
            try
            {
                await member.SendAsync(new ServerMessage { RoomState = new RoomStatePush { Room = info } },
                    cancellationToken);
            }
            catch (Exception)
            {
            }
        }
    }

    private RoomListResponse BuildRoomList()
    {
        RoomListResponse response = new RoomListResponse();
        lock (roomsLock)
        {
            List<Room> ordered = new List<Room>(rooms.Values);
            ordered.Sort((a, b) => b.CreatedAt.CompareTo(a.CreatedAt));
            foreach (Room room in ordered)
            {
                response.Rooms.Add(BuildRoomInfo(room));
            }
        }

        return response;
    }

    private RoomInfo BuildRoomInfo(Room room)
    {
        List<ClientSession> ignored;
        return BuildRoomInfo(room, out ignored);
    }

    private RoomInfo BuildRoomInfo(Room room, out List<ClientSession> members)
    {
        RoomInfo info = new RoomInfo();
        lock (room.Sync)
        {
            info.RoomId = room.Id;
            info.Name = room.Name;
            info.State = room.State;
            info.MaxPlayers = room.MaxPlayers;
            info.HostId = room.HostId;
            info.CreatedAt = room.CreatedAt;
            members = new List<ClientSession>(room.Members);
            members.Sort((a, b) => a.Seat.CompareTo(b.Seat));

            foreach (ClientSession member in members)
            {
                info.Players.Add(ToPlayerInfo(member, room));
            }
        }

        return info;
    }

    private static PlayerInfo ToPlayerInfo(ClientSession session, Room room)
    {
        return new PlayerInfo
        {
            PlayerId = session.PlayerId,
            DisplayName = session.Nickname,
            Ready = session.Ready,
            Host = session.PlayerId == room.HostId,
            Seat = session.Seat,
        };
    }

    public object GetRoomsDebug()
    {
        lock (roomsLock)
        {
            List<object> result = new List<object>();
            foreach (Room room in rooms.Values)
            {
                List<object> players = new List<object>();
                lock (room.Sync)
                {
                    foreach (ClientSession member in room.Members)
                    {
                        players.Add(new
                        {
                            id = member.PlayerId,
                            name = member.Nickname,
                            seat = member.Seat,
                            ready = member.Ready,
                            host = member.PlayerId == room.HostId,
                        });
                    }
                }

                result.Add(new
                {
                    id = room.Id,
                    name = room.Name,
                    state = room.State.ToString(),
                    host = room.HostId,
                    players,
                });
            }

            return result;
        }
    }

    private static string NewRoomId()
    {
        string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        Random random = Random.Shared;
        char[] result = new char[4];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = chars[random.Next(chars.Length)];
        }

        return new string(result);
    }

    private Task Send(ClientSession session, ServerMessage message, CancellationToken cancellationToken)
    {
        return session.SendAsync(message, cancellationToken);
    }

    private Task SendError(ClientSession session, int code, string message, CancellationToken cancellationToken)
    {
        return Send(session, new ServerMessage
        {
            Error = new ErrorMessage { Code = code, Message = message }
        }, cancellationToken);
    }
}
