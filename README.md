# TopDown Server

轻量 WebSocket 服务器：登录、房间、准备、开局，以及 30Hz 帧广播（锁步用）。

## 目录

```
Program.cs          Kestrel + /ws 端点
GameServer.cs       登录 / 房间 / 房主迁移 / 帧循环
proto/              唯一 proto 源（auth / room / frame / net）
Generated/          protoc 生成的服务端 C#（提交进仓库）
Libs/               Google.Protobuf 运行时（离线构建）
```

## 运行

```bash
dotnet build
dotnet run
# WebSocket: ws://127.0.0.1:7777/ws
# HTTP 健康检查: http://127.0.0.1:7777/
```

## 配置表（Luban）

```bash
bash Tools/Luban/gen_client.sh
```

同时写入：

- 服务端：`Generated/Config`（C#）+ `Config/Json`（JSON）
- 客户端：同级 `../Client/Packages/com.topdown.data/Runtime/Generated` + `../Client/Assets/Data/Table`

服务端启动时由 `ConfigService` 读取 `Config/Json`，可通过 HTTP 验证：

- `GET /config/hero/1001`
- `GET /config/gameconst`

## 协议

- `auth.proto`：登录请求/应答（游客身份）
- `room.proto`：房间 CRUD、准备、开始、`BattleStart{seed, players}`
- `frame.proto`：`FrameInput`（上传）/ `FramePacket`（广播）
- `net.proto`：`ClientMessage` / `ServerMessage` 的 oneof 信封

## 重新生成协议

```bash
bash proto/gen.sh
```

同时写入：

- 客户端：同级 `../Client/Packages/com.topdown.data/Runtime/ProtoGenerated`
- 服务端：`Generated/`

可通过 `CLIENT_DIR=/path/to/Client` 覆盖客户端输出目录。
