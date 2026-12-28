# <img src="assets/anode.svg" width="36" height="36" alt=""> Anode — 面向 Claude Code 和 Codex 的 Windows 后台 computer use

[English](https://github.com/skulitom/Anode/blob/main/README.md) · 简体中文 · [日本語](https://github.com/skulitom/Anode/blob/main/README.ja.md) · [한국어](https://github.com/skulitom/Anode/blob/main/README.ko.md) · [Español](https://github.com/skulitom/Anode/blob/main/README.es.md) · [Português (Brasil)](https://github.com/skulitom/Anode/blob/main/README.pt-BR.md)

> 本文是英文 README 的完整译本，译自 2026 年 12 月 22 日的英文版。两者如有出入，以[英文 README](https://github.com/skulitom/Anode/blob/main/README.md) 为准。除《多个智能体会话共用一个 seat》一页外，文中链接的文档和比较页面都是英文的。

**直接操作你的 Windows 桌面的 computer use 智能体可能会接管你的鼠标和键盘；Anode 则给它们一个自己的桌面。** Anode 是一个 Windows MCP 服务器和命令行工具（CLI），用于后台 computer use（让 AI 智能体操作电脑界面）、隔离的图形界面测试和 UI 自动化。Claude Code、Codex 或其他本地（stdio）MCP 客户端会得到一个与你的会话分开的交互式 Windows 会话，它有自己的屏幕、指针和键盘焦点，称为 *seat*。能否看到 seat，在 Anode 本身启动时就已决定：如果是你的智能体通过 MCP 启动 Anode，或者你用 `anode start --hidden` 启动它，seat 就是隐藏的；如果你用 `anode start` 或 `anode up` 启动它，会打开查看器。之后可以用 `anode show` 打开查看器。智能体在 seat 里用 Anode 自己的工具操作原生应用和有头（headed）浏览器并截图，你则继续在自己的会话里工作。Anode 不会改变 Claude 或 Codex 内置的 computer use：智能体改为通过 Anode 的 MCP 工具工作。

**智能体在隐藏的 seat 里工作时，不抢你的鼠标，不抢你当前应用的键盘焦点，你的屏幕上也不会出现截屏边框**：它的点击、按键和截图都发生在 seat 里。

**提前说明限制：** 需要 x64 架构，以及 Windows 10/11 专业版、企业版或教育版，或带远程桌面主机的 Windows Server；不支持 Windows 家庭版、macOS 或 Linux。seat 是以你的身份登录的第二个 Windows 会话，使用你的文件、账户和网络，所以它不是沙箱。每台电脑同一时间只有一个 seat，智能体轮流使用。如果你只用 PIN 或 Windows Hello 登录 Windows，seat 需要你的 Windows 密码：你要在 Windows 对话框中亲自输入，智能体无法代劳；每次重新连接（Reconnect）时 Windows 都会再次要求输入，以后再创建 seat 时也可能要求（[登录](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time)）。

![智能体在 Anode 的后台 seat 中点击计算器，并在一个示例网页应用中勾选一项任务](assets/demo.gif)

<sub>用 Anode 0.11.0 在 seat 内录制，来自真实的 MCP 工具调用。调用之间的空闲时间已剪掉；九次点击实际用时 0.4 秒，这里以四分之一的速度显示。</sub>

[![Release](https://img.shields.io/github/v/release/skulitom/Anode)](https://github.com/skulitom/Anode/releases/latest)
[![Windows build](https://github.com/skulitom/Anode/actions/workflows/build.yml/badge.svg)](https://github.com/skulitom/Anode/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

- **适合谁：** 在 Windows 上让 AI 智能体测试自己的桌面应用、浏览器页面或 Android 应用，或在真实的 Windows 程序中完成其他工作，同时自己还要继续使用这台电脑的开发者；以及让多个智能体在一个共享的后台桌面上轮流工作的人。
- **什么时候用：** 智能体需要在原生应用或有头浏览器中点击、输入、读取控件和截图，而且不能接管你的鼠标、键盘或屏幕时。
- **什么时候不用：** 你使用的是 Windows 家庭版或 macOS；你需要安全沙箱（seat 以你的用户身份运行，使用你的文件和网络）；或者任务根本不需要桌面：这时 API、shell 或无头（headless）浏览器测试更简单。[何时用哪个](docs/COMPARISON.md)比较了各种替代方案。
- **与其他工具的比较：** 我们把 Anode 与 BgDesk、Windows-MCP、Desktop Touch MCP、windows-computer-use-mcp 和 Terminator 做了比较，看智能体是否会移动你真实的鼠标指针，并附上 Anode 的实测结果：[面向 AI 智能体的 Windows 桌面自动化工具比较](https://skulitom.github.io/Anode/compare/windows-desktop-automation-for-ai-agents/)（2026 年 10 月 24 日核对；2026 年 12 月 2 日根据各自的 README 加入 Slipwing 和 Sidehand）。
- **在用 Windows-MCP？** 从 0.8.8 版起，它的控制闸门（control gate）会在你使用自己的鼠标或键盘时暂停智能体。把它放在 seat 里运行，你的输入就留在你自己的会话中：[在后台运行 Windows-MCP](https://skulitom.github.io/Anode/compare/windows-mcp-in-the-background/)（2026 年 10 月 22 日在无人使用电脑时测试：13 次工具调用，没有暂停，电脑的鼠标指针从未移动；有人同时使用电脑时的情况尚未测量）。
- **在用 Codex、Claude、GitHub Copilot、agent-desktop 或 Cua Driver 的 computer use？** 根据它们自己的文档，Codex 在 Windows 上会接管你的鼠标指针和前台窗口，Claude 在 Windows 上工作时会隐藏你的其他窗口（它的后台模式只支持 macOS），而 Copilot 的应用、agent-desktop 和 Cua Driver 会尽量在后台工作，这三者都在你自己的会话中进行。它们与 Anode 的 seat 相比如何：[Windows 上的后台 AI computer use](https://skulitom.github.io/Anode/compare/windows-computer-use-in-the-background/)（2026 年 11 月 6 日核对；其他工具依据其文档，我们没有运行）。单独的会话与 agent-desktop、Asctrl、dsh-windows-parallel-mcp 和微软的会话容器相比：[单独的 Windows 会话多了什么](#单独的-windows-会话多了什么)（2026 年 11 月 29 日，依据它们的文档和代码，我们一个都没有运行）。
- **在用 Claude Code？** 根据其文档，Claude Code 命令行自带的 computer use 在 Windows 上不可用。借助 Anode 的 MCP 服务器，以无头（headless）模式运行的 Claude Code 构建了一个 Windows Forms 应用，在 seat 中启动它，在那里发现了一个错误的合计，修复源代码，重新构建并重新检查；6 次运行中有 5 次完成，而且这个应用从未在电脑自己的桌面上出现窗口或成为前台窗口：[Claude Code 在 Windows 上的后台 computer use](https://skulitom.github.io/Anode/compare/claude-code-background-computer-use-windows/)（2026 年 11 月 15 日用 Claude Code 2.1.325 和 Anode 0.11.4 测试；停下的那次运行是因为我们自己的权限列表拒绝了一个工具；一个小应用，6 次运行）。
- **在用 Codex 或 Orca，并被告知要用虚拟机？** 根据 OpenAI 的文档，Codex 在 Windows 上的 computer use 无法在后台工作，他们建议使用 Windows 虚拟机；微软 MXC 会话容器的设计文档说，合成输入在其中会被阻止；微软的 Agent Workspace 仍是非公开预览版。如何改为在 Codex 中注册 Anode，以及什么时候虚拟机、Windows 沙盒或 MXC 仍是更好的选择：[无需虚拟机的 Windows 后台 computer use](https://skulitom.github.io/Anode/compare/background-computer-use-windows-without-vm/)（2026 年 11 月 19 日核对；Codex、Orca 和 MXC 依据其文档，我们没有运行）。把 Anode 加入 Orca：[根据 Orca 文档整理的步骤](docs/CONNECTING-AGENTS.md#orca)（2026 年 12 月 21 日，我们没有试过）。

## 三条命令完成安装

**开始之前：** Anode 需要 x64 上的 Windows 10/11 专业版、企业版或教育版（不支持家庭版），并且需要一次管理员权限来运行 `anode setup`。在受管理的工作电脑上，阻止未签名程序或让远程桌面保持关闭的策略会让 Anode 无法运行；[查看 `anode setup` 具体改了什么](docs/SECURITY.md#what-anode-setup-changes)。

在 PowerShell 中运行第一行，然后为后两行打开一个**新的终端**：

```powershell
iwr -UseBasicParsing https://github.com/skulitom/Anode/releases/latest/download/install.ps1 -OutFile install.ps1; powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
anode setup | Out-Host       # 在新终端中运行：一次管理员提示，每台电脑只需一次
anode configure | Out-Host   # 在 PATH 上找到的 Claude Code 和/或 Codex CLI 中注册 Anode
```

`anode setup` 可能会重启远程桌面服务，从而断开所有连到这台电脑的远程桌面会话，所以请在这台电脑前直接运行。如果你只用 PIN 或 Windows Hello 登录 Windows，seat 需要你的 Windows 密码才能登录，而且以后再创建 seat 时 Windows 可能会再次要求输入：见[登录](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time)。

重启你的智能体会话，然后对它说：

> 用 Anode 在后台 seat 里打开记事本，输入 "Hello from Anode"，然后给我看一张截图。保持查看器隐藏，并且不要占用我的主桌面。

自定义安装位置和离线安装见[安装](#安装)，winget、Scoop 和 Claude Code 插件见[其他安装方式](#其他安装方式)。

**须知：** seat 是以你的用户身份运行的 Windows 子会话：这是桌面隔离，不是安全沙箱。按 **Ctrl+Alt+Shift+K** 可以停止它（如果另一个程序占用了这个快捷键，可以用查看器中的 **Stop seat** 按钮或 `anode kill`）。未签名的构建可能会触发 SmartScreen。没有遥测。

## 能用它做什么？

- **开发和测试应用：** 在后台桌面中运行构建和本地服务器、收集命令输出、检查原生控件、测试浏览器表单并截图。
- **给智能体一个桌面：** 41 个 MCP 工具，涵盖使用指导、截图、音频、鼠标/键盘输入、无障碍信息（accessibility）、UI 等待、显示设置更改、Android 模拟器、启动应用和可取消的命令作业。
- **查看或停止它：** `anode show` 打开查看器，`anode hide` 关闭查看器。**Ctrl+Alt+Shift+K** 或 `anode kill` 会注销 seat 并关闭其中的所有应用，未保存的工作也会丢失。
- **自动化游戏：** 可选的虚拟 Xbox 360 手柄支持，通过 ViGEmBus 实现，并用 HidHide 把手柄限制在 seat 内，这样你同时可以玩自己的游戏。
- **协调多个智能体：** 独占的桌面租约（lease），以及按智能体划分的命令作业。智能体共享一个 seat 并轮流使用；见[多个智能体](docs/MULTI-AGENT.md)。
- **收听和播放声音：** 在 Anode 启动时设置 `--audio` 后，智能体可以录下 seat 中播放的声音（例如浏览器或游戏），并播放 16 位 PCM WAV 短音频。这也会把 seat 的声音送到你的扬声器。见[音频](docs/AUDIO.md)。
- **测试其他显示设置：** 智能体可以在 seat 中的应用继续运行的同时，更改 seat 的分辨率和 Windows 缩放比例：从 640x480 到 8192x8192（包括纵向），缩放比例为 Windows 从 100% 到 500% 的各档。智能体完成后，Anode 会恢复启动时的显示设置，并报告 Windows 实际应用的设置。见[测试其他显示设置](docs/DISPLAYS.md)。
- **测试 Android 应用并使用网页控制台：** 智能体在 seat 中的模拟器上以只读方式启动你的 AVD，通过 adb 操作它们，在那里用独立的配置文件打开 Android Studio，并在一个由你登录的 seat 浏览器配置文件中打开 Google Play Console 等网页控制台（网站可能会要求你重新登录）。见 [Android 应用和网页控制台](docs/ANDROID.md)。

**实际使用：** [haltere](https://github.com/skulitom/haltere) 是作者的研究项目：用果蝇的连接组（connectome）在竞速模拟器中驾驶 FPV 无人机。它在 Anode 的 seat 中运行游戏、游戏画面采集和虚拟手柄。装了 HidHide 后，Anode 会把手柄限制在 seat 内（haltere 会检查 `anode gamepad state`），所以用户在主桌面上玩游戏时，飞行仍能继续。见 [haltere 的游戏设置](https://github.com/skulitom/haltere/blob/main/docs/liftoff_setup.md)。

seat 是一个 Windows *子会话*（child session）：由 Windows 内置的回环（loopback）远程桌面功能为你自己的账户创建的第二个会话。它有自己的指针和焦点；在你当前的会话中添加一台虚拟显示器则做不到这一点。seat 以你的 Windows 用户身份运行，共享你的文件、账户和网络。**这是桌面隔离，不是安全沙箱**。只有安装了 HidHide，虚拟手柄才会留在 seat 内。见[安全与隔离](docs/SECURITY.md)。

### 单独的 Windows 会话多了什么

当智能体要用的应用既没有可用的控件、也不接收窗口消息，或者智能体要做的某一步需要真正的焦点、按键或指针，而你又想同时继续工作时，你就需要一个单独的会话（或者另一台电脑、一台虚拟机）。否则，在你自己的会话中运行的工具可能就够了。下表依据各项目在所列版本的文档和工具说明，以及注明之处的代码（2026 年 11 月 29 日阅读）。Anode 是我们做的，其他工具我们都没有运行。Anode 这一行也依据它的文档；它的实测运行见本页顶部的链接。表中引号内的文字译自各项目的英文文档或代码。

<details>
<summary>表格：Anode、agent-desktop、Asctrl、dsh-windows-parallel-mcp 和 MXC，依据它们的文档和代码</summary>

| | 应用运行在哪里 | 没有可读控件的窗口（游戏、画布） | 需要真正焦点或指针的输入 | 截图 |
| --- | --- | --- | --- | --- |
| **Anode 0.11.5**（我们的） | 第二个 Windows 会话，以你的身份登录 | 截图、seat 的指针和按键（[限制](docs/DESKTOP-TOOLS.md#limits-to-expect)） | seat 有自己的指针、焦点和输入队列。不适用于 UAC 提示、安全登录界面或以提升权限运行的窗口（[输入失败时](docs/TROUBLESHOOTING.md#capture-works-but-focus-and-input-do-not)） | seat 的桌面，但不包括[独占全屏或受保护的视频](docs/TROUBLESHOOTING.md#the-game-shows-a-black-screen-in-the-viewer)；[查看器隐藏时截图也可能失败](docs/TROUBLESHOOTING.md#hidden-viewer-capture-fails) |
| [agent-desktop 1.3.1](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/platforms/windows.mdx) | 你的会话 | 它[“看不到不发布无障碍树的界面”](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/index.mdx)。使用 `--headed` 时，它的指针命令接受屏幕坐标。它启动的 Chromium 或 Electron 应用可以由 [agent-browser](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/guides/chromium-and-electron.mdx) 通过 DevTools 操作 | 对它能读取的控件进行点击、设值和滚动，不抢焦点，也不移动光标。指针命令、右键点击和逐键输入（`type`）需要 [`--headed`](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/guides/headed-mode.mdx)，它允许工具“获取焦点、移动真实光标，并合成按键和指针事件”。会夺走你前台窗口的 [`focus-window`](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/commands/app-window.mdx)，以及发给最前面窗口的按键（`press`），则不需要任何选项（flag） | 某个应用的窗口或某个显示器 |
| [Asctrl 0.3.0](https://github.com/yalosaws/Asctrl/blob/v0.3.0/README.md) | 你的会话，或者经由你自己托管的中继连接的另一台电脑 | OCR 和坐标：[“网页、游戏、画布和纯坐标会得到真实的鼠标点击”](https://github.com/yalosaws/Asctrl/blob/v0.3.0/src/console/mcp-server.ts#L367-L368)，并且会先把窗口提到前面 | 等你的鼠标和键盘静止一秒后，使用真实的鼠标和键盘（[据其代码](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/mod.rs#L342-L380)，默认最多等待 20 秒，之后放弃执行并如实说明）。如果只是点击一般程序里的控件，则改用 UI 自动化：“用户的指针保持不动”；[据其代码](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/pointer.rs#L88-L92)，除非你正在使用鼠标或键盘，或者智能体要求 `mode: direct`，否则该程序的窗口会被提到前面。在字段可以直接接收值的地方，设值不抢焦点；它自带浏览器中的页面、你自己的浏览器（装上它的扩展后）中的页面，以及它启动的 Electron 应用，都不需要鼠标 | 屏幕或单个窗口；截取窗口时可能会把该窗口提到前面（[据其代码](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/look.rs#L95-L118)） |
| [dsh-windows-parallel-mcp 0.8.2](https://github.com/drscrewdriver/dsh-windows-parallel-mcp/blob/v0.8.2/README.md) | 你的会话 | 在窗口接收窗口消息时使用窗口消息。否则会带着错误码拒绝（[“没有 OCR / Set-of-Marks / 像素回退”](https://github.com/drscrewdriver/dsh-windows-parallel-mcp/blob/v0.8.2/README.md#what-it-does-not-do)），除非你允许向它键入（见下一列） | 窗口消息不抢焦点，但被遮挡的点会被拒绝。UI 自动化可能会获取焦点，但只是“一次短暂的、会自动还原的焦点闪动”。只有在一种需要主动开启的模式下才注入按键，该模式会借用你的焦点和指针，并且默认在你过去 3 秒内碰过鼠标或键盘时拒绝执行。从不注入鼠标点击 | 你屏幕上某个窗口所在的矩形区域，或在要求时截取整个屏幕 |
| [MXC 1.1.0 的会话容器](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/state-aware-rust.md)（微软） | 一个以全新 Windows 账户运行的单独会话；从你的会话“无法访问，也看不到”它的窗口 | 其中的程序可以打开窗口（“窗口创建、GDI 和该会话自己的剪贴板都能工作”；它的[一次性运行器](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/oneshot.md)把图形界面应用列为不支持）。它的文档没有描述读取或点击这些窗口的工具 | “只有输入注入被阻止”：`SendInput` 返回 `ERROR_ACCESS_DENIED` | 它的文档没有描述 |

</details>

**什么时候其他工具更合适**。agent-desktop、Asctrl 和 dsh-windows-parallel-mcp 作用于你已经打开的窗口，不需要第二个 Windows 会话，也没有写明对 Windows 版本的限制。agent-desktop 还能在 ARM64、macOS 和 Linux 上运行；按照它的文档，智能体可以在 macOS 虚拟机（在 Apple Silicon Mac 上）、Linux 容器或托管的 Linux microVM 中拥有自己的桌面，但其中没有一个是 Windows 桌面（[“Linux 和 Windows 没有本地提供程序”](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/sandboxes/index.mdx)）。Asctrl 可以操作另一台电脑。MXC 是给命令用的沙箱，而不是 computer use 工具：它的会话容器以全新的 Windows 账户运行，而 Anode 的 seat 以你的身份运行，不是安全沙箱。MXC 的[操作系统支持页面](https://github.com/microsoft/mxc/blob/v1.1.0/docs/backends/process-container/os-version-support.md)列出会话隔离从以下内部版本（build）起可用：26100.9550（Windows 11 24H2）、26200.9550（25H2）、26300.9550（26H2）和 28000.3086（26H1），即 2026 年 9 月 22 日的预览更新；[后来的一个页面](https://github.com/microsoft/mxc/blob/df29980a3202f0c4c14cc75c0e188b5965d284fd/docs/backends/isolation-session/availability.md)说 Windows 仍可能不开启它。Anode 不能在 Windows 家庭版上运行，而且智能体要在一个 seat 中轮流工作；BgDesk 使用同一类会话，并允许多个智能体同时工作（[何时用哪个](docs/COMPARISON.md)）。

## 安装

**要求：** Windows 10/11 **专业版、企业版或教育版**，或者带远程桌面主机的 Windows Server。发布版本面向 **x64**；ARM64 未经验证。**不支持 Windows 家庭版**。发布版本自带 .NET，你不需要安装 SDK 或运行时。ViGEmBus 是可选的。

在普通的 PowerShell 终端中运行：

```powershell
Invoke-WebRequest -UseBasicParsing https://github.com/skulitom/Anode/releases/latest/download/install.ps1 -OutFile install.ps1
# 运行之前，你可以先检查 install.ps1 的内容。
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

安装程序会校验发布压缩包的 SHA-256 校验和，安装到 `%LOCALAPPDATA%\Programs\Anode`，把这个文件夹加入你的用户 PATH，并把 **Anode** 加入开始菜单（从那里打开它会显示查看器）和“已安装的应用”（可以在那里卸载它）。之后请**打开一个新的终端**。机器设置和智能体注册是下面单独的步骤。

想用便携版？[下载 ZIP](https://github.com/skulitom/Anode/releases/latest/download/anode-windows-x64.zip)，解压整个文件夹，然后用 `.\anode.exe` 代替 `anode`。目前的构建都未签名，Windows 可能会显示 SmartScreen 警告。[自定义位置、离线安装、更新和卸载 →](docs/INSTALL.md)

### 其他安装方式

下面四种方式仍然都需要运行一次下文的 `anode setup`；插件用户无需为 Claude Code 运行 `anode configure`。

- **winget：** `winget install skulitom.Anode`。运行 `winget upgrade skulitom.Anode` 之前，先运行 `anode quit` 并关闭正在使用 Anode 的 MCP 客户端。
- **Scoop：** `scoop bucket add anode https://github.com/skulitom/Anode`，然后 `scoop install anode/anode`。运行 `scoop update anode` 之前，先运行 `anode quit` 并关闭正在使用 Anode 的 MCP 客户端。
- **Claude Code 插件：** 先让 `anode` 出现在你的 PATH 上（用上面的安装程序、winget 或 Scoop），然后在 Claude Code 中运行 `/plugin marketplace add skulitom/Anode`，再运行 `/plugin install anode@anode`。它会注册 MCP 服务器和 `anode-desktop` 技能（skill），但不会安装 `anode.exe`。插件和 `anode configure claude` 二选一，不要都用；见 [Claude Code](docs/CONNECTING-AGENTS.md#1-claude-code)。
- **只装技能，供任何读取 Agent Skills 的智能体使用：** `npx skills add skulitom/Anode` 会把 `anode-desktop` 技能加入一个项目。2026 年 11 月 16 日用 skills 1.8.1 检查过，命令为 `npx skills add skulitom/Anode --skill anode-desktop --agent claude-code -y`：它在项目文件夹中写入了 `.claude/skills/anode-desktop` 和一个 `skills-lock.json`。这个技能会告诉智能体 Anode 何时适用，以及如何在你同意后用固定版本、经过哈希校验的命令安装它。它不会安装 `anode.exe`，也不会注册 MCP 服务器。`anode configure` 本身就会为 Claude Code 和 Codex 安装同一个技能，所以这一条是给其他智能体用的，或者用于在某个项目内保留一份副本。

## 设置和连接

```powershell
anode doctor | Out-Host           # 报告前置条件；不做任何更改
anode setup | Out-Host            # 一次管理员提示，每台电脑只需一次
anode configure | Out-Host        # 检测已安装的 Codex / Claude Code CLI
```

`setup` 会启用远程桌面和子会话。它不添加防火墙规则，但可能会重启远程桌面服务，并断开现有的 RDP 会话。[查看具体改动](docs/SECURITY.md#what-anode-setup-changes)。

`configure` 会备份客户端设置，按绝对路径注册 Anode，设置 420 秒的工具超时，并安装能被智能体自动发现的 `anode-desktop` 技能。用 `anode configure codex` 或 `anode configure claude` 只选择一个客户端，或加上 `--no-skill` 只做 MCP 注册。装了 Claude Code 插件？它已经在 Claude Code 中注册了 Anode 和技能，所以请跳过 `anode configure`，或者运行 `anode configure codex` 只添加 Codex。**重启你的智能体会话**来加载工具。Claude Desktop：[把 Anode 加入它的配置](docs/CONNECTING-AGENTS.md#claude-desktop)。VS Code、Cursor 和其他客户端：[连接智能体](docs/CONNECTING-AGENTS.md#3-any-other-mcp-client)。

## 试用

启动并检查后台 seat：

```powershell
anode start --hidden | Out-Host
anode capabilities | Out-Host
```

如果 Windows Hello/PIN 登录导致无法自动登录，请从 Anode 的托盘图标（或查看器的标题栏）选择 **Sign in…**（登录）来调出 Windows 凭据对话框。启动 Anode 时，也可以用 `anode start --sign-in`。见[登录问题排查](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time)。

然后对你的智能体说：

> 用 Anode 在后台 seat 里打开记事本，输入 "Hello from Anode"，然后给我看一张截图。保持查看器隐藏，并且不要占用我的主桌面。

或者通过 CLI 操作：

```powershell
$env:ANODE_AGENT_ID = 'my-cli-task'
$lease = anode lease acquire | Out-String | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw 'Desktop acquisition failed.' }
$env:ANODE_LEASE_TOKEN = $lease.leaseToken
anode exec --cwd C:\project --wait 1000 -- dotnet build | Out-Host
anode windows | Out-Host
anode shot seat.png | Out-Host
anode lease release | Out-Host
```

PowerShell 用户：通过管道传给 `Out-Host`（或 `Out-String`）会让 PowerShell 等待 `anode` 这个图形界面（GUI）可执行文件，并显示它的输出。脚本应在每条命令之后检查 `$LASTEXITCODE`。

## 写给智能体

做原生 Windows 图形界面自动化，或者做有头的应用/浏览器测试、又要让用户的主桌面保持可用时，优先使用 Anode；其他情况使用直接 API、文件工具和无头测试。调用 `anode_guide` 或运行 `anode guide --json` 获取指导（无需事先设置）。`seat_status` 从不启动任何东西。做桌面工作之前，用 `action: "acquire"` 调用 `seat_lease`；必要时它会启动一个隐藏的 seat，并在另一个智能体工作时排队等待。每个桌面操作都会保持租约，所以只有在暂停超过 120 秒时才需要续约，完成后请释放。MCP 提示词（prompt）`desktop_test` 会带你走完整个流程：在 `anode configure` 之后，在 Claude Code 中输入 `/mcp__anode__desktop_test`；如果用的是插件，输入 `/` 并搜索 `desktop_test`。见[智能体指南](docs/FOR-AGENTS.md)、[便携技能](skills/anode-desktop/SKILL.md)和 [llms.txt 文档索引](llms.txt)。

## 工作原理

```mermaid
flowchart LR
  subgraph yours["你的会话：你的鼠标、键盘和应用"]
    agent["Claude Code / Codex / 任意 MCP 客户端"] -- "MCP (stdio)" --> mcp["anode mcp"]
    mcp -- "命名管道" --> daemon["Anode 守护进程<br/>查看器 + 停止按钮"]
  end
  subgraph seat["seat：一个后台 Windows 子会话"]
    host["seat 宿主进程<br/>截图、输入、UI 自动化、命令作业"] --> apps["应用、浏览器、构建、游戏"]
  end
  daemon -- "命名管道" --> host
```

## 文档

| 我想要… | 从这里开始 |
| --- | --- |
| 安装、更新或卸载 | [安装指南](docs/INSTALL.md) |
| 连接 Codex、Claude Code、Claude Desktop、VS Code 或 Cursor | [连接智能体](docs/CONNECTING-AGENTS.md) |
| 在多个智能体之间共享桌面 | [多个智能体会话共用一个 seat](docs/SHARING-A-SEAT.zh-CN.md)：排队等待、什么会结束租约、什么会让下一个会话长时间等待、把截图保存为文件、最小显示尺寸；完整规则见[多个智能体和租约](docs/MULTI-AGENT.md) |
| 帮助智能体发现并选择 Anode | [智能体指南](docs/FOR-AGENTS.md) |
| 判断 Anode 是否合适，还是另一个工具更合适 | [何时用哪个](docs/COMPARISON.md)：Windows-MCP、Cua Driver、Slipwing、Sidehand、Desktop Commander、Windows 365 for Agents |
| 在 Windows-MCP 点击时继续使用你的电脑 | [在 seat 中运行 Windows-MCP](docs/WINDOWS-MCP.md)：智能体的点击和键入都留在 seat 里，控制闸门应该不会触发（在无人使用电脑时测得） |
| 跟着一个完整示例做 | [用 Claude Code 测试桌面应用](docs/GUIDE-DESKTOP-APP.md)、[填写网页表单](docs/GUIDE-WEB-FORM.md)、[检查 Android 应用](docs/GUIDE-ANDROID.md) |
| 运行应用、控制查看器或使用手柄 | [使用指南](docs/USAGE.md) |
| 查找某个 CLI 命令或选项 | [命令参考](docs/USAGE.md#command-reference) |
| 测试原生应用和浏览器 | [开发和测试](docs/DEVELOPMENT-TESTING.md) |
| 在其他分辨率和缩放比例下测试应用 | [测试其他显示设置](docs/DISPLAYS.md) |
| 测试 Android 应用，或以你的身份使用网页控制台 | [Android 应用和网页控制台](docs/ANDROID.md) |
| 查看完整示例 | [Claude Code + Steam](https://github.com/skulitom/Anode/blob/main/examples/claude-code/README.md)、[开发测试使用的有头 Playwright 测试夹具](https://github.com/skulitom/Anode/blob/main/examples/development/browser-check.cjs) |
| 检查窗口和可通过无障碍接口读取的控件 | [桌面工具](docs/DESKTOP-TOOLS.md) |
| 了解权限和隔离 | [安全](docs/SECURITY.md) |
| 了解 Anode 会处理哪些数据 | [隐私](docs/PRIVACY.md) |
| 诊断启动、登录或截图问题 | [问题排查](docs/TROUBLESHOOTING.md) |
| 集成一个客户端 | [MCP 和命名管道协议](docs/PROTOCOL.md) |
| 了解实现 | [架构](docs/ARCHITECTURE.md) |
| 以所有者身份发布目录网站上的收录信息 | [发布指南](docs/PUBLISHING.md) |

## 需要了解的限制

- 每台电脑同一时间只有一个 seat：智能体和 CLI 客户端共享它并轮流使用。
- 不适用于 Windows 家庭版或 macOS，也不适用于需要安全沙箱的情况：[何时用哪个](docs/COMPARISON.md)说明了该改用什么。
- 文件、账户、网络端口和单实例应用都是共享的。Steam 游戏在 seat 中运行时，使用的是你桌面上的 Steam 客户端（它仍留在你的桌面上），没有游戏内覆盖界面（overlay），也没有 Steam 输入（Steam Input）；其他单实例应用可能已经属于你的主会话。做浏览器测试时，请使用单独的浏览器配置文件。seat 是第二次登录，所以你桌面上的一些应用会对此作出反应：TeamViewer 会退出登录，直到 seat 停止；Raycast 会自行关闭（[已知情况](docs/TROUBLESHOOTING.md#starting-a-seat-signs-an-app-out-or-closes-it-on-your-desktop)）。
- 截图和输入取决于 Windows 和具体应用。用 `anode capabilities` 检查；seat 已连接本身并不能证明截图或输入可用。
- 受保护的视频和独占全屏可能无法截取。如果没有安装 [HidHide](https://github.com/nefarius/HidHide/releases)，虚拟手柄的输入也会传到你主桌面上的游戏。

## 隐私政策

Anode 不会向它的维护者发送任何东西：运行时没有遥测、更新检查或远程端点。截图和界面文字只会发给请求它们的 MCP 客户端或 CLI，而该客户端可能会把它们发送给它的模型提供商。请阅读[隐私政策](docs/PRIVACY.md)。

## 构建和贡献

安装 **.NET 10 SDK**，然后运行：

```powershell
git clone https://github.com/skulitom/Anode.git
cd Anode
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1 -QuickTest -Package
```

可执行文件和文档位于 `dist`；可下载的打包文件和校验和位于 `artifacts\release`。快速检查不需要 seat，也不会发送任何桌面输入。[贡献和发布流程](CONTRIBUTING.md)。

发现问题？[报告 bug](https://github.com/skulitom/Anode/issues/new?template=bug_report.yml) 或[提出改进建议](https://github.com/skulitom/Anode/issues/new?template=feature_request.yml)。

## 许可

Anode 是采用 [MIT 许可证](LICENSE)的自由软件，并且会一直如此。每个发布版本以及本仓库中的所有代码，任何人都可以免费使用、修改和分发，包括在公司内部。

**在工作中使用 Anode？** 可选的 **Anode 商业许可证**（Anode Business licence）价格为每位开发者每年 50 英镑（[在 Gumroad 上购买](https://skulitom.gumroad.com/l/anode-business)）。它不会解锁任何功能，也不会改变 MIT 条款：你使用 Anode 时永远不需要它。它为你提供：

- 一份许可记录（条款、注明授权人数的收据）和一张发票，用于采购和合规；
- 优先处理：许可证确认后，标题以 `[business]` 开头的 issue 会被优先查看；你可以通过电子邮件私下完成确认（尽力而为，没有服务等级承诺；条款中说明了具体做法）。

如果愿意，可以先阅读[商业许可证条款](docs/BUSINESS-LICENCE.md)。欢迎以 [issue](https://github.com/skulitom/Anode/issues/new) 的形式提出许可方面的问题：请在标题中写上 "licensing"。issue 是公开的，所以永远不要在里面贴出你的许可证密钥或任何私人信息。

## 姊妹工具

Anode 是同一作者开发的五个免费、采用 MIT 许可证的智能体工具之一。每个都作为 MCP 服务器在本地运行：

- [Pixelbolt](https://github.com/skulitom/Pixelbolt)：用可编辑的 JSON 配方制作像素画和精灵动画，导出为精灵表、纹理图集、动画 PNG 和 GIF。
- [Cutbolt](https://github.com/skulitom/Cutbolt)：一个视频剪辑引擎，提供精确的时间线、字幕和渲染。
- [Inkbolt](https://github.com/skulitom/Inkbolt)：用于图表和插画的矢量与位图编辑，支持 SVG 导入，以及 SVG 和 PDF 导出。
- [Nestbolt](https://github.com/skulitom/Nestbolt)：为激光、CNC、等离子和水刀切割，把零件二维排样到板材上，也可以[在浏览器中使用](https://skulitom.github.io/Nestbolt/)。

## 致谢和许可证

基于有官方文档的 Windows [子会话](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions)、[远程桌面 ActiveX 控件](https://learn.microsoft.com/en-us/windows/win32/termserv/remote-desktop-activex-control)和[任务计划程序](https://learn.microsoft.com/en-us/windows/win32/api/taskschd/nf-taskschd-iregisteredtask-runex)构建。可选的手柄支持使用 [ViGEmBus](https://github.com/nefarius/ViGEmBus)，[HidHide](https://github.com/nefarius/HidHide) 让虚拟手柄留在 seat 内。相关项目：[Cathode](https://github.com/skulitom/CathodeDisplay)、[LibreAutomate](https://github.com/qgindi/LibreAutomate) 和 [BetterGI](https://github.com/babalae/better-genshin-impact)。

[MIT 许可证](LICENSE)。
