# <img src="assets/anode.svg" width="36" height="36" alt=""> Anode — Claude Code와 Codex를 위한 Windows 백그라운드 computer use

[English](https://github.com/skulitom/Anode/blob/main/README.md) · [简体中文](https://github.com/skulitom/Anode/blob/main/README.zh-CN.md) · [日本語](https://github.com/skulitom/Anode/blob/main/README.ja.md) · 한국어 · [Español](https://github.com/skulitom/Anode/blob/main/README.es.md) · [Português (Brasil)](https://github.com/skulitom/Anode/blob/main/README.pt-BR.md)

> 이 문서는 영어 README의 전체 번역본이며, 2026년 12월 22일자 영어판을 기준으로 합니다. 내용이 서로 다르면 [영어 README](https://github.com/skulitom/Anode/blob/main/README.md)가 우선합니다. 링크된 문서와 비교 페이지는 영어로 되어 있습니다.

**Windows 데스크톱을 조작하는 computer use 에이전트는 마우스와 키보드를 차지해 버릴 수 있습니다. Anode는 에이전트에게 전용 데스크톱을 줍니다.** Anode는 백그라운드 computer use(AI 에이전트가 PC 화면을 조작하는 것), 격리된 GUI 테스트, UI 자동화를 위한 Windows용 MCP 서버이자 명령줄 도구(CLI)입니다. Claude Code, Codex 또는 다른 로컬(stdio) MCP 클라이언트는 자체 화면, 포인터, 키보드 포커스를 갖춘 별도의 대화형 Windows 세션을 받습니다. 이 세션을 *seat*라고 부릅니다. seat가 보이는지는 Anode 자체가 시작될 때 정해집니다. 에이전트가 MCP를 통해 Anode를 시작하거나 사용자가 `anode start --hidden`으로 시작하면 seat는 숨겨집니다. `anode start` 또는 `anode up`으로 시작하면 뷰어가 열립니다. 나중에 `anode show`로 뷰어를 열 수도 있습니다. 에이전트는 seat 안에서 Anode의 도구로 네이티브 앱과 창이 보이는(headed) 브라우저를 조작하고 스크린샷을 찍으며, 그동안 사용자는 자신의 세션에서 계속 작업할 수 있습니다. Anode는 Claude나 Codex에 내장된 computer use를 바꾸지 않습니다. 에이전트는 그 대신 Anode의 MCP 도구로 작업합니다.

**에이전트가 숨겨진 seat에서 작업하는 동안 화면에 캡처 테두리가 나타나지 않고, 사용 중인 앱은 키보드 포커스를 유지하며, 마우스도 그대로 사용자의 것입니다.** 에이전트의 클릭, 키 입력, 스크린샷은 모두 seat 안에서 이루어집니다.

**먼저 알아 둘 제한:** x64의 Windows 10/11 Pro, Enterprise, Education 또는 원격 데스크톱 호스트가 있는 Windows Server가 필요합니다. Windows Home, macOS, Linux에서는 작동하지 않습니다. seat는 사용자 본인으로 로그인된 두 번째 Windows 세션이며 사용자의 파일, 계정, 네트워크를 사용하므로 샌드박스가 아닙니다. seat는 PC 한 대에 한 번에 하나만 있고, 에이전트들이 번갈아 사용합니다. PIN이나 Windows Hello로만 Windows에 로그인한다면 seat에는 Windows 암호가 필요합니다. 암호는 Windows 대화 상자에 사용자가 직접 입력해야 하며, 에이전트가 대신할 수 없습니다. 또한 Windows는 다시 연결(Reconnect)할 때마다 암호를 다시 요구하고, 다른 seat를 만들 때에도 요구할 수 있습니다([로그인](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time)).

![Anode의 백그라운드 seat 안에서 에이전트가 계산기를 클릭하고 샘플 웹 앱에서 할 일 하나를 완료로 표시하는 모습](assets/demo.gif)

<sub>Anode 0.11.0으로 seat 안에서 녹화했으며, 실제 MCP 도구 호출입니다. 호출 사이의 대기 시간은 잘라 냈고, 0.4초가 걸린 아홉 번의 클릭은 네 배 느리게 보여 줍니다.</sub>

[![Release](https://img.shields.io/github/v/release/skulitom/Anode)](https://github.com/skulitom/Anode/releases/latest)
[![Windows build](https://github.com/skulitom/Anode/actions/workflows/build.yml/badge.svg)](https://github.com/skulitom/Anode/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

- **이런 분께 맞습니다:** 같은 PC를 계속 쓰면서 AI 에이전트에게 자신의 데스크톱 앱, 브라우저 페이지, Android 앱을 테스트하게 하거나 실제 Windows 프로그램에서 다른 작업을 맡기려는 Windows 개발자, 그리고 공유 백그라운드 데스크톱 하나를 번갈아 쓰는 여러 에이전트를 실행하는 분.
- **이럴 때 쓰세요:** 에이전트가 네이티브 앱이나 창이 보이는 브라우저에서 클릭하고, 입력하고, 컨트롤을 읽고, 스크린샷을 찍어야 하는데 사용자의 마우스, 키보드, 화면을 차지해서는 안 될 때.
- **이럴 때는 쓰지 마세요:** Windows Home이나 macOS를 쓰거나, 보안 샌드박스가 필요하거나(seat는 사용자 계정으로 실행되며 사용자의 파일과 네트워크를 씁니다), 데스크톱이 전혀 필요 없는 작업일 때. 마지막 경우에는 API, 셸 또는 헤드리스 브라우저 테스트가 더 간단합니다. [언제 무엇을 쓸까](docs/COMPARISON.md)에서 대안들을 비교합니다.
- **다른 도구와의 비교:** 에이전트가 사용자의 실제 포인터를 움직이는지를 기준으로 BgDesk, Windows-MCP, Desktop Touch MCP, windows-computer-use-mcp, Terminator와 비교했으며, Anode의 실측 결과도 실었습니다: [AI 에이전트용 Windows 데스크톱 자동화 도구 비교](https://skulitom.github.io/Anode/compare/windows-desktop-automation-for-ai-agents/)(2026년 10월 24일 확인, Slipwing과 Sidehand는 각각의 README를 바탕으로 2026년 12월 2일에 추가).
- **Windows-MCP를 쓰고 있나요?** 0.8.8부터 Windows-MCP의 제어 게이트(control gate)는 사용자가 자신의 마우스나 키보드를 쓰는 동안 에이전트를 일시 중지합니다. seat 안에서 실행하면 사용자의 입력은 자신의 세션에만 머뭅니다: [백그라운드에서 Windows-MCP 실행](https://skulitom.github.io/Anode/compare/windows-mcp-in-the-background/)(2026년 10월 22일, PC 앞에 아무도 없는 상태에서 테스트: 도구 호출 13회, 일시 중지 없음, PC의 포인터는 한 번도 움직이지 않음. 누군가 작업하는 동안의 결과는 아직 측정하지 않음).
- **Codex, Claude, GitHub Copilot, agent-desktop, Cua Driver의 computer use를 쓰고 있나요?** 각 도구의 문서에 따르면 Windows에서 Codex는 포인터와 포그라운드를 차지하고, Claude는 작업하는 동안 다른 창을 숨기며(Claude의 백그라운드 모드는 macOS 전용), Copilot 앱, agent-desktop, Cua Driver는 가능한 경우 백그라운드에서 작동하지만 사용자 자신의 세션 안에서 작동합니다. Anode의 seat와 어떻게 다른지는 다음을 참고하세요: [Windows에서의 백그라운드 AI computer use](https://skulitom.github.io/Anode/compare/windows-computer-use-in-the-background/)(2026년 11월 6일 확인, 다른 도구는 문서를 읽은 것이며 직접 실행하지 않음). 별도의 세션을 agent-desktop, Asctrl, dsh-windows-parallel-mcp, Microsoft의 세션 컨테이너와 비교한 내용: [별도의 Windows 세션이 더해 주는 것](#별도의-windows-세션이-더해-주는-것)(2026년 11월 29일, 각 도구의 문서와 코드를 바탕으로 했으며 어느 것도 직접 실행하지 않음).
- **Claude Code를 쓰고 있나요?** 문서에 따르면 CLI 자체의 computer use는 Windows에서 사용할 수 없습니다. Anode의 MCP 서버를 사용한 헤드리스 Claude Code는 Windows Forms 앱을 빌드해 seat에서 시작하고, 거기서 잘못된 합계를 찾아내고, 소스를 고치고, 다시 빌드해 다시 확인하는 과정을 6번 중 5번 완료했습니다. 그동안 앱이 PC 자체의 데스크톱에 창을 띄우거나 포그라운드를 차지한 적은 한 번도 없습니다: [Claude Code를 위한 Windows 백그라운드 computer use](https://skulitom.github.io/Anode/compare/claude-code-background-computer-use-windows/)(2026년 11월 15일 Claude Code 2.1.325와 Anode 0.11.4로 테스트. 중단된 한 번은 저희 쪽 권한 목록이 도구 하나를 거부했기 때문입니다. 작은 앱 하나, 여섯 번 실행).
- **Codex나 Orca를 쓰는데 VM을 쓰라는 말을 들었나요?** OpenAI의 문서에 따르면 Windows에서 Codex의 computer use는 백그라운드로 작동할 수 없으며, 문서는 Windows 가상 머신을 권합니다. Microsoft의 MXC 세션 컨테이너 설계 문서는 그 안에서 합성 입력이 차단된다고 하고, Agent Workspace는 아직 비공개 미리 보기입니다. 그 대신 Codex에 Anode를 등록하는 방법과, 그래도 VM, Windows 샌드박스 또는 MXC가 더 나은 경우: [VM 없이 Windows에서 백그라운드 computer use 하기](https://skulitom.github.io/Anode/compare/background-computer-use-windows-without-vm/)(2026년 11월 19일 확인, Codex, Orca, MXC는 문서를 읽은 것이며 직접 실행하지 않음). Orca에 Anode 추가하기: [Orca 문서를 바탕으로 한 단계](docs/CONNECTING-AGENTS.md#orca)(2026년 12월 21일, 직접 시도해 보지 않음).

## 명령 3개로 설치하기

**시작하기 전에:** Anode에는 x64의 Windows 10/11 Pro, Enterprise 또는 Education(Home은 제외)과 `anode setup`을 위한 관리자 권한이 한 번 필요합니다. 관리되는 업무용 PC에서는 서명되지 않은 프로그램을 차단하거나 원격 데스크톱을 꺼진 상태로 유지하는 정책이 있으면 사용할 수 없습니다. [setup이 정확히 무엇을 바꾸는지](docs/SECURITY.md#what-anode-setup-changes) 확인하세요.

PowerShell에서 첫 줄을 실행한 다음, 나머지 두 줄은 **새 터미널**을 열어 실행하세요.

```powershell
iwr -UseBasicParsing https://github.com/skulitom/Anode/releases/latest/download/install.ps1 -OutFile install.ps1; powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
anode setup | Out-Host       # 새 터미널에서 실행: 관리자 확인 한 번, PC마다 한 번만
anode configure | Out-Host   # PATH에 있는 Claude Code 및/또는 Codex CLI에 Anode 등록
```

`anode setup`은 원격 데스크톱 서비스를 다시 시작할 수 있으며, 그러면 이 PC에 연결된 모든 원격 데스크톱 세션이 끊어집니다. 따라서 이 PC 앞에서 직접 실행하세요. PIN이나 Windows Hello로만 Windows에 로그인한다면 seat가 로그인하는 데 Windows 암호가 필요하며, 다른 seat를 만들 때 Windows가 다시 요구할 수 있습니다. [로그인](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time)을 참고하세요.

에이전트 세션을 다시 시작하고 이렇게 요청하세요.

> Anode를 사용해 백그라운드 seat에서 메모장을 열고 "Hello from Anode"를 입력한 다음 스크린샷을 보여 줘. 뷰어는 숨긴 채로 두고 내 기본 데스크톱은 비워 둬.

사용자 지정 위치와 오프라인 설치는 [설치](#설치)를, winget, Scoop, Claude Code 플러그인은 [다른 설치 방법](#다른-설치-방법)을 참고하세요.

**알아 두면 좋은 점:** seat는 사용자 계정으로 실행되는 Windows 자식 세션입니다. 데스크톱을 격리하는 것이지 보안 샌드박스가 아닙니다. **Ctrl+Alt+Shift+K**를 누르면 중지됩니다(다른 프로그램이 이 단축키를 쓰고 있다면 뷰어의 **Stop seat** 버튼이나 `anode kill`을 사용하세요). 서명되지 않은 빌드는 SmartScreen 경고를 띄울 수 있습니다. 원격 분석(telemetry)은 없습니다.

## 무엇을 할 수 있나요?

- **앱 개발과 테스트:** 백그라운드 데스크톱에서 빌드와 로컬 서버를 실행하고, 명령 출력을 수집하고, 네이티브 컨트롤을 검사하고, 브라우저 양식을 테스트하고, 스크린샷을 찍습니다.
- **에이전트에게 데스크톱 제공:** 안내, 스크린샷, 오디오, 마우스와 키보드 입력, 접근성, UI 대기, 디스플레이 변경, Android 에뮬레이터, 앱 실행, 취소 가능한 명령 작업을 위한 MCP 도구 41개가 있습니다.
- **지켜보거나 중지하기:** `anode show`는 뷰어를 열고 `anode hide`는 닫습니다. **Ctrl+Alt+Shift+K** 또는 `anode kill`은 seat를 로그아웃하고 그 안의 모든 앱을 닫으며, 저장하지 않은 작업도 사라집니다.
- **게임 자동화:** ViGEmBus를 통해 가상 Xbox 360 컨트롤러를 선택적으로 지원하며, HidHide가 컨트롤러를 seat 안에 가둬 두므로 그동안 사용자는 자신의 게임을 즐길 수 있습니다.
- **여러 에이전트 조율:** 데스크톱을 독점하는 임대(lease)와 에이전트별로 구분된 명령 작업을 제공합니다. 에이전트들은 seat 하나를 공유하며 번갈아 사용합니다. [여러 에이전트](docs/MULTI-AGENT.md)를 참고하세요.
- **소리 듣기와 재생:** Anode를 시작할 때 `--audio`를 지정하면 에이전트가 브라우저나 게임처럼 seat에서 재생되는 소리를 녹음하고 짧은 16비트 PCM WAV 클립을 재생할 수 있습니다. 이때 seat의 소리는 사용자의 스피커로도 나옵니다. [오디오](docs/AUDIO.md)를 참고하세요.
- **다른 디스플레이 테스트:** 에이전트는 앱이 계속 실행되는 동안 seat의 해상도와 Windows 배율을 바꿀 수 있습니다. 해상도는 세로 방향을 포함해 640x480부터 8192x8192까지, 배율은 Windows의 배율 단계에 따라 100%부터 500%까지입니다. 작업이 끝나면 Anode는 시작할 때의 디스플레이로 되돌리고, Windows가 실제로 적용한 값을 알려 줍니다. [다른 디스플레이 테스트](docs/DISPLAYS.md)를 참고하세요.
- **Android 앱 테스트와 웹 콘솔 사용:** 에이전트는 seat의 에뮬레이터에서 사용자의 AVD를 읽기 전용으로 부팅하고, adb로 조작하고, 그곳에서 별도 프로필로 Android Studio를 열고, 사용자가 로그인한 seat 브라우저 프로필에서 Google Play Console 같은 웹 콘솔을 엽니다(사이트에서 다시 로그인하라고 할 수 있습니다). [Android 앱과 웹 콘솔](docs/ANDROID.md)을 참고하세요.

**실제 사용 사례:** [haltere](https://github.com/skulitom/haltere)는 초파리의 커넥톰(connectome)이 레이싱 시뮬레이터에서 FPV 드론을 조종하는, 제작자의 연구 프로젝트입니다. 게임과 게임 화면 캡처, 가상 게임패드를 Anode의 seat에서 실행합니다. HidHide가 설치되어 있으면 Anode가 게임패드를 seat 안에 가둬 두므로(haltere는 `anode gamepad state`를 확인합니다), 사용자가 기본 데스크톱에서 게임을 하는 동안에도 비행이 계속됩니다. [haltere의 게임 설정](https://github.com/skulitom/haltere/blob/main/docs/liftoff_setup.md)을 참고하세요.

seat는 Windows의 *자식 세션*(child session)입니다. Windows에 내장된 루프백 원격 데스크톱 기능이 만드는, 사용자 본인 계정의 두 번째 세션입니다. 자체 포인터와 포커스가 있습니다. 현재 세션에 가상 모니터를 추가하는 것으로는 이렇게 되지 않습니다. seat는 사용자의 Windows 계정으로 실행되며 파일, 계정, 네트워크를 공유합니다. **이것은 데스크톱 격리이지 보안 샌드박스가 아닙니다.** 가상 게임패드는 HidHide가 설치되어 있을 때만 seat 안에 머뭅니다. [보안과 격리](docs/SECURITY.md)를 참고하세요.

### 별도의 Windows 세션이 더해 주는 것

쓸 만한 컨트롤이 없고 창 메시지도 받지 않는 앱을 에이전트가 사용하거나, 실제 포커스, 키, 포인터가 필요한 단계를 에이전트가 수행하는 동안 계속 작업하고 싶다면 별도의 세션(또는 다른 PC나 VM)이 필요합니다. 그렇지 않다면 자신의 세션에서 작동하는 도구로 충분할 수 있습니다. 아래 표는 표시된 릴리스 시점의 각 프로젝트 문서와 도구 설명을 바탕으로 하며, 그렇게 밝힌 곳에서는 코드도 근거로 삼았습니다(2026년 11월 29일에 읽음). Anode는 저희가 만들었고, 다른 도구는 하나도 실행하지 않았습니다. Anode 행도 문서를 바탕으로 하며, 실측 결과는 이 페이지 위쪽의 링크에 있습니다. 표와 그 뒤 단락에서 따옴표로 묶은 문구는 영어에서 번역한 것입니다.

<details>
<summary>표: Anode, agent-desktop, Asctrl, dsh-windows-parallel-mcp, MXC(각각의 문서와 코드 기준)</summary>

| | 앱이 실행되는 곳 | 읽을 수 있는 컨트롤이 없는 창(게임, 캔버스) | 실제 포커스나 포인터가 필요한 입력 | 스크린샷 |
| --- | --- | --- | --- | --- |
| **Anode 0.11.5**(저희 도구) | 사용자 본인으로 로그인된 두 번째 Windows 세션 | 스크린샷, seat의 포인터와 키([제한](docs/DESKTOP-TOOLS.md#limits-to-expect)) | seat에는 자체 포인터, 포커스, 입력 큐가 있습니다. UAC 확인 창, 보안 로그인 화면, 관리자 권한으로 실행된 창에는 쓸 수 없습니다([입력이 실패할 때](docs/TROUBLESHOOTING.md#capture-works-but-focus-and-input-do-not)) | seat의 데스크톱. 단, [독점 전체 화면이나 보호된 비디오](docs/TROUBLESHOOTING.md#the-game-shows-a-black-screen-in-the-viewer)는 제외됩니다. [뷰어가 숨겨진 상태의 캡처도 실패할 수 있습니다](docs/TROUBLESHOOTING.md#hidden-viewer-capture-fails) |
| [agent-desktop 1.3.1](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/platforms/windows.mdx) | 사용자의 세션 | [“접근성 트리를 게시하지 않는 UI는 볼 수 없습니다”](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/index.mdx). `--headed`를 쓰면 포인터 명령이 화면 좌표를 받습니다. agent-desktop이 시작한 Chromium 또는 Electron 앱은 [agent-browser](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/guides/chromium-and-electron.mdx)가 DevTools를 통해 조작할 수 있습니다 | 읽을 수 있는 컨트롤을 클릭하거나 값을 설정하거나 스크롤할 때는 포커스를 가져가지 않고 커서도 움직이지 않습니다. 포인터 명령, 오른쪽 클릭, 키 단위 입력(`type`)에는 [`--headed`](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/guides/headed-mode.mdx)가 필요하며, 이 옵션은 “포커스를 가져가고, 실제 커서를 움직이고, 키와 포인터 이벤트를 합성”하도록 허용합니다. 사용자의 포그라운드를 가져가는 [`focus-window`](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/commands/app-window.mdx)와 맨 앞 창으로 보내는 키 누름(`press`)에는 플래그가 필요 없습니다 | 앱의 창 또는 디스플레이 하나 |
| [Asctrl 0.3.0](https://github.com/yalosaws/Asctrl/blob/v0.3.0/README.md) | 사용자의 세션, 또는 직접 호스팅하는 릴레이를 거친 다른 PC의 세션 | OCR과 좌표: [“웹 페이지, 게임, 캔버스, 단순 좌표에는 실제 마우스 클릭이 들어갑니다”](https://github.com/yalosaws/Asctrl/blob/v0.3.0/src/console/mcp-server.ts#L367-L368). 먼저 창을 앞으로 가져옵니다 | 사용자의 마우스와 키보드가 1초 동안 멈춰 있으면 실제 마우스와 키보드를 씁니다([코드에 따르면](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/mod.rs#L342-L380) 기본적으로 최대 20초를 기다린 뒤 아무것도 하지 않고 그 사실을 알립니다). 일반 프로그램의 컨트롤을 단순히 클릭할 때는 대신 UI Automation을 거칩니다. “사용자의 포인터는 제자리에 있습니다”. 그리고 [코드에 따르면](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/pointer.rs#L88-L92) 사용자가 마우스나 키보드를 쓰는 중이거나 에이전트가 `mode: direct`를 요청한 경우가 아니면 그 창이 앞으로 나옵니다. 필드가 값을 직접 받는 경우 값 설정은 포커스를 가져가지 않으며, 자체 브라우저의 페이지, 확장 프로그램을 설치한 사용자 브라우저의 페이지, Asctrl이 시작한 Electron 앱에서는 마우스가 필요 없습니다 | 화면 전체 또는 창 하나. 창을 캡처하면 그 창이 앞으로 나올 수 있습니다([코드 기준](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/look.rs#L95-L118)) |
| [dsh-windows-parallel-mcp 0.8.2](https://github.com/drscrewdriver/dsh-windows-parallel-mcp/blob/v0.8.2/README.md) | 사용자의 세션 | 창이 받으면 창 메시지를 보냅니다. 받지 않으면 코드를 반환하며 거부합니다([“OCR / Set-of-Marks / 픽셀 대체 수단 없음”](https://github.com/drscrewdriver/dsh-windows-parallel-mcp/blob/v0.8.2/README.md#what-it-does-not-do)). 단, 그 창에 입력하도록 사용자가 허용한 경우는 예외입니다(다음 열) | 창 메시지는 포커스를 가져가지 않지만, 가려진 지점은 거부됩니다. UI Automation은 “자동으로 되돌려지는, 제한된 한 번의 깜박임” 동안 포커스를 가져갈 수 있습니다. 키는 명시적으로 켜야 하는 모드에서만 주입됩니다. 이 모드는 사용자의 포커스와 포인터를 빌려 쓰며, 기본적으로 최근 3초 안에 마우스나 키보드를 건드렸다면 거부합니다. 마우스 클릭은 절대 주입하지 않습니다 | 화면에서 창 하나가 차지하는 사각형 영역, 또는 요청하면 화면 전체 |
| [MXC 1.1.0의 세션 컨테이너](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/state-aware-rust.md)(Microsoft) | 새 Windows 계정으로 실행되는 별도의 세션. 그 창들은 사용자의 세션에서 “접근할 수 없고 보이지 않습니다” | 그 안의 프로그램은 창을 열 수 있습니다(“창 만들기, GDI, 세션 자체의 클립보드가 모두 작동합니다”. 다만 [일회성 실행기](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/oneshot.md)는 GUI 애플리케이션을 지원되지 않는 것으로 표시합니다). 문서에는 그 창을 읽거나 클릭하는 도구가 설명되어 있지 않습니다 | “입력 주입만 차단됩니다”: `SendInput`은 `ERROR_ACCESS_DENIED`를 반환합니다 | 문서에 설명된 것이 없습니다 |

</details>

**다른 도구가 더 맞는 경우.** agent-desktop, Asctrl, dsh-windows-parallel-mcp는 이미 열려 있는 창을 대상으로 작동하고, 두 번째 Windows 세션이 필요 없으며, Windows 에디션 제한도 언급하지 않습니다. agent-desktop은 ARM64, macOS, Linux에서도 실행됩니다. 문서에 따르면 macOS VM(Apple Silicon Mac에서), Linux 컨테이너 또는 호스팅된 Linux microVM에서 에이전트에게 전용 데스크톱을 줄 수 있지만, 그중 Windows 데스크톱은 없습니다([“Linux와 Windows에는 로컬 공급자가 없습니다”](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/sandboxes/index.mdx)). Asctrl은 다른 PC를 조작할 수 있습니다. MXC는 computer use 도구라기보다 명령을 위한 샌드박스입니다. MXC의 세션 컨테이너는 새 Windows 계정으로 실행되지만, Anode의 seat는 사용자 본인으로 실행되며 보안 샌드박스가 아닙니다. MXC의 [OS 지원 페이지](https://github.com/microsoft/mxc/blob/v1.1.0/docs/backends/process-container/os-version-support.md)는 세션 격리를 지원하는 시작 빌드로 26100.9550(Windows 11 24H2), 26200.9550(25H2), 26300.9550(26H2), 28000.3086(26H1), 즉 2026년 9월 22일의 미리 보기 업데이트를 제시하며, [이후의 페이지](https://github.com/microsoft/mxc/blob/df29980a3202f0c4c14cc75c0e188b5965d284fd/docs/backends/isolation-session/availability.md)는 그래도 Windows가 이 기능을 꺼 둘 수 있다고 합니다. Anode는 Windows Home에서 실행되지 않으며 에이전트들이 seat 하나를 번갈아 사용합니다. BgDesk는 같은 종류의 세션을 여러 에이전트가 동시에 사용합니다([언제 무엇을 쓸까](docs/COMPARISON.md)).

## 설치

**요구 사항:** Windows 10/11 **Pro, Enterprise 또는 Education**, 또는 원격 데스크톱 호스트가 있는 Windows Server. 릴리스는 **x64**용이며 ARM64는 검증되지 않았습니다. **Windows Home은 지원되지 않습니다.** 릴리스 빌드에는 .NET이 포함되어 있으므로 SDK나 런타임이 필요 없습니다. ViGEmBus는 선택 사항입니다.

일반 PowerShell 터미널에서 실행하세요.

```powershell
Invoke-WebRequest -UseBasicParsing https://github.com/skulitom/Anode/releases/latest/download/install.ps1 -OutFile install.ps1
# 실행하기 전에 install.ps1의 내용을 확인할 수 있습니다.
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

설치 프로그램은 릴리스 압축 파일의 SHA-256 체크섬을 확인하고, `%LOCALAPPDATA%\Programs\Anode`에 설치하고, 이 폴더를 사용자 PATH에 추가합니다. 또한 시작 메뉴(여기서 열면 뷰어가 표시됩니다)와 설치된 앱(여기서 제거할 수 있습니다)에 **Anode** 항목을 추가합니다. 설치가 끝나면 **새 터미널을 여세요**. PC 설정과 에이전트 등록은 아래의 별도 단계입니다.

포터블 버전이 더 좋다면 [ZIP을 다운로드](https://github.com/skulitom/Anode/releases/latest/download/anode-windows-x64.zip)해 폴더 전체를 압축 해제하고 `anode` 대신 `.\anode.exe`를 사용하세요. 현재 빌드는 서명되어 있지 않아 Windows가 SmartScreen 경고를 표시할 수 있습니다. [사용자 지정 위치, 오프라인 설치, 업데이트, 제거 →](docs/INSTALL.md)

### 다른 설치 방법

네 가지 방법 모두 아래의 `anode setup`을 한 번 실행해야 합니다. 플러그인 사용자는 Claude Code에 대해 `anode configure`를 건너뜁니다.

- **winget:** `winget install skulitom.Anode`. `winget upgrade skulitom.Anode`를 실행하기 전에 `anode quit`을 실행하고 Anode를 사용하는 MCP 클라이언트를 닫으세요.
- **Scoop:** `scoop bucket add anode https://github.com/skulitom/Anode`를 실행한 다음 `scoop install anode/anode`를 실행합니다. `scoop update anode`를 실행하기 전에 `anode quit`을 실행하고 Anode를 사용하는 MCP 클라이언트를 닫으세요.
- **Claude Code 플러그인:** `anode`가 이미 PATH에 있는 상태에서(위의 설치 프로그램, winget 또는 Scoop 사용) Claude Code 안에서 `/plugin marketplace add skulitom/Anode`를 실행한 다음 `/plugin install anode@anode`를 실행합니다. MCP 서버와 `anode-desktop` 스킬을 등록하지만 `anode.exe`는 설치하지 않습니다. 플러그인과 `anode configure claude` 중 하나만 사용하고, 둘 다 쓰지는 마세요. [Claude Code](docs/CONNECTING-AGENTS.md#1-claude-code)를 참고하세요.
- **스킬만 설치(Agent Skills를 읽는 모든 에이전트용):** `npx skills add skulitom/Anode`는 프로젝트에 `anode-desktop` 스킬을 추가합니다. 2026년 11월 16일에 skills 1.8.1로 `npx skills add skulitom/Anode --skill anode-desktop --agent claude-code -y`를 실행해 확인했으며, 프로젝트 폴더에 `.claude/skills/anode-desktop`과 `skills-lock.json`이 만들어졌습니다. 이 스킬은 Anode가 언제 적합한지, 그리고 사용자가 동의한 뒤 버전을 고정하고 해시를 검증하는 명령으로 어떻게 설치하는지 에이전트에게 알려 줍니다. `anode.exe`를 설치하거나 MCP 서버를 등록하지는 않습니다. `anode configure`가 Claude Code와 Codex에 같은 스킬을 이미 설치하므로, 이 방법은 다른 에이전트에서 쓰거나 한 프로젝트 안에 사본을 둘 때를 위한 것입니다.

## 설정과 연결

```powershell
anode doctor | Out-Host           # 필수 조건을 보고하며, 아무것도 변경하지 않음
anode setup | Out-Host            # 관리자 확인 한 번, PC마다 한 번만
anode configure | Out-Host        # 설치된 Codex / Claude Code CLI를 감지
```

`setup`은 원격 데스크톱과 자식 세션을 켭니다. 방화벽 규칙은 추가하지 않지만, 원격 데스크톱 서비스를 다시 시작해 기존 RDP 세션의 연결을 끊을 수 있습니다. [정확히 무엇이 바뀌는지 확인하세요](docs/SECURITY.md#what-anode-setup-changes).

`configure`는 클라이언트 설정을 백업하고, Anode를 절대 경로로 등록하고, 도구 시간 제한을 420초로 설정하고, 에이전트가 찾아낼 수 있는 `anode-desktop` 스킬을 설치합니다. 클라이언트를 하나만 고르려면 `anode configure codex` 또는 `anode configure claude`를 사용하고, MCP 등록만 하려면 `--no-skill`을 추가하세요. Claude Code 플러그인을 설치했다면 그곳에 Anode와 스킬이 이미 등록되어 있으므로 `anode configure`를 건너뛰거나, Codex만 추가하도록 `anode configure codex`를 실행하세요. 도구를 불러오려면 **에이전트 세션을 다시 시작하세요**. Claude Desktop: [설정에 Anode 추가하기](docs/CONNECTING-AGENTS.md#claude-desktop). VS Code, Cursor 및 기타 클라이언트: [에이전트 연결](docs/CONNECTING-AGENTS.md#3-any-other-mcp-client).

## 사용해 보기

백그라운드 seat를 시작하고 확인합니다.

```powershell
anode start --hidden | Out-Host
anode capabilities | Out-Host
```

Windows Hello/PIN 로그인 때문에 자동 로그인이 되지 않으면 Anode 트레이 아이콘(또는 뷰어의 머리글)에서 **Sign in…** (로그인)을 선택해 Windows 자격 증명 대화 상자를 여세요. Anode를 시작할 때 `anode start --sign-in`을 사용할 수도 있습니다. [로그인 문제 해결](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time)을 참고하세요.

그런 다음 에이전트에게 요청하세요.

> Anode를 사용해 백그라운드 seat에서 메모장을 열고 "Hello from Anode"를 입력한 다음 스크린샷을 보여 줘. 뷰어는 숨긴 채로 두고 내 기본 데스크톱은 비워 둬.

또는 CLI로 작업하세요.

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

PowerShell 사용자: 출력을 `Out-Host`(또는 `Out-String`)로 파이프하면 PowerShell이 이 GUI 실행 파일이 끝날 때까지 기다렸다가 출력을 표시합니다. 스크립트에서는 각 명령 뒤에 `$LASTEXITCODE`를 확인하세요.

## 에이전트를 위한 안내

네이티브 Windows GUI 자동화, 그리고 사용자의 기본 데스크톱을 비워 두어야 하는 창이 보이는 앱/브라우저 테스트에는 Anode를 우선 사용하세요. 그 밖의 경우에는 직접 API, 파일 도구, 헤드리스 테스트를 사용하세요. 설정 없이 볼 수 있는 안내가 필요하면 `anode_guide`를 호출하거나 `anode guide --json`을 실행하세요. `seat_status`는 절대 아무것도 시작하지 않습니다. 데스크톱 작업을 하기 전에 `action: "acquire"`로 `seat_lease`를 호출하세요. 필요하면 숨겨진 seat를 시작하고, 다른 에이전트가 작업하는 동안에는 차례를 기다립니다. 데스크톱 동작을 할 때마다 임대가 유지되므로 120초보다 오래 멈출 때만 갱신하고, 끝나면 해제하세요. MCP 프롬프트 `desktop_test`가 전체 과정을 안내합니다. `anode configure`를 실행한 뒤에는 Claude Code에서 `/mcp__anode__desktop_test`를 사용하고, 플러그인을 쓴다면 `/`를 입력해 `desktop_test`를 검색하세요. [에이전트 가이드](docs/FOR-AGENTS.md), [이식 가능한 스킬](skills/anode-desktop/SKILL.md), [llms.txt 문서 색인](llms.txt)을 참고하세요.

## 작동 방식

```mermaid
flowchart LR
  subgraph yours["사용자의 세션: 사용자의 마우스, 키보드, 앱"]
    agent["Claude Code / Codex / 모든 MCP 클라이언트"] -- "MCP (stdio)" --> mcp["anode mcp"]
    mcp -- "명명된 파이프" --> daemon["Anode 데몬<br/>뷰어 + 중지 버튼"]
  end
  subgraph seat["seat: 백그라운드 Windows 자식 세션"]
    host["seat 호스트<br/>스크린샷, 입력, UI Automation, 명령 작업"] --> apps["앱, 브라우저, 빌드, 게임"]
  end
  daemon -- "명명된 파이프" --> host
```

## 문서

| 하고 싶은 일 | 여기서 시작하세요 |
| --- | --- |
| 설치, 업데이트 또는 제거 | [설치 가이드](docs/INSTALL.md) |
| Codex, Claude Code, Claude Desktop, VS Code 또는 Cursor 연결 | [에이전트 연결](docs/CONNECTING-AGENTS.md) |
| 여러 에이전트가 데스크톱 공유 | [seat 하나를 함께 쓰기](docs/SHARING-A-SEAT.md): 차례 기다리기, 임대가 끝나는 조건, 다음 세션을 계속 기다리게 하는 것, 파일로 저장하는 스크린샷, 가장 작은 디스플레이. 전체 규칙은 [여러 에이전트와 임대](docs/MULTI-AGENT.md)에 있습니다 |
| 에이전트가 Anode를 발견하고 선택하도록 돕기 | [에이전트 가이드](docs/FOR-AGENTS.md) |
| Anode가 맞는지, 다른 도구가 맞는지 결정 | [언제 무엇을 쓸까](docs/COMPARISON.md): Windows-MCP, Cua Driver, Slipwing, Sidehand, Desktop Commander, Windows 365 for Agents |
| Windows-MCP가 클릭하는 동안 PC 계속 사용 | [seat에서 Windows-MCP 실행](docs/WINDOWS-MCP.md): 에이전트의 클릭과 입력은 seat 안에 머물고, 제어 게이트는 작동하지 않아야 합니다(PC 앞에 아무도 없는 상태에서 측정) |
| 실습 예제 따라 하기 | [Claude Code로 데스크톱 앱 테스트](docs/GUIDE-DESKTOP-APP.md), [웹 양식 작성](docs/GUIDE-WEB-FORM.md), [Android 앱 확인](docs/GUIDE-ANDROID.md) |
| 앱 실행, 뷰어 제어 또는 게임패드 사용 | [사용 가이드](docs/USAGE.md) |
| CLI 명령이나 옵션 찾기 | [명령 참조](docs/USAGE.md#command-reference) |
| 네이티브 앱과 브라우저 테스트 | [개발과 테스트](docs/DEVELOPMENT-TESTING.md) |
| 다른 해상도와 배율에서 앱 테스트 | [다른 디스플레이 테스트](docs/DISPLAYS.md) |
| Android 앱 테스트, 또는 내 계정으로 웹 콘솔에서 작업 | [Android 앱과 웹 콘솔](docs/ANDROID.md) |
| 완성된 예제 보기 | [Claude Code + Steam](https://github.com/skulitom/Anode/blob/main/examples/claude-code/README.md), [개발 테스트에서 사용하는, 창이 보이는 Playwright 픽스처](https://github.com/skulitom/Anode/blob/main/examples/development/browser-check.cjs) |
| 창과 접근성 컨트롤 검사 | [데스크톱 도구](docs/DESKTOP-TOOLS.md) |
| 권한과 격리 이해 | [보안](docs/SECURITY.md) |
| Anode가 다루는 데이터 알아보기 | [개인 정보 보호](docs/PRIVACY.md) |
| 시작, 로그인 또는 캡처 문제 진단 | [문제 해결](docs/TROUBLESHOOTING.md) |
| 클라이언트 통합 | [MCP와 명명된 파이프 프로토콜](docs/PROTOCOL.md) |
| 구현 이해 | [아키텍처](docs/ARCHITECTURE.md) |
| 소유자로서 디렉터리 사이트에 등록 정보 게시 | [게시 가이드](docs/PUBLISHING.md) |

## 알아 둘 제한

- seat는 PC 한 대에 한 번에 하나만 있습니다. 에이전트와 CLI 클라이언트가 공유하며 번갈아 사용합니다.
- Windows Home이나 macOS, 또는 보안 샌드박스가 필요한 경우에는 맞지 않습니다. 대신 무엇을 쓸지는 [언제 무엇을 쓸까](docs/COMPARISON.md)에 나와 있습니다.
- 파일, 계정, 네트워크 포트, 단일 인스턴스 앱은 공유됩니다. Steam 게임은 사용자의 데스크톱에 있는 Steam 클라이언트를 사용해 seat에서 실행되며, 클라이언트는 데스크톱에 그대로 남습니다. 오버레이와 Steam 입력은 사용할 수 없습니다. 다른 단일 인스턴스 앱은 이미 기본 세션에 속해 있을 수 있습니다. 브라우저 테스트에는 별도의 브라우저 프로필을 사용하세요. seat는 두 번째 로그인이므로 데스크톱의 일부 앱이 이에 반응합니다. TeamViewer는 seat가 중지될 때까지 로그아웃되고, Raycast는 종료됩니다([알려진 사례](docs/TROUBLESHOOTING.md#starting-a-seat-signs-an-app-out-or-closes-it-on-your-desktop)).
- 캡처와 입력은 Windows와 앱에 따라 달라집니다. `anode capabilities`로 확인하세요. seat가 연결되었다는 것만으로는 스크린샷이나 입력이 작동한다는 증명이 되지 않습니다.
- 보호된 비디오와 독점 전체 화면은 캡처되지 않을 수 있습니다. [HidHide](https://github.com/nefarius/HidHide/releases)가 없으면 가상 게임패드의 입력이 기본 데스크톱의 게임에도 전달됩니다.

## 개인정보처리방침

Anode는 관리자에게 아무것도 보내지 않습니다. 런타임에는 원격 분석, 업데이트 확인, 원격 엔드포인트가 없습니다. 스크린샷과 UI 텍스트는 이를 요청한 MCP 클라이언트나 CLI에만 전달되며, 그 클라이언트가 모델 공급자에게 보낼 수는 있습니다. [개인정보처리방침](docs/PRIVACY.md)을 읽어 보세요.

## 빌드와 기여

**.NET 10 SDK**를 설치한 다음 실행하세요.

```powershell
git clone https://github.com/skulitom/Anode.git
cd Anode
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1 -QuickTest -Package
```

실행 파일과 문서는 `dist`에, 다운로드용 패키지와 체크섬은 `artifacts\release`에 있습니다. 빠른 검사에는 seat가 필요 없으며 데스크톱에 입력을 보내지도 않습니다. [기여와 릴리스 절차](CONTRIBUTING.md)를 참고하세요.

문제를 발견했나요? [버그를 신고](https://github.com/skulitom/Anode/issues/new?template=bug_report.yml)하거나 [개선을 제안](https://github.com/skulitom/Anode/issues/new?template=feature_request.yml)해 주세요.

## 라이선스

Anode는 [MIT 라이선스](LICENSE)를 따르는 자유 소프트웨어이며, 앞으로도 그럴 것입니다. 모든 릴리스와 이 저장소의 모든 코드는 회사 내부를 포함해 누구나 무료로 사용하고, 수정하고, 배포할 수 있습니다.

**업무에 Anode를 사용하나요?** 선택 사항인 **Anode Business 라이선스**(Anode Business licence)는 개발자 1인당 연 50파운드입니다([Gumroad에서 구매](https://skulitom.gumroad.com/l/anode-business)). 이 라이선스는 어떤 기능도 잠금 해제하지 않고 MIT 조건도 바꾸지 않습니다. Anode를 사용하는 데 이 라이선스가 필요한 경우는 없습니다. 제공되는 것은 다음과 같습니다.

- 구매와 규정 준수를 위한 라이선스 기록(약관, 적용되는 개발자 수가 적힌 영수증)과 청구서
- 우선 확인: 라이선스가 확인되면 제목이 `[business]`로 시작하는 이슈를 가장 먼저 살펴봅니다. 라이선스 확인은 이메일로 비공개로 할 수 있습니다(최선을 다하지만 서비스 수준은 보장하지 않으며, 방법은 약관에 설명되어 있습니다).

원한다면 [Business 라이선스 약관](docs/BUSINESS-LICENCE.md)을 먼저 읽어 보세요. 라이선스 관련 질문은 [이슈](https://github.com/skulitom/Anode/issues/new)로 환영합니다. 제목에 "licensing"을 넣어 주세요. 이슈는 공개되므로 라이선스 키나 비공개 정보를 절대 올리지 마세요.

## 자매 도구

Anode는 같은 제작자가 만든, 에이전트를 위한 무료 MIT 라이선스 도구 다섯 가지 중 하나입니다. 모두 MCP 서버로 로컬에서 실행됩니다.

- [Pixelbolt](https://github.com/skulitom/Pixelbolt): 편집 가능한 JSON 레시피로 픽셀 아트와 스프라이트 애니메이션을 만들고 스프라이트 시트, 아틀라스, 애니메이션 PNG, GIF로 내보냅니다.
- [Cutbolt](https://github.com/skulitom/Cutbolt): 정확한 타임라인, 자막, 렌더링을 갖춘 비디오 편집 엔진입니다.
- [Inkbolt](https://github.com/skulitom/Inkbolt): 다이어그램과 일러스트레이션을 위한 벡터 및 래스터 이미지 편집 도구로, SVG 가져오기와 SVG 및 PDF 내보내기를 지원합니다.
- [Nestbolt](https://github.com/skulitom/Nestbolt): 레이저, CNC, 플라스마, 워터젯 절단을 위해 판재 위에 부품을 2D로 배치(네스팅)합니다. [브라우저에서도](https://skulitom.github.io/Nestbolt/) 사용할 수 있습니다.

## 크레딧과 라이선스

문서화된 Windows [자식 세션](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions), [원격 데스크톱 ActiveX 컨트롤](https://learn.microsoft.com/en-us/windows/win32/termserv/remote-desktop-activex-control), [작업 스케줄러](https://learn.microsoft.com/en-us/windows/win32/api/taskschd/nf-taskschd-iregisteredtask-runex)를 기반으로 만들었습니다. 선택 사항인 게임패드 지원에는 [ViGEmBus](https://github.com/nefarius/ViGEmBus)를 사용하고, [HidHide](https://github.com/nefarius/HidHide)가 가상 컨트롤러를 seat 안에 가둬 둡니다. 관련 프로젝트: [Cathode](https://github.com/skulitom/CathodeDisplay), [LibreAutomate](https://github.com/qgindi/LibreAutomate), [BetterGI](https://github.com/babalae/better-genshin-impact).

[MIT 라이선스](LICENSE).
