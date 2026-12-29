# AIGameChat · UE4SS 模组（夏之音 / GalHome，UE5.2）

这个目录是 **UE 引擎这一支的「L2 运行时桥」**：

- `Mods/AIGameChat/Scripts/main.lua` —— UE4SS Lua 模组，每 5 秒通过 UE 反射读一次游戏状态，写出 `AIGameChat_state.json`；
- C# 侧 `AIGameChat.Adapters/UeStateFileAdapter.cs` 读这份 JSON → 标准 `GameContext`；
- 与 `NatsuNoOtoAdapter`（L0 存档）组成 `FallbackContextAdapter`：**状态文件在就用 L2，不在就回退 L0**。

## 安装（游戏目录 `GalHome/Binaries/Win64/`）

1. 放好 **UE4SS v4.0.0**：
   - `dwmapi.dll`（代理 DLL，游戏 exe 导入表里有 dwmapi，能自动加载）
   - `ue4ss/` 整个目录（`UE4SS.dll`、`UE4SS-settings.ini`、`Mods/`）
2. 把本目录的 `Mods/AIGameChat/` 拷到 `ue4ss/Mods/AIGameChat/`
3. `ue4ss/Mods/mods.txt` 加一行（**UTF-8 无 BOM**）：
   ```
   AIGameChat : 1
   ```

## 启动注意（重要）

这个游戏在本机**默认启动（D3D12 + 全屏）会崩溃**（`0xC0000005`，崩溃地址在 `GalHome-Win64-Shipping.exe+0x20FAB6C`，与 UE4SS 无关——不带 UE4SS 同样崩）。
加参数以 D3D11 窗口模式启动即可：

```
GalHome-Win64-Shipping.exe -dx11 -windowed -ResX=1280 -ResY=720
```

（同目录的 `start_with_ai.bat` 就是这个命令。别用根目录的 `GalHome.exe` 启动器，它会丢参数。）

## 状态文件

路径：**`。<游戏>/GalHome/Binaries/Win64/AIGameChat_state.json`**（相对「进程工作目录」，用 `start_with_ai.bat` / 计划任务启动时就是 Win64 目录）。
> 注：中文目录名（如 `夏之音`）在 UE4SS 的 Lua 里经 `debug.getinfo` 取到的路径会乱码，所以不用脚本目录拼绝对路径，改用相对路径写。C# 侧 `UeStateFileAdapter` 会按候选路径找**最新修改**的那份。

```json
{
  "source": "ue4ss", "game": "GalHome",
  "favorability": 0.0, "favorabilityLevel": 1,
  "ecchiLevel": 1, "totalEcchiValue": 0.0, "zecchoValue": 0.0,
  "otokoLevel": 1, "vitalityStatus": 1, "money": 0,
  "time": 0, "storyTag": "None", "weather": "Sunny", "timePhase": "Default",
  "ts": 1798469523
}
```

`weather` / `timePhase` 已由模组把枚举值转成名字（`EWeatherTag`: Default/Sunny/Rainy/Thunder；`ETimeTag`: Default/Morning/Noon/Evening/Night），C# 再转中文（晴/下雨/雷雨、早上/中午/傍晚/夜晚）。

| 字段 | 来自 |
|---|---|
| favorability / favorabilityLevel | `StatusManagerSubsystemHelperBase.GetTotalFavorability / GetFavorabilityLevel` |
| ecchiLevel / totalEcchiValue / zecchoValue / otokoLevel / vitalityStatus / money | 同上的对应 Getter |
| time | `GameTimeSubsystemHelperBase.GetTime` |
| storyTag | `StoryAdvManagerSubsystemHelperBase.GetCurrentStoryTag` |
| weather / timePhase | `EnvironmentControlSubsystemHelperBase.GetWeather / GetTimePhase`（枚举→名字见下） |

## Lua 侧的关键约定（UE4SS 踩坑）

1. **带返回值的 UFunction 要传 out 占位表**：`obj:GetTotalFavorability(out)`，值写回 `out`（如 `out.Favorability`）；直接 `obj:GetTotalFavorability()` 会报 "expected 1 parameters"。
2. **Lua 脚本不能用 BOM**（否则 `unexpected symbol near '<\239>'`）；`mods.txt` 也不能带 BOM。
3. 写文件用 `debug.getinfo(1,"S").source` 定位脚本目录再拼 `../../../`，不要依赖进程工作目录。
