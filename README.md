# AIGameChat · 给任意游戏加一层 AI 对话

**把游戏文件夹拖进启动器，自动识别引擎，游戏里的 NPC 就能由大模型以角色身份和你聊天。**

一个独立 exe，既是「游戏库启动器」，也是贴在游戏窗口上的透明覆盖层。**不往游戏目录写文件、不改游戏、不注入进程**；游戏侧只留一层薄薄的适配器。引擎无关的内核 + 可插拔适配，让同一套 AI 对话能力可以复制到不同引擎的游戏上。

> 通用 · 可插拔 · 零注入 · BYOK（自己的 API Key，支持 OpenAI 兼容端点与本地模型） · MIT 开源
>
> 仅面向技术研究：仓库不含任何受版权保护的素材、文案、角色设定或美术；密钥只存在本机配置文件里。**样本量有限，接入新游戏可能需要补适配**，详见下方「适配说明与免责声明」。

---

## 它解决什么问题

游戏里的 NPC 台词是写死的；而大多数「AI + 游戏」尝试都是**一款游戏一套定制代码**，换个游戏就得重做。AIGameChat 把这件事拆成一条稳定的流水线：

```
游戏文件夹 ──拖入──> 引擎自动识别（只读文件名/目录结构）
                         │
                         v
                  薄适配层 IContextAdapter
              存档 / 状态文件 ──> 标准 GameContext
                         │
                         v
      PromptComposer + 短期/长期记忆 ──> OpenAI 兼容 LLM ──> 输出解析/分句
                         │
                         v
   覆盖层：底部提示 → 输入条 → 流式字幕（角色色竖条、分页、淡入淡出）
                         │
                         v
       启动器：游戏库 / 封面 / 每游戏独立配置与记忆 / 一键启动
```

内核只认标准协议 `GameContext`，不认任何具体游戏；**接一款新游戏，只要写一个适配器把它的状态翻译成 `GameContext` 并登记一行**，前端、提示词、记忆、设置、字幕全部复用。

---

## 亮点

- **零侵入**：不注入游戏、不修改游戏文件；覆盖层是独立窗口，跟随游戏窗口移动/最小化/关闭，游戏退出后自动退场回到启动器。
- **一个 exe 两个面**：默认打开「游戏库」封面墙，拖文件夹导入 → 自动识别引擎 + 生成封面 → 点「启动游戏」后启动器最小化到托盘、覆盖层接管。
- **引擎自动识别**：纯函数规则表，只读文件名与目录结构（不读文件内容），识别不出就交回用户手动选，不猜。
- **通用适配层**：`IContextAdapter` → 标准 `GameContext`；支持存档级 / 运行时状态文件级两类读取，未知字段回退默认，坏档不崩。
- **多角色目标 NPC**：适配器可报告多个可聊角色，界面弹出「和谁说话？」选择条；按角色变色、按角色分档记忆，并按目标重新读取状态。
- **记忆**：短期原文窗口 + 长期事实抽取（攒满轮次自动提炼、跨会话保留），按游戏、按角色隔离。
- **按游戏隔离**：每款游戏一套独立 AI 配置、独立记忆、独立封面；新游戏首次带入已有接口设置，但「启用 AI 对话」默认关。
- **克制的前端**：边角小图标进设置页；底部一条提示 → 输入条 → 透明字幕；流式打字、长回复分页、空闲时角色主动开口；呼出键与游戏按键冲突时自动让位改为鼠标点击。
- **封面三级兜底**：在线封面库（可选、自备 Key）→ exe 图标 → 主色渐变 + 首字，永远不缺图。
- **BYOK / 模型自由**：DeepSeek、OpenAI、OpenRouter、Ollama、LM Studio 或任意 OpenAI 兼容端点；本地模型可不填 Key。
- **干净的实现**：净室提炼机制与方法，示例角色卡与提示词模板全部重写。
- **MIT**：可商用、可闭源、可修改，保留版权与许可声明即可。

---

## 支持的引擎与状态读取方式

| 引擎族 | 识别特征 | 状态读取 | 通用适配器 |
|---|---|---|---|
| Unity | `<Name>_Data` + `UnityPlayer.dll` / `GameAssembly.dll` | 存档 JSON / 配置文件 / 运行时反射（游戏内插件路线） | 按存档布局补薄适配 |
| Unreal Engine | `Engine/` 或 `*-Win64-Shipping.exe` | GVAS 存档解析（UE 5.4+）或 UE4SS 状态 JSON | `uesave`、状态文件适配器 |
| Wolf RPG Editor | `Data/*.wolf` | 存档二进制解析 | `wolf` |
| RPG Maker MV / MZ | `www/` 或 `js/rmmz_core.js` | `data` 目录下 JSON | `rpgmv` |
| Ren'Py | `renpy/` + `game/` | `.save` 存档（pickle） | `renpy` |

当前注册表含 **10 个适配器注册项**：若干通用引擎适配器 + 若干针对特定存档布局的示例适配器。`EngineDetector` 识别引擎后自动选好适配器与路径；未知引擎可手动指定。

> **样本量不足，请注意适配情况**：这套框架最初是从少量跨上述引擎的商业视觉小说 / 角色扮演游戏中，逆向提炼机制与方法后净室重写而成（仓库不含这些游戏的素材、角色名、台词、系统提示词原文或美术）。已验证的样本数量有限，不同游戏、不同版本、不同存档格式的字段差异很大：自动识别可能落到通用适配器但读不到进度，此时需要按该游戏补一层薄适配（实现 `IContextAdapter` 即可）。**把适配器当作起点，而不是开箱即用的承诺。**

---

## 现状：一期做到了什么

| 已完成 | 说明 |
|---|---|
| 引擎无关内核 | `ChatAgent` / `IContextAdapter` / `ILLMProvider` / `IPromptComposer` / `IMemoryStore` / `IOutputParser` / `IGameHost`、标准 `GameContext`、多角色 `NpcRef`、回复分句 |
| 启动器 | 游戏库封面墙、拖拽导入、引擎自动识别、按游戏配置/记忆/封面隔离、托盘、游戏退出回到启动器 |
| 覆盖层 | 边角图标 → AI 设置页、底部提示、输入条、目标选择条、透明流式字幕、跟随游戏生命周期、全局热键与冲突让位 |
| 接口与记忆 | OpenAI 兼容 `/chat/completions`（含 SSE 流式）、6 种接口预设、短期窗口 + 长期事实抽取、按角色分档、落盘持久化 |
| 自动识别与适配 | 5 类引擎特征识别、10 个适配器注册项、GVAS 存档解析（UE 5.4+）、Ren'Py pickle、Wolf 存档、RPG Maker 数据目录、UE4SS 状态桥 |
| 工程与发布 | .NET 8 / C#、WinForms 自绘 UI（系统 DPI 感知）、一键打包脚本含密钥泄漏自检、自包含 win-x64 发布包 |
| 质量 | 编译 0 警告 0 错误，自动化测试 **155/155**（Mock OpenAI 服务、适配器、记忆、解析、设置、引擎识别） |
| 其它路线（保留） | Unity 游戏内插件（BepInEx 5 / IL2CPP）、UE4SS Lua 模组、命令行验证器——与主路径共用 `Core` |

## 还没做 / 已知限制（按轻重缓急）

**较影响体验（优先）**
- 引擎与存档格式覆盖仍有限，样本量不足，新游戏常需补适配（见上方备注）。
- Unity 游戏内插件（BepInEx / IL2CPP）仍是旧的大窗 UI，未统一到覆盖层这套前端。
- 未适配 KiriKiri、RPG Maker VX Ace 等引擎；zip 压缩包导入暂不支持（只支持文件夹 / exe）。
- 多显示器混合 DPI 不做逐屏重算；目前仅 Windows。

**中等**
- 存档级适配在存档更新后才刷新状态，不是逐帧实时；UE 存档解析限于 5.4+ 新属性标签格式，字段不同的工程可能只读到默认人设。
- 在线封面抓取需自备 API Key（可选），否则走图标 / 渐变首字兜底。
- 多数适配器为单角色自动指定；目标选择条需要适配器提供多 NPC 列表（可用 `--demo` 体验）。

**其他**
- 许可署名与提交作者目前是占位名；社区化设施（贡献指南、CI、多语言文档）待补。

## 二期目标（期望，非承诺）

一期只做「**AI 角色对话 / 剧情 Agent**」——把 NPC 聊起来。二期想把它推到下一层：

1. **从「会聊天」到「会行动」**：把对话 Agent 扩展为游戏内 Agent，引入受控的工具调用 / MCP 式代理操控，让 AI 在白名单回调范围内读取状态、触发行为，而不是只输出文本。一期刻意没做这部分。
2. **适配生态**：更多引擎与通用存档解析、社区贡献的适配器库、脱敏测试样本矩阵、通用角色卡与提示词模板。
3. **前端统一与体验**：游戏内注入版换成同一套覆盖层 UI、游戏详情页、zip 导入、混合 DPI、跨平台探索。
4. **工程质量**：端到端自动化测试矩阵、性能与稳定性基线、更完整的贡献与发布流程。

---

## 部署 / 快速开始（发布包）

1. 解压 `AIGameChat-Overlay-win-x64` 到任意目录（自包含发布，目标机器无需安装 .NET；小体积版需 .NET 8 桌面运行时）。
2. 双击 **`AIGameChat.Overlay.exe`** → 打开「游戏库」启动器。
3. **把游戏文件夹拖进窗口**（或点「导入游戏」）→ 自动识别引擎、生成封面并入库；未识别时可在底栏「适配器」手动指定。
4. 选中卡片 → 底栏「**AI 设置**」→ 填接口预设 / 地址 / 模型 / 密钥 → 「测试连接」→ 打开「**启用 AI 对话**」→「保存并应用」。
   - 每款游戏独立配置；新游戏首次带入已有接口设置，但启用开关默认关。
5. 点「**启动游戏**」→ 启动器最小化到托盘，覆盖层接管：窗口上沿外侧出现边角小图标，底部出现「按 F9 或点这里，和 XX 说话」。
6. 游戏里按 **F9**（或点底部胶囊）→ 输入 → Enter 发送；Esc 关闭输入框 / 取消等待。
7. 角色回复以底部字幕呈现（长回复自动分页）；**关闭游戏后覆盖层退场，启动器回到前台**，可继续启动别的游戏。
8. 托盘图标：双击 / 右键「显示启动器」；右键「退出」退出整个应用。边角小图标右键：打开 AI 设置 / 切换对话对象 / 退出。

> 侧栏「启动器设置」可填自己的封面库 API Key（可选）；侧栏「AI 设置」与底栏「AI 设置」都是当前选中游戏的每游戏配置。

## 从源码构建 / 测试 / 打包

# 需要 .NET SDK 8。

```bash
dotnet build AIGameChat.sln
dotnet test tests/AIGameChat.Core.Tests/AIGameChat.Core.Tests.csproj
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
```

> 完整解决方案还包含两条游戏内插件路线，需要额外引用才能编译：`AIGameChat.BepInEx` 需把 `src/AIGameChat.BepInEx/game.local.props.example` 复制为 `game.local.props` 并填目标游戏的 Managed 目录；`AIGameChat.Il2Cpp` 需自备 BepInEx 6 (IL2CPP) core 与 interop 引用（见 csproj 的 `BepInEx6CoreDir` / `Il2CppInteropDir`）。**只构建启动器 + 覆盖层**时直接 `dotnet build src/AIGameChat.Overlay/AIGameChat.Overlay.csproj` 即可（发布脚本也只依赖它）。

打包输出到 `publish/AIGameChat-Overlay-win-x64/`（win-x64 自包含，解压即用）；加 `-FrameworkDependent` 输出小体积版。脚本会复制 README / LICENSE / 示例配置，剥离调试符号（PDB 内含本机源码路径），并做**泄漏自检**（发布目录里出现真实配置文件或 PDB 即中止）。

## 配置与数据（`data/`，exe 同目录）

```
data/
  games.json              游戏库入口表（Id / Key / Label / Path / LaunchExe / AdapterPath / LastPlayed，不含密钥）
  app.json                启动器设置（封面库 Key，可选）
  <id>/config.json        该游戏的 AI 配置（含 API Key，仅本机）
  <id>/memory.json        该游戏的对话记忆（按角色分档）
  covers/<id>.png         封面（600×900）
```

主要配置字段（每游戏一份，均在设置页里改，不需要手改文件）：

| 字段 | 默认 | 说明 |
|---|---|---|
| `Enabled` | `false` | 总开关，打开才显示提示 / 响应呼出 / 主动说话 |
| `Hotkey` | `F9` | 呼出键；与游戏占用键冲突时自动让位 |
| `ThemeColor` | `""` | 主题色 `#RRGGBB`；空 = 透明/中性，角色有代表色时优先用角色色 |
| `Preset` / `BaseUrl` / `Model` / `ApiKey` | DeepSeek 预设 | 接口配置；**密钥只存本机此文件，不进仓库、不进发布包** |
| `Temperature` 0~1.5 / `MaxTokens` 64~1024 / `TimeoutSeconds` 5~90 | 0.8 / 600 / 25 | 模型参数 |
| `LengthMode` | `natural` | `concise` / `natural` / `detailed` |
| `StreamEnabled` | `true` | 流式打字显示 |
| `ProactiveEnabled` / `ProactiveIdleSeconds` | `true` / 60 | 空闲多久后角色主动开口 |
| `ShowHint` | `true` | 是否显示底部提示 |

## 命令行（可选）

```
AIGameChat.Overlay.exe                                  # 默认：启动器主界面（游戏库）
AIGameChat.Overlay.exe --game <key> --path "<游戏目录>"    # 直连覆盖层（不经过启动器）
AIGameChat.Overlay.exe --demo                            # 演示模式（不连游戏，多角色演示）
AIGameChat.Overlay.exe --settings                        # 启动后直接打开 AI 设置页
AIGameChat.Overlay.exe --window "<窗口标题片段>"
AIGameChat.Overlay.exe --add "<游戏文件夹>"               # 启动时先导入游戏库
```

## 架构与扩展

```
src/
  AIGameChat.Core         引擎无关内核：ChatAgent / 六大接口 / GameContext / NpcRef /
                          ChatUiSettings / ReplySegmenter / JsonMemoryStore / LlmFactExtractor
  AIGameChat.Adapters     适配器注册表 + EngineDetector + 引擎族解析器（含 Ue/GvasReader）
  AIGameChat.Overlay      启动器 + 透明覆盖层（WinForms，独立 exe，全部自绘）
  AIGameChat.BepInEx      Unity Mono 游戏内插件（另一套渲染后端）
  AIGameChat.Il2Cpp       Unity IL2CPP 游戏内插件
  AIGameChat.Ue4ss        UE 运行时状态导出 Lua 模组
  AIGameChat.Cli          命令行端到端验证器
tests/AIGameChat.Core.Tests  xUnit 测试（Mock OpenAI 服务、适配器、记忆、解析、设置、引擎识别…）
```

接一款新游戏 / 新引擎：

1. 实现 `IContextAdapter`：`ReadState()` 把状态翻译成 `GameContext`（可填 `CharacterColor`、`AvailableNpcs` 支持多角色；需要按目标重读时实现 `ITargetAwareAdapter`）；
2. 在 `AdapterRegistry` 登记一行（key / 显示名 / 路径说明 / 工厂）；
3. 需要自动识别时，在 `EngineDetector` 规则表加特征签名（只读文件名 / 目录结构）；
4. 加一组测试（尽量用合成或脱敏存档）。**前端、提示词、记忆、设置、启动器全部通用，无需改动。**

---

## 适配说明与免责声明

- 本项目是**净室实现**：只提炼机制与方法，不含任何具体游戏的素材、角色名、人设、台词、系统提示词原文或美术；示例角色卡与提示词模板均为新写。
- 研究样本来自少量跨 Unity / Unreal / RPG Maker / Wolf RPG / Ren'Py 等引擎的视觉小说与角色扮演游戏；**样本量不足**，存档格式与字段映射不能保证覆盖其它游戏或后续版本。自动识别与通用适配器是起点，接入时请核对读到的状态是否正确，必要时补一层薄适配。
- 密钥使用标准本地配置方案，不进仓库、不进发布包；请自备模型服务账号或使用本地模型，并自行遵守对应服务与游戏的使用条款。
- 项目仅用于技术研究，无联机、无数据采集、无遥测；覆盖层与游戏之间只有窗口与文件读取层面的交互。

## 欢迎参与

这个项目还处在早期，**最需要的是社区一起把「通用」做实**：

- 🧩 **补适配器**：新引擎、新存档格式、字段映射、多角色列表（附脱敏测试样本）；
- 🔍 **改引擎识别**：更稳的特征签名、边界情况；
- 🎨 **前端与体验**：UI/交互打磨、游戏内注入版统一、详情/导入流程；
- 📝 **文档与翻译**：更清晰的上手指南、架构说明、示例；
- 🐛 **反馈**：提 issue 说明你的引擎、存档路径与现象，或直接在 PR 里带一组测试。

贡献时请保持净室原则：不要提交密钥、真实存档、专有素材或受版权保护的文本；改动尽量带测试。一个人能验证的样本有限，欢迎用 issue / PR / ⭐ Star 帮我们把框架推向真正的通用。

## 许可

[MIT](LICENSE)。随便用、改、商用、闭源都行，保留版权与许可声明即可。当前署名 `AIGameChat contributors` 为占位，后续会替换为正式署名。
