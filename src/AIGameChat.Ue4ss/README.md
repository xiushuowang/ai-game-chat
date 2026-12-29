# AIGameChat · UE4SS 运行时状态桥（L2）

这一支是 Unreal 引擎的**运行时状态桥**：不解析存档，而是让游戏内的 Lua 模组周期性读取运行时状态并写出一份 JSON，C# 侧再把它翻译成标准 `GameContext`。

- `Mods/AIGameChat/Scripts/main.lua`：UE4SS Lua 模组，约每 5 秒通过 UE 反射读一次状态，写出 `AIGameChat_state.json`；
- `AIGameChat.Adapters/UeStateFileAdapter.cs`：读这份 JSON → 标准 `GameContext`；
- 与存档级适配器组成 `FallbackContextAdapter`：**状态文件在就用 L2 运行时状态，不在就回退 L0 存档**。

> 这是「通用适配器 + 可选运行时桥」的一个范例：字段随游戏而异，接入新游戏时按该游戏的反射接口调整 Lua 侧取值与 JSON 字段，C# 侧保持通用读取。

## 安装（放进游戏的 `Binaries/Win64/`）

1. 放好 **UE4SS**（代理 DLL + `ue4ss/` 目录，含 `UE4SS.dll`、`UE4SS-settings.ini`、`Mods/`）。
2. 把本目录的 `Mods/AIGameChat/` 拷到 `ue4ss/Mods/AIGameChat/`。
3. `ue4ss/Mods/mods.txt` 加一行（**UTF-8 无 BOM**）：

   ```
   AIGameChat : 1
   ```

## 状态文件

模组把 JSON 写到进程工作目录（用启动脚本 / 计划任务启动时通常是 `Binaries/Win64/`）；C# 侧按候选路径找**最新修改**的那份。

> 注意：非 ASCII 目录名在 Lua 侧经 `debug.getinfo` 取路径可能乱码，因此不要用脚本目录拼绝对路径，改用相对路径写。

示例结构（字段名仅为该桥的约定示例，按游戏调整）：

```json
{
  "source": "ue4ss",
  "game": "<工程名>",
  "favorability": 0.0,
  "favorabilityLevel": 1,
  "money": 0,
  "time": 0,
  "storyTag": "None",
  "weather": "Sunny",
  "timePhase": "Default",
  "ts": 1798469523
}
```

枚举类字段（如天气 / 时段）建议在 Lua 侧先转成名字再写出，C# 侧只做显示文本映射，便于跨游戏复用。

## Lua 侧的关键约定（UE4SS 踩坑）

1. **带返回值的 UFunction 要传 out 占位表**：`obj:GetSomeValue(out)`，值写回 `out`（如 `out.Value`）；直接 `obj:GetSomeValue()` 会报 "expected 1 parameters"。
2. **Lua 脚本与 `mods.txt` 都不能带 BOM**（否则 `unexpected symbol near '<\239>'`）。
3. 写文件用 `debug.getinfo(1,"S").source` 定位脚本目录再拼相对路径，不要依赖进程工作目录。

## 现状

该桥与 Unity 游戏内插件一样，属于「另一条注入路线」的保留实现；启动器 + 覆盖层主路径不依赖它。对应的设置/字幕 UI 尚未统一到覆盖层那套前端。
