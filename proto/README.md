# TopDown Proto 仓库

本目录是工程的 **proto 协议源码仓库**，并提供一键导出工具。生成的 C# 会进入 Unity 的 Data 包，供客户端使用；同时输出 descriptor set 供服务端/其他语言使用。

## 目录结构

```
proto/
  README.md          # 本文档
  gen.sh             # macOS/Linux 导出
  gen.bat            # Windows 导出
  src/               # .proto 源码
    common.proto     # 通用类型（Vec3 / Result）
    network.proto    # 网络消息（Ping / Pong）
    battle.proto     # 战斗消息（Vitals / DamageEvent）
  out/               # 导出产物（descriptor set，可忽略）
```

## 导出

```bash
# 工程根目录
bash proto/gen.sh
```

```bat
rem Windows
proto\gen.bat
```

脚本会：

1. 读取 `proto/src/*.proto`
2. 生成 C# 到 `Client/Packages/com.topdown.data/Runtime/ProtoGenerated/`
3. 生成 descriptor set 到 `proto/out/topdown.pb`

依赖：**protoc 23.x**（macOS：`brew install protobuf`）。脚本支持 `PROTOC=/path/to/protoc` 指定版本。

## 约定

- 统一 **proto3**，每个文件写 `option csharp_namespace = "TopDown.Proto";`。
- package 命名：`topdown.<领域>`（`topdown.common` / `topdown.network` / `topdown.battle`）。
- 新增协议：在 `src/` 下新建 `<领域>.proto`，重新执行导出即可；C# 命名空间始终是 `TopDown.Proto`，不会和 Luban 的 `cfg.*` 冲突。
- 生成目录 `ProtoGenerated/` 只放自动生成代码，不要手改；它与 Luban 的 `Generated/` 平级，Luban 导出时不会清理它。
- 运行时内部仍使用 `TopDown.Data` 的普通结构体（如 `VitalsChanged`），proto 只负责跨端序列化；需要时再写映射层。

## 运行时依赖

Unity 工程 `Client/Assets/Plugins/Google.Protobuf/` 下：

- `Google.Protobuf.dll` — **3.17.3**（与 Unity 2021.3 验证可用）
- `System.Buffers.dll`
- `System.Memory.dll`
- `System.Numerics.Vectors.dll`
- `System.Runtime.CompilerServices.Unsafe.dll`

> 说明：Google.Protobuf 3.23.x 依赖 `System.Runtime.CompilerServices.Unsafe`，Unity 2021.3 默认不带，缺少时所有程序集都会报 “will not be loaded due to errors”。当前采用与同级工程一致的 3.17.3 + 依赖 DLL 组合。若要升级，请同时补齐对应依赖并在 Unity 里确认所有程序集正常加载。

`com.topdown.data` 的 asmdef 引用 `Google.Protobuf`，生成代码归属 `TopDown.Data` 程序集。

使用示例：

```csharp
var ping = new TopDown.Proto.Ping { ClientTimeMs = 123 };
byte[] bytes = ping.ToByteArray();
var parsed = TopDown.Proto.Ping.Parser.ParseFrom(bytes);
```

## 扩展其他语言

`protoc` 支持 `--java_out`、`--python_out`、`--cpp_out` 等。在 `gen.sh` 中追加对应参数即可；descriptor set（`out/topdown.pb`）也可直接交给服务端做动态解析。

## 常见问题

- **protoc 未找到**：`brew install protobuf`，或设置 `PROTOC` 环境变量。
- **Unity 报找不到 Google.Protobuf / 程序集无法加载**：确认 `Assets/Plugins/Google.Protobuf/` 下 5 个 DLL 齐全（尤其 `System.Runtime.CompilerServices.Unsafe.dll`），且 Data asmdef 的 references 含 `Google.Protobuf`。
- **改了 proto 但 C# 没变**：重新执行 `bash proto/gen.sh`，再切回 Unity 触发刷新。
