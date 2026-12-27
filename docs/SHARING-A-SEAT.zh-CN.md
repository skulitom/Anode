# 多个智能体会话共用一个 seat

[English](SHARING-A-SEAT.md) · 简体中文

> 本文完整译自 2026 年 12 月 7 日的英文版。两者如有出入，以[英文版](SHARING-A-SEAT.md)为准。文中链接的其他文档均为英文。

同一台电脑上的多个智能体会话、测试脚本（harness）和终端都可以使用 Anode，但它们共用**一个 seat**（Anode 在后台运行的单独 Windows 桌面）。seat 是一个 Windows 子会话（child session），而按照 [Microsoft 的文档](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions)，一个系统在任何时候只能有一个处于活动且已连接状态的子会话，所以 Anode 不会启动第二个。要同时运行两个桌面，需要另一台电脑或虚拟机。

这些会话通过桌面租约（lease）轮流使用 seat，而租约机制自带先到先得的队列，所以你不需要自己再实现一个队列。首先要记住一条规则：**一个智能体 ID 就是一个智能体**。使用同一个 ID 的多个会话（或多次运行）共用一个租约，不会轮流，所以要给每一个分配自己的 ID。通过 MCP 使用时，不要设置 `ANODE_AGENT_ID`，Anode 会为每个会话生成一个 ID；除非你希望重启后的会话接着使用原来的租约，这时再设置它，并给每个独立的智能体一个不同的值（[连接智能体](CONNECTING-AGENTS.md)）。`anode configure` 写入的服务器配置中的值，由这个客户端的所有会话共用。

本页讲的是基于 Anode 开发的人问过的几件事：排队等待、什么会结束租约、什么会让下一个会话长时间等待、把截图保存为文件，以及 seat 的分辨率最小能设到多少。租约的完整规则见[多个智能体](MULTI-AGENT.md)。

## 排队等待

开始之前先申请桌面，并说明你愿意等多久：

```json
{"action": "acquire", "waitSeconds": 120}
```

这是通过 MCP 发出的 `seat_lease` 调用。在终端里设置好 `ANODE_AGENT_ID` 后，`anode lease acquire --wait 120` 的作用相同，并会输出后续命令需要的 `leaseToken`。

- **一次调用最多等待 `waitSeconds` 秒**，范围是 0 到 300 秒。通过 MCP 调用时默认 30 秒。命令行工具默认 0 秒，所以不加 `--wait` 时，如果桌面正忙，命令会立即输出原因并以退出码 1 结束；通过 MCP 调用时，等到最后仍没拿到桌面，会返回 `seat_busy`。
- **队列先到先得**。只要还有智能体在等，桌面就只会交给排在队首的智能体。
- **只要你一直在申请，排队位置就会保留**。等待期间，MCP 服务器和命令行工具大约每秒重新申请一次。智能体最后一次申请 5 秒后，它的位置就会被移除，所以放弃等待或已经离开的智能体永远不会拿到桌面。能保住位置的最后一次申请发生在调用返回前约 1 秒，所以要等待超过 300 秒，就要在每次调用返回后约 4 秒内再次申请。脚本可以做到这一点；但如果智能体的下一次工具调用晚于这个时间，它就会重新排到队尾。
- **不等待就不会进入队列**。另一个智能体占用桌面时，通过 MCP 以 `waitSeconds: 0` 调用的 acquire 和 MCP 桌面操作工具都会立即以 `seat_busy` 失败（命令行工具则输出原因并以退出码 1 结束），队列保持不变。通过 MCP 使用时，只有在没有人持有桌面、也没有其他人在等时，桌面操作工具才会替你取得桌面。命令行工具从不自行取得租约：请先运行 `anode lease acquire`。
- **你的 MCP 客户端也必须等这么久**。`anode configure` 会给 Claude Code 和 Codex 设置 420 秒的工具超时；Codex 自己的默认超时是 60 秒（[连接智能体](CONNECTING-AGENTS.md)）。让 `waitSeconds` 小于客户端的超时：如果客户端不再等待某次调用、却没有取消它，桌面仍可能交给这次已经没人等待结果的调用，并被它白白占用最多 `ttlSeconds` 秒。
- **谁都能看到谁在占用桌面**。`seat_lease {"action":"status"}`、`seat_status` 和 `anode status` 会显示持有者和剩余时间，而且不会启动 seat 或任何程序。上面这两个 MCP 工具和 `anode status --json` 还会列出等待者；不加 `--json` 的 `anode status` 只给出等待者的数量。设置了智能体 ID 后，`anode lease status` 也能显示持有者、剩余时间和等待者列表。通过 MCP 使用时，如果有其他智能体在等，持有者的桌面操作结果也会注明这一点；通过命令行持有租约时，只有查询状态才能看到这一点。

## 什么会结束租约

租约在持有者最后一次桌面操作结束后持续 `ttlSeconds` 秒（10 到 600；默认 120）。桌面操作包括输入、截图、查看窗口或控件、启动或关闭程序、启动命令作业、更改显示设置等。仍在执行的桌面操作会保住租约，即使超过这个时间。启动命令作业算桌面操作，但作业本身不算：读取它的输出不算，作业一直在运行也不会保住租约，所以等待作业时请续期（renew）。查询状态和进程列表也不算。其他会结束租约的情况，取决于智能体有没有持久身份：

| | 通过 MCP，未设置 `ANODE_AGENT_ID`（Anode 为会话生成 ID） | 持久 ID：通过 MCP 且设置了 `ANODE_AGENT_ID`，以及所有命令行客户端 |
| --- | --- | --- |
| 释放（`seat_lease` 的 `release`、`anode lease release`） | 结束 | 结束 |
| 经过 `ttlSeconds` 秒没有桌面操作 | 结束 | 结束 |
| MCP 服务器与客户端的连接关闭（客户端结束会话或退出） | 结束 | 保留，以便重启后的会话接着使用 |
| MCP 服务器的进程被强制结束 | 在进程消失、且已被接受的操作完成后结束 | 保留 |
| 一条命令行命令结束，或它的连接关闭 | （不是命令行客户端） | 保留 |
| seat 停止（`seat_stop`、`anode kill`、托盘中的“Stop”），或 Anode 退出（除非启动 Anode 时用了 `--keep`） | 结束 | 结束 |

`ANODE_AGENT_ID` 为空白时视同未设置。此外，以 `anode --agent ID mcp` 启动的 MCP 服务器也有持久身份。Anode 生成的 ID 不会被任何重启后的会话沿用，所以会话一结束，这个租约就随之结束。命令行客户端必须提供智能体 ID，所以命令行的租约只会因为释放、到期或 seat 停止而结束；如果启动 Anode 时没有用 `--keep`，Anode 退出也会让 seat 停止。

租约结束时，Anode 会在桌面交给下一个智能体之前完成清理：窗口引用和控件引用都会失效，按住的键和按钮被松开，音频播放停止，虚拟手柄被拔出（[详情](MULTI-AGENT.md#disconnects-timeouts-and-cleanup)）。如果停止音频或拔出手柄失败，桌面会继续记在原持有者名下，直到清理成功；在此期间，所有租约请求和桌面请求都会失败并返回这个错误，正在排队的等待会立即结束而不会保住位置，Anode 的日志中会记录“lease cleanup failed; desktop transfer remains blocked”。改过的显示设置会在后台恢复为 seat 启动时的显示设置，下一个智能体的第一个操作会等待恢复完成（如果这个操作的时限先到，它会以 `display_restoring` 失败）。如果恢复失败，只会记入日志，下一个智能体拿到的仍是改过的显示设置（`seat_status` 会同时显示 `seat.screen` 和 `startupDisplay`）。智能体启动的应用、窗口、命令作业和模拟器都会继续运行：释放之前请关掉你自己的。

## 什么会让下一个会话长时间等待

下面逐步分析一个例子，它来自一个游戏试玩测试（playtest）脚本，这个脚本每个会话运行一个测试：

1. 每次运行都把 `ANODE_AGENT_ID` 设成一个新的随机值。Anode 会把任何 `ANODE_AGENT_ID` 都当作持久身份，所以 Anode 不会监视这个会话的进程，会话结束时也不会释放租约。
2. 申请租约时指定了 `ttlSeconds: 600`。
3. 取得租约之后的某一步失败时，脚本关闭了会话，却没有释放租约。

于是租约在最后一次操作之后又保留了 10 分钟。下一次运行等了 180 秒就放弃了，测试根本没有运行。Anode 并没有卡住，这正是持久身份下租约的预期行为。

怎样避免：

- **不需要在重启后接着使用租约的 MCP 会话，不要设置 `ANODE_AGENT_ID`**。这样 Anode 会为会话生成一个 ID（`seat_status` 会显示它），在会话结束时释放租约，并在服务器进程被强制结束时结束租约。每次运行都换一个新的随机 `ANODE_AGENT_ID` 没有任何好处，反而会让“会话结束时释放租约”和“进程被强制结束时结束租约”这两项都失效。
- **使用持久 ID 时，在 `finally` 块中释放租约**，这样即使某一步失败，桌面也会被交出去。如果测试脚本本身就是 MCP 客户端，应在关闭会话之前调用 `seat_lease` 并传入 `{"action":"release"}`。如果脚本运行的是 `claude -p` 或 `codex exec` 这样的智能体命令行工具，只要这次运行仍持有租约，就可以在 shell 中用这次运行的 ID 释放：先像下文从 MCP 会话保存截图的示例那样，运行 `anode lease status` 检查；如果持有者正是这次运行，`anode lease acquire` 会返回它的令牌（token），供 `anode lease release` 使用。
- **用命令行工具的脚本总是有一个 ID：如果可能同时运行多份，就给每次运行一个自己的 ID**，就像下面的 `ui-tests-$PID`（每次运行使用一个单独的 PowerShell 进程），并在 `finally` 中释放。两次运行用同一个 ID，就是同一个智能体，不会轮流。
- **把 `ttlSeconds` 设得短一些**，例如默认的 120 秒，这样一个没有释放就意外结束的会话，最多只会占用桌面几分钟。
- **用完就释放**，即使还没有人在等。

在用 PowerShell 编写的测试脚本中：

```powershell
New-Item -ItemType Directory -Force evidence | Out-Null
$env:ANODE_AGENT_ID = "ui-tests-$PID"
$lease = anode lease acquire --ttl 120 --wait 300 | Out-String | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw 'No desktop lease.' }
$env:ANODE_LEASE_TOKEN = $lease.leaseToken
try {
    anode run notepad.exe | Out-Host
    anode shot evidence\notepad.png | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Screenshot failed.' }
} finally {
    anode lease release --cancel-jobs | Out-Host
    Remove-Item Env:ANODE_LEASE_TOKEN
}
```

`--cancel-jobs` 还会取消以这个智能体 ID 启动的命令作业（`anode exec`、`seat_exec`）；不加它，这些作业会继续运行。

## 把截图保存为文件

如果需要把截图存成文件（例如留作测试记录），请给 `seat_screenshot` 传入 `saveAs`（一个新的文件名）：从 Anode 0.11.6 起（见[更新日志](../CHANGELOG.md)），图片还会保存到 Anode 的 `screenshots` 文件夹，结果中会给出文件路径和 SHA-256。在 0.11.5 及更早版本中，`seat_screenshot` 不写入任何文件。命令行工具在所有版本中都可以保存截图：

- `anode shot [file] [--width N] [--jpeg]` 截取 seat 的屏幕并保存为文件，然后输出文件路径和图片尺寸。不加 `--width` 时是 seat 的完整尺寸。不给文件名时，它会在当前文件夹写入 `anode-<date>-<time>.png`（加 `--jpeg` 时为 `.jpg`）。
- `anode display <width>x<height> --shot <file>` 更改显示设置，并保存更改后完整尺寸的截图。如果截图失败，显示设置的更改仍然有效，命令也仍以退出码 0 结束，所以请检查文件是否存在。
- 两者都和其他桌面命令一样需要租约，而且都不会创建文件夹：文件所在的文件夹必须已经存在。Anode 不会输出哈希值；`Get-FileHash <file>` 可以给出文件的 SHA-256。

**从 MCP 会话中保存**。shell 命令可以用 MCP 会话的智能体 ID，在这个会话自己的租约下保存文件：`seat_status` 结果中的 `agentId` 就是这个 ID。只要会话持有租约，用这个 ID 运行 `anode lease acquire` 就会返回会话的令牌，而不会延长租约：

```powershell
$id = '<the agentId that seat_status returned>'
$state = anode --agent $id lease status | Out-String | ConvertFrom-Json
if ($state.ownerAgentId -ne $id) { throw 'This session does not hold the desktop.' }
$lease = anode --agent $id lease acquire | Out-String | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw 'No lease token.' }
New-Item -ItemType Directory -Force evidence | Out-Null
anode --agent $id --lease $lease.leaseToken shot evidence\step-3.png | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Screenshot failed.' }
Get-FileHash evidence\step-3.png -Algorithm SHA256
```

shell 和会话是同一个智能体，而不是第二个。释放租约的事留给会话来做：从 shell 释放，会话的租约也就结束了。shell 用这个 ID 运行 `anode lease acquire` 之后，有一点会改变：在会话下一次申请（acquire）或续期之前，即使 MCP 服务器的进程被强制结束，Anode 也不再结束这个租约（关闭会话仍会释放它）。也不要为了从 shell 保存文件，而在客户端设置中给 Anode 配置一个共用的 `ANODE_AGENT_ID`：`anode configure` 写入的 Anode 服务器配置由这个客户端的所有会话共用，这样它们会全都变成同一个智能体。

## seat 的最小显示尺寸

`seat_display`（命令行：`anode display`）的宽度必须是 640 到 8192 之间的偶数，高度为 480 到 8192，单位都是像素，所以 seat 的最小显示尺寸是 640x480。物理像素为 360x640 的手机尺寸显示无法设置。640x480 这个下限是 Anode 自己定的，为的是让 Windows 自身的界面仍然放得下；远程桌面的显示控制通道每边最小可以到 200 像素。

网页，以及不感知 DPI 的应用，实际用来布局的都是有效尺寸，即物理尺寸除以缩放比例。如果 Windows 应用了你要求的缩放比例，纵向显示加上较高的缩放比例就能得到手机形状的有效尺寸：720x1280、缩放 200%，或 1080x1920、缩放 300%，有效尺寸都是 360x640。Anode 没有测试过这两种组合。结果中的 `effectiveWidth` 和 `effectiveHeight` 会显示 Windows 实际应用的有效尺寸。如果缩放后可用的空间太小，Windows 可能会拒绝这个缩放比例；这时调用会失败（通过 MCP 时返回 `display_not_applied`；命令行工具输出原因并以退出码 1 结束），其结果会说明 seat 现在的显示设置（[测试其他显示设置](DISPLAYS.md)）。

显示设置的更改会一直保持到你的租约结束。租约被释放或到期时，Anode 会在下一个智能体的第一个操作之前，把 seat 恢复为启动时的显示设置（恢复失败时除外，见上文的清理部分），所以每次取得租约后都要重新设置你的分辨率。启动时的显示设置是 seat 启动时的分辨率和缩放比例：默认 1280x720、100%，除非启动 Anode 的那条命令指定了别的值（`anode start --width N --height N --scale N`；如果 Anode 已经在运行，这些选项不起作用）。

## 另见

- [多个智能体](MULTI-AGENT.md)：租约的完整规则、协议字段和作业清理。
- [连接智能体](CONNECTING-AGENTS.md)：客户端设置、工具超时和 `ANODE_AGENT_ID`。
- [测试其他显示设置](DISPLAYS.md)：分辨率、缩放比例，以及 Windows 实际应用了什么。
