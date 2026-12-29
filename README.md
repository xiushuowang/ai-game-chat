# AIGameChat · AI + 游戏对话框架

让游戏里的 NPC 由大模型「附身」，在游戏里以角色身份和玩家对话。**通用、可插拔、不注入游戏**：一个独立覆盖层 exe 加一层薄薄的游戏适配器，就能接多种引擎的视觉小说 / 角色扮演游戏。

> 仅面向技术研究；不含任何受版权保护的素材、文案或角色设定。BYOK（自己的 API Key）。

---

## 特性

- **通用覆盖层**：不往游戏目录写文件、不改游戏；任何能开窗口的引擎都能用（Unity / Unreal / Wolf RPG / RPG Maker / Ren'Py …）。
- **启动器主界面**：一个 exe 两个面——先看到「游戏库」封面墙；把游戏文件夹拖进去自动识别引擎并生成封面；点「启动游戏」启动器最小化到托盘、覆盖层接管，游戏退出自动回到启动器。
- **按游戏隔离**：每款游戏一套独立的 AI 配置、独立记忆、独立封面（`data/<id>/`）；新游戏首次带入已有接口设置但「启用」默认关。
- **封面三级兜底**：SteamGridDB（可选，BYOK）→ exe 图标 → 主色渐变+首字；永远不缺图。
- **边角小图标 → AI 设置页**：默认关闭；点图标进设置页打开「启用 AI 对话」才开始工作，随时可关。
- **当面聊天层**：游戏窗口底部一条「按 F9 或点这里，和 XX 说话」的提示 → 输入条 → 透明字幕（角色代表色竖条、分段、流式、淡入淡出）。
- **多角色目标 NPC**：适配器可报告多个可聊 NPC，界面上弹「和谁说话？」选择条；按角色变色、记忆按角色分档。
- **记忆**：短期原文窗口 + 长期事实抽取（每攒满 N 轮提炼一次、跨会话保留）。
- **跟随游戏**：游戏关闭后覆盖层退场（启动器模式回到启动器 / 命令行模式退出）；最小化/切走全部收起；窗口移动跟随；呼出键与游戏冲突时自动让位（改为鼠标点提示）。
- **适配器架构**：接一款新游戏只需实现 `IContextAdapter` + 在 `AdapterRegistry` 登记一行，前端全部通用。

## 内置适配的游戏

| key | 游戏 | 引擎 | 路径填什么 |
|---|---|---|---|
| `wolf` | 妹相随（Wolf RPG） | Wolf RPG Editor | 游戏目录（含 `save`）或 save 目录 / `.sav` 文件 |
| `hikikomori` | 理想のひきこもり生活 | Unity | 存档 JSON（`SaveData1.json`） |
| `otousan` | 理想のおとうさん | Unity | `SaveData_Option.json` |
| `romantic` | Romantic Escapades | Unity | `GameFrameworkSetting.dat` |
| `natsunooto` | 夏之音（UE5） | Unreal | UE4SS 状态 JSON / `.sav` / 游戏目录 |
| `dongri` | 冬日狂想曲 | RPG Maker MV | `data` 目录 |
| `xiari` | 夏日狂想曲+ | RPG Maker MV | `data` 目录 |
| `rpgmv` | 任意 RPG Maker MV/MZ 游戏 | RPG Maker MV/MZ | 游戏目录或 `www/data` 目录 |
| `renpy` | 任意 Ren'Py 游戏 | Ren'Py | `.save` 存档 或 游戏目录（存档级读取） |
| `uesave` | 任意 UE 5.4+ 游戏（GVAS 存档级，通用）；已调好 ThreeGals（夏のたまり場） | Unreal Engine | 游戏目录 / 存档目录 / `.sav` 文件 |

> 从启动器导入游戏文件夹时，`EngineDetector` 会自动识别引擎并配好适配器与路径（Wolf / RPG Maker MV·MZ / Ren'Py / Unity / Unreal；未知引擎回退为手动选适配器）。
> Unreal 游戏默认走 `uesave`（GVAS 存档级，UE 5.4+；ThreeGals 已调好：3 位角色/好感/天数/章节/位置/Otoko 点数）；`GalHome`（夏之音）走 `natsunooto`（UE4SS 运行时状态 JSON 优先，缺省退回存档）。
> 启动器启动 UE 游戏时按「PID 及进程树」找窗口（UE 的 `Xxx.exe` bootstrap 会再拉起 `Xxx-Win64-Shipping.exe`）。

## 快速开始（发布包）

1. 解压 `AIGameChat-Overlay-win-x64` 任意目录（自包含发布无需装 .NET；非自包含需要 .NET 8 桌面运行时）。
2. 双击 **`AIGameChat.Overlay.exe`** → 打开「游戏库」启动器主界面。
3. **把游戏文件夹拖进窗口**（或点右上角「导入游戏」）→ 自动识别引擎、生成封面并入库。引擎未知会标「未识别适配器」，可点底栏「适配器」手动指定。
4. 选中卡片 → 点底栏「**AI 设置**」→ 填接口预设/地址/模型/密钥 → 点「测试连接」→ 打开「**启用 AI 对话**」→「保存并应用」。
   - 每款游戏独立配置；新游戏首次会带入已有接口设置（不用重填 key），但启用开关默认关。
5. 点底栏「**启动游戏**」→ 启动器最小化到托盘，覆盖层接管：游戏窗口上沿外侧出现边角小图标，窗口底部出现「按 F9 或点这里，和 XX 说话」。
6. 游戏里按默认呼出键 **F9**（或点底部胶囊）→ 输入 → Enter 发送。Esc 关闭输入框 / 取消等待。
7. 底部字幕是角色回复（长回复自动分页）。**游戏关闭后覆盖层退场，启动器窗口回到前台**，可再启动别的游戏。
8. 托盘图标：双击/右键「显示启动器」；右键「退出」退出整个应用（游戏仍在跑时覆盖层「退出」也会退出应用）。

> 边角小图标右键：打开 AI 设置 / 切换对话对象（多 NPC 时）/ 退出。
> 侧栏「启动器设置」可填自己的 SteamGridDB API Key（可选；填了导入时尝试在线抓 600×900 竖版封面，抓不到自动降级）。
> 侧栏「AI 设置」= 底栏「AI 设置」，都是当前选中游戏的每游戏配置。

## 配置与数据（`data/`，exe 同目录）

```
data/
  games.json                 游戏库入口表（Id / Key / Label / Path / LaunchExe / AdapterPath / LastPlayed，不含密钥）
  app.json                   启动器设置（SteamGridDbKey，可选）
  <id>/config.json           该游戏的 AI 配置（字段见下表；含 API Key，仅本机）
  <id>/memory.json           该游戏的对话记忆（按角色分档）
  covers/<id>.png            该游戏的封面（600×900）
```

AI 配置字段（每游戏一份）：

| 字段 | 默认 | 说明 |
|---|---|---|
| `Enabled` | `false` | 总开关，打开才显示提示/响应呼出/主动说话 |
| `Hotkey` | `F9` | 呼出键；与游戏占用键冲突时自动让位（不吃键，只提示点击） |
| `ThemeColor` | `""` | 主题色 `#RRGGBB`；空 = 透明/中性。角色有代表色时优先用角色色 |
| `Preset` / `BaseUrl` / `Model` / `ApiKey` | DeepSeek | 接口配置。**密钥只存本机此文件，不进仓库、不进发布包** |
| `Temperature` 0~1.5 / `MaxTokens` 64~1024 / `TimeoutSeconds` 5~90 | 0.8 / 600 / 25 | 模型参数 |
| `LengthMode` | `natural` | `concise` / `natural` / `detailed` |
| `StreamEnabled` | `true` | 流式打字显示 |
| `ProactiveEnabled` / `ProactiveIdleSeconds` | `true` / 60 | 空闲多久后角色主动开口 |
| `ShowHint` | `true` | 是否显示底部提示 |

> 全部在设置页里改即可，不需要手改文件。旧版的 `overlay.config.json` 仍保留：首次启动会把其中的 Game/GamePath 迁移进游戏库并带过去一份配置；命令行直连模式（`--game`）在库里找不到对应游戏时仍会用它。

## 命令行（可选）

```
AIGameChat.Overlay.exe                      # 默认：启动器主界面（游戏库）
AIGameChat.Overlay.exe --game wolf --path "D:\game\V2.02DLC"   # 直连覆盖层（不经过启动器；库里能找到该游戏就用它的每游戏配置）
AIGameChat.Overlay.exe --demo              # 演示模式（不连游戏，双 NPC 演示多角色）
AIGameChat.Overlay.exe --settings          # 启动后直接打开 AI 设置页（配合 --game 用）
AIGameChat.Overlay.exe --window "窗口标题片段"
AIGameChat.Overlay.exe --add "D:\game\folder"   # 启动器启动时先把该游戏（文件夹/exe）导入游戏库
```

## 构建与测试

需要 .NET SDK 8。

```
cd framework
dotnet build AIGameChat.sln
dotnet test tests/AIGameChat.Core.Tests/AIGameChat.Core.Tests.csproj
```

当前：编译 0 警告 0 错误，测试 155/155。

## 发布（打包）

```
cd framework
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
```

输出 `framework/publish/AIGameChat-Overlay-win-x64/`（win-x64 自包含，解压即用）；加 `-FrameworkDependent` 可输出小体积版（需 .NET 8 桌面运行时）。

## 架构

```
src/
  AIGameChat.Core         内核：ChatAgent / IContextAdapter / ILLMProvider / IPromptComposer / IMemoryStore / IOutputParser
                          + IGameHost（薄宿主接口）/ NpcRef / ChatUiSettings / ReplySegmenter
  AIGameChat.Adapters     10 个适配器（7 个实测游戏 + Ren'Py / RPG Maker / UE 存档 3 个通用）+ EngineDetector（引擎自动识别）+ AdapterRegistry + Ue/GvasReader（UE 5.4+ GVAS 存档解析）
  AIGameChat.Overlay      启动器 + 覆盖层前端（WinForms，独立 exe）：
                          LauncherForm / CoverCard / CoverProvider（封面三级兜底）/ GameLibrary + GameConfigStore（每游戏隔离）
                          覆盖层：边角图标 / 设置页 / 选择条 / 输入条 / 字幕 / ChatOverlayController
  AIGameChat.BepInEx      Unity Mono 游戏内插件（旧 IMGUI 窗）
  AIGameChat.Il2Cpp       Unity IL2CPP 游戏内插件
  AIGameChat.Ue4ss        UE 状态导出 Lua 模组
  AIGameChat.Cli          命令行端到端验证器
tests/AIGameChat.Core.Tests  xUnit 测试（Mock OpenAI server、适配器、记忆、解析、设置、引擎识别…）
```

接新游戏（**只需要做薄的适配层**）：

1. 写一个 `IContextAdapter`：`ReadState()` 把游戏状态翻译成 `GameContext`（可填 `CharacterColor`、`AvailableNpcs` 支持多角色）；
2. 在 `AIGameChat.Adapters/AdapterRegistry.cs` 登记一行（key / Label / 路径说明 / 工厂）；
3. 如该引擎要自动识别，在 `EngineDetector` 的规则表里加特征签名（只读文件名/目录结构，不读文件内容）；
4. 覆盖层、字幕、设置、记忆、启动器全部通用，无需改前端。

游戏内注入版（BepInEx / IL2CPP）是另一套渲染后端，复用同一套 `Core` 与状态机。

## 已知限制 / 未做

- Unity 游戏内插件（BepInEx / IL2CPP）仍是旧的大窗 UI，尚未换成覆盖层这套新前端。
- 未适配的引擎：KiriKiri、RPG Maker VX Ace 等（见 `../10_引擎架构与通用性覆盖调研报告.md`）。
- zip 压缩包导入暂不支持（只支持拖入文件夹 / exe）。
- `uesave` 只解析 UE 5.4+ 的新属性标签格式（GVAS）；更早的 UE 存档 / 非标准格式会退回默认人设（还能聊，读不到进度）。其它 UE 游戏若字段名不同也可能只读到默认人设，需要按游戏补一层薄适配（复用 `GvasReader` 即可）。
- 封面在线抓取需自备 SteamGridDB API Key（可选）；不填则用 exe 图标 / 主色首字兜底。
- 仅 Windows；程序为系统 DPI 感知（SystemAware；125%/150% 缩放下按物理像素清晰渲染）。跨不同 DPI 的显示器拖动时不会逐屏重算缩放（会按主屏 DPI 继续渲染）。
- 内置适配器多为单女主：自动指定一个目标并带角色色；多角色选择条：`--demo`（妹妹/小夜）、`uesave`（ThreeGals：Reia / Niko / Yua，按目标切换好感/位置/关系）。
- 存档级适配（Wolf / RPG Maker / Ren'Py / UE 存档）在存档更新后才刷新状态；不是逐帧实时。
- ThreeGals 的显示名用工程名 `ThreeGals`（exe 产品名是通用 `BootstrapPackagedGame`；标题画面为《夏のたまり場》）。
- 许可协议（LICENSE）待作者确定后补充。

## 许可

[MIT](LICENSE)。随便用、改、商用、闭源都行，保留版权与许可声明即可。署名当前为占位 `AIGameChat contributors`，可改成你的名字 / ID。

## 相关设计文档（本地，不随仓库分发）

设计/排障/适配记录在作者本地 `../`（01 游戏流程分析 · 02 AI 模块专项 · 03 总体设计 · 10 引擎覆盖调研 · 14 妹相随接入 · 15/16 前端 UI 与 NTR 复用方案 · 18 启动器形态架构 · 19 启动器第一批 · 20 ThreeGals(GVAS)适配 · 21 发布前收尾与开源记录）。
