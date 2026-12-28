# <img src="assets/anode.svg" width="36" height="36" alt=""> Anode — Claude Code と Codex のための、Windows でのバックグラウンド computer use

[English](https://github.com/skulitom/Anode/blob/main/README.md) · [简体中文](https://github.com/skulitom/Anode/blob/main/README.zh-CN.md) · 日本語 · [한국어](https://github.com/skulitom/Anode/blob/main/README.ko.md) · [Español](https://github.com/skulitom/Anode/blob/main/README.es.md) · [Português (Brasil)](https://github.com/skulitom/Anode/blob/main/README.pt-BR.md)

> これは英語版 README の全訳で、2026 年 12 月 22 日時点の英語版をもとにしています。内容に違いがある場合は、[英語版 README](https://github.com/skulitom/Anode/blob/main/README.md) が優先されます。リンク先のドキュメントと比較ページは英語です。

**Windows デスクトップを操作する computer use エージェントは、あなたのマウスとキーボードを占有してしまうことがあります。Anode は、エージェントに専用のデスクトップを与えます。** Anode は、バックグラウンドでの computer use（AI エージェントによる PC の画面操作）、分離された GUI テスト、UI の自動化のための Windows 用 MCP サーバー兼コマンドライン ツール（CLI）です。Claude Code、Codex、その他のローカル（stdio）MCP クライアントは、独自の画面、ポインター、キーボード フォーカスを持つ、独立した対話型の Windows セッションを使えます。このセッションを *seat* と呼びます。seat が見えるかどうかは、Anode 自体の起動時に決まります。エージェントが MCP 経由で Anode を起動した場合や、あなたが `anode start --hidden` で起動した場合、seat は非表示です。`anode start` または `anode up` で起動した場合は、ビューアーが開きます。後から `anode show` でビューアーを開くこともできます。エージェントは seat の中で、Anode のツールを使ってネイティブ アプリや画面表示ありの（headed）ブラウザーを操作し、スクリーンショットを撮ります。その間も、あなたは自分のセッションで作業を続けられます。Anode は Claude や Codex に組み込まれた computer use を変更しません。エージェントは、代わりに Anode の MCP ツールを使って作業します。

**エージェントが非表示の seat で作業している間、あなたの画面にキャプチャの枠は表示されず、使用中のアプリはキーボード フォーカスを保ち、マウスもあなたのものです。** クリック、キー入力、スクリーンショットは、すべて seat の中で行われます。

**最初に知っておいてほしい制限:** x64 の Windows 10/11 Pro、Enterprise、Education、またはリモート デスクトップ ホストを備えた Windows Server が必要です。Windows Home、macOS、Linux では動きません。seat は、あなたとしてサインインした 2 つ目の Windows セッションで、あなたのファイル、アカウント、ネットワークを使います。そのため、サンドボックスではありません。seat は 1 台の PC で同時に 1 つだけで、エージェントは交代で使います。Windows に PIN または Windows Hello だけでサインインしている場合、seat には Windows のパスワードが必要です。パスワードは Windows のダイアログにあなた自身が入力します。エージェントが代わりに入力することはできません。また、Windows は再接続（Reconnect）のたびにパスワードを再び求め、別の seat を作るときにも求めることがあります（[サインイン](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time)）。

![Anode のバックグラウンドの seat の中で、エージェントが電卓をクリックし、サンプルの Web アプリでタスクにチェックを付けている様子](assets/demo.gif)

<sub>Anode 0.11.0 を使い、実際の MCP ツール呼び出しを seat の中で録画したものです。呼び出しの間の待ち時間はカットしています。0.4 秒かかった 9 回のクリックは、4 分の 1 の速度で表示しています。</sub>

[![Release](https://img.shields.io/github/v/release/skulitom/Anode)](https://github.com/skulitom/Anode/releases/latest)
[![Windows build](https://github.com/skulitom/Anode/actions/workflows/build.yml/badge.svg)](https://github.com/skulitom/Anode/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

- **対象となる人:** 同じ PC を使い続けながら、AI エージェントに自分のデスクトップ アプリ、ブラウザーのページ、Android アプリをテストさせたり、実際の Windows プログラムで別の作業をさせたりしたい Windows 上の開発者。また、共有のバックグラウンド デスクトップ 1 つを交代で使う、複数のエージェントを動かす人。
- **使うとよい場合:** エージェントがネイティブ アプリや画面表示ありのブラウザーで、クリック、入力、コントロールの読み取り、スクリーンショットの撮影を行う必要があり、しかもあなたのマウス、キーボード、画面を占有してはならない場合。
- **使わないほうがよい場合:** Windows Home または macOS を使っている場合、セキュリティ サンドボックスが必要な場合（seat はあなたのユーザーとして、あなたのファイルとネットワークを使って動きます）、またはデスクトップがまったく必要ない作業の場合。最後の場合は、API、シェル、ヘッドレス ブラウザーでのテストのほうが簡単です。[どれをいつ使うか](docs/COMPARISON.md)で他の選択肢と比較しています。
- **他のツールとの比較:** エージェントがあなたの実際のポインターを動かすかどうかについて、BgDesk、Windows-MCP、Desktop Touch MCP、windows-computer-use-mcp、Terminator と比較し、Anode の実測結果も載せています: [AI エージェント向け Windows デスクトップ自動化ツールの比較](https://skulitom.github.io/Anode/compare/windows-desktop-automation-for-ai-agents/)（2026 年 10 月 24 日確認。Slipwing と Sidehand は、それぞれの README をもとに 2026 年 12 月 2 日に追加）。
- **Windows-MCP を使っていますか？** 0.8.8 以降の Windows-MCP では、あなたが自分のマウスやキーボードを使っている間、制御ゲート（control gate）がエージェントを一時停止させます。seat の中で実行すれば、あなたの入力は自分のセッションに留まります: [バックグラウンドでの Windows-MCP](https://skulitom.github.io/Anode/compare/windows-mcp-in-the-background/)（2026 年 10 月 22 日、PC の前に誰もいない状態でテスト。ツール呼び出し 13 回、一時停止なし、PC のポインターは一度も動かず。誰かが作業している状態では未計測）。
- **Codex、Claude、GitHub Copilot、agent-desktop、Cua Driver の computer use を使っていますか？** それぞれのドキュメントによると、Windows では Codex はポインターとフォアグラウンドを占有し、Claude は作業中に他のウィンドウを隠します（Claude のバックグラウンド モードは macOS 専用です）。Copilot のアプリ、agent-desktop、Cua Driver は、可能な場合はバックグラウンドで動きますが、あなた自身のセッションの中で動きます。Anode の seat との違いは [Windows でのバックグラウンド AI computer use](https://skulitom.github.io/Anode/compare/windows-computer-use-in-the-background/) をご覧ください（2026 年 11 月 6 日確認。他のツールはドキュメントを読んだもので、私たちは実行していません）。独立したセッションと、agent-desktop、Asctrl、dsh-windows-parallel-mcp、Microsoft のセッション コンテナーとの比較: [独立した Windows セッションで得られるもの](#独立した-windows-セッションで得られるもの)（2026 年 11 月 29 日、それぞれのドキュメントとコードにもとづくもので、私たちはどれも実行していません）。
- **Claude Code を使っていますか？** ドキュメントによると、CLI 自体の computer use は Windows では利用できません。Anode の MCP サーバーを使ったヘッドレスの Claude Code は、Windows Forms アプリをビルドして seat で起動し、そこで合計の誤りを見つけ、ソースを修正し、再ビルドして再確認するところまでを、6 回中 5 回の実行でやり遂げました。その間、アプリが PC 本来のデスクトップにウィンドウを出したり、フォアグラウンドになったりすることは一度もありませんでした: [Claude Code のための、Windows でのバックグラウンド computer use](https://skulitom.github.io/Anode/compare/claude-code-background-computer-use-windows/)（2026 年 11 月 15 日、Claude Code 2.1.325 と Anode 0.11.4 でテスト。途中で止まった 1 回は、私たち自身の許可リストがツールを拒否したためです。小さなアプリ 1 つ、6 回の実行）。
- **Codex や Orca を使っていて、VM を使うように言われましたか？** OpenAI のドキュメントによると、Windows での Codex の computer use はバックグラウンドで動作できず、Windows の仮想マシンが推奨されています。Microsoft の MXC セッション コンテナーの設計ドキュメントには、その中では合成入力がブロックされるとあり、Agent Workspace はまだプライベート プレビューです。代わりに Anode を Codex に登録する方法と、それでも VM、Windows サンドボックス、MXC のほうが適している場合については: [VM なしで行う、Windows でのバックグラウンド computer use](https://skulitom.github.io/Anode/compare/background-computer-use-windows-without-vm/)（2026 年 11 月 19 日確認。Codex、Orca、MXC はドキュメントを読んだもので、私たちは実行していません）。Orca に Anode を追加する方法: [Orca のドキュメントにもとづく手順](docs/CONNECTING-AGENTS.md#orca)（2026 年 12 月 21 日、私たちは試していません）。

## 3 つのコマンドでインストール

**始める前に:** Anode には、x64 の Windows 10/11 Pro、Enterprise、Education（Home は不可）と、`anode setup` のための管理者権限が 1 回だけ必要です。管理対象の業務用 PC では、署名のないプログラムをブロックするポリシーや、リモート デスクトップをオフのままにするポリシーがあると使えません。[setup が変更する内容の詳細](docs/SECURITY.md#what-anode-setup-changes)をご覧ください。

PowerShell で 1 行目を実行し、続く 2 行は**新しいターミナル**を開いて実行します。

```powershell
iwr -UseBasicParsing https://github.com/skulitom/Anode/releases/latest/download/install.ps1 -OutFile install.ps1; powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
anode setup | Out-Host       # 新しいターミナルで実行。管理者の確認が 1 回、PC ごとに一度だけ
anode configure | Out-Host   # PATH 上にある Claude Code や Codex の CLI に Anode を登録
```

`anode setup` はリモート デスクトップ サービスを再起動することがあり、その場合、この PC へのリモート デスクトップ セッションはすべて切断されます。そのため、この PC の前で直接実行してください。Windows に PIN または Windows Hello だけでサインインしている場合、seat のサインインには Windows のパスワードが必要で、別の seat を作るときに Windows が再び求めることがあります。[サインイン](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time)をご覧ください。

エージェントのセッションを再起動して、次のように頼みます。

> Anode を使ってバックグラウンドの seat でメモ帳を開き、"Hello from Anode" と入力して、スクリーンショットを見せてください。ビューアーは非表示のままにし、私のメインのデスクトップは空けておいてください。

インストール先の変更やオフライン インストールについては[インストール](#インストール)を、winget、Scoop、Claude Code プラグインについては[その他のインストール方法](#その他のインストール方法)をご覧ください。

**知っておくとよいこと:** seat は、あなたのユーザーとして動く Windows の子セッションです。デスクトップを分離するもので、セキュリティ サンドボックスではありません。**Ctrl+Alt+Shift+K** で停止できます（別のプログラムがこのショートカットを使っている場合は、ビューアーの **Stop seat** または `anode kill` を使ってください）。署名のないビルドでは SmartScreen の警告が出ることがあります。テレメトリはありません。

## 何ができるか

- **アプリの開発とテスト:** バックグラウンドのデスクトップで、ビルドやローカル サーバーの実行、コマンド出力の収集、ネイティブ コントロールの確認、ブラウザーのフォームのテスト、スクリーンショットの撮影ができます。
- **エージェントにデスクトップを与える:** ガイダンス、スクリーンショット、音声、マウスとキーボードの入力、アクセシビリティ、UI の待機、ディスプレイの変更、Android エミュレーター、アプリの起動、キャンセル可能なコマンド ジョブのための 41 個の MCP ツールがあります。
- **見守る、止める:** `anode show` でビューアーを開き、`anode hide` で閉じます。**Ctrl+Alt+Shift+K** または `anode kill` を使うと、seat はサインアウトされ、その中のアプリはすべて閉じます。保存していない作業も失われます。
- **ゲームの自動化:** ViGEmBus による仮想 Xbox 360 コントローラーに対応しています（オプション）。HidHide によってコントローラーは seat の中に留まるので、その間も自分のゲームを遊べます。
- **複数のエージェントの調整:** デスクトップの排他的なリース（lease）と、エージェントごとに分かれたコマンド ジョブがあります。エージェントは 1 つの seat を共有し、交代で使います。[複数のエージェント](docs/MULTI-AGENT.md)をご覧ください。
- **音を聞く、鳴らす:** Anode の起動時に `--audio` を指定すると、エージェントはブラウザーやゲームなど seat で再生されている音を録音し、短い 16 ビット PCM WAV クリップを再生できます。この場合、seat の音はあなたのスピーカーからも出ます。[音声](docs/AUDIO.md)をご覧ください。
- **別のディスプレイ設定でのテスト:** エージェントは、アプリを動かしたまま seat の解像度と Windows の拡大率を変更できます。解像度は 640x480 から 8192x8192 まで（縦向きも可）、拡大率は 100% から 500% までの Windows の各段階です。終わると Anode は起動時のディスプレイ設定に戻し、Windows が実際に適用した内容を報告します。[別のディスプレイ設定でのテスト](docs/DISPLAYS.md)をご覧ください。
- **Android アプリのテストと Web コンソールの利用:** エージェントは、あなたの AVD を seat のエミュレーターで読み取り専用で起動し、adb で操作します。seat で専用プロファイルの Android Studio を開くことも、あなたがサインインした seat 用のブラウザー プロファイルで Google Play Console などの Web コンソールを開くこともできます（サイトから再度サインインを求められる場合があります）。[Android アプリと Web コンソール](docs/ANDROID.md)をご覧ください。

**使用例:** [haltere](https://github.com/skulitom/haltere) は、ショウジョウバエのコネクトームがレーシング シミュレーターで FPV ドローンを飛ばす、作者の研究プロジェクトです。ゲーム、その画面のキャプチャ、仮想ゲームパッドを Anode の seat で動かしています。HidHide がインストールされていれば、Anode はゲームパッドを seat の中に留めます（haltere は `anode gamepad state` を確認します）。そのため、ユーザーがメインのデスクトップでゲームをしている間も飛行は続きます。[haltere のゲーム設定](https://github.com/skulitom/haltere/blob/main/docs/liftoff_setup.md)をご覧ください。

seat は Windows の*子セッション*（child session）です。Windows に組み込まれたループバックのリモート デスクトップ機能によって作られる、あなた自身のアカウントの 2 つ目のセッションです。独自のポインターとフォーカスを持ちます。現在のセッションに仮想モニターを追加しても、これは得られません。seat はあなたの Windows ユーザーとして動き、ファイル、アカウント、ネットワークを共有します。**これはデスクトップの分離であり、セキュリティ サンドボックスではありません。** 仮想ゲームパッドが seat の中に留まるのは、HidHide がインストールされている場合だけです。[セキュリティと分離](docs/SECURITY.md)をご覧ください。

### 独立した Windows セッションで得られるもの

使えるコントロールがなく、ウィンドウ メッセージも受け付けないアプリをエージェントが使う場合や、本物のフォーカス、キー、ポインターが必要な操作をエージェントが行う場合に、その間も自分の作業を続けたいなら、独立したセッション（または別の PC か VM）が必要です。そうでなければ、自分のセッションで動くツールで十分かもしれません。次の表は、記載したリリース時点の各プロジェクトのドキュメントとツールの説明、およびその旨を記した箇所ではコードにもとづいています（2026 年 11 月 29 日に確認）。Anode は私たちが作っていますが、他のツールはどれも実行していません。Anode の行もドキュメントにもとづくもので、実測結果はこのページ上部のリンク先にあります。表とその後の段落で引用符に入っている文言は、英語から訳したものです。

<details>
<summary>表: Anode、agent-desktop、Asctrl、dsh-windows-parallel-mcp、MXC（それぞれのドキュメントとコードにもとづく）</summary>

| | アプリが動く場所 | 読み取れるコントロールのないウィンドウ（ゲーム、キャンバス） | 本物のフォーカスまたはポインターが必要な入力 | スクリーンショット |
| --- | --- | --- | --- | --- |
| **Anode 0.11.5**（私たちのツール） | あなたとしてサインインした 2 つ目の Windows セッション | スクリーンショット、seat のポインターとキー（[制限](docs/DESKTOP-TOOLS.md#limits-to-expect)） | seat は独自のポインター、フォーカス、入力キューを持ちます。UAC の確認、セキュリティで保護されたサインイン画面、管理者権限のウィンドウには使えません（[入力が失敗する場合](docs/TROUBLESHOOTING.md#capture-works-but-focus-and-input-do-not)） | seat のデスクトップ。ただし[排他的フルスクリーンと保護された動画](docs/TROUBLESHOOTING.md#the-game-shows-a-black-screen-in-the-viewer)は対象外です。[ビューアーが非表示のときのキャプチャも失敗することがあります](docs/TROUBLESHOOTING.md#hidden-viewer-capture-fails) |
| [agent-desktop 1.3.1](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/platforms/windows.mdx) | あなたのセッション | [「アクセシビリティ ツリーを公開しない UI は見ることができない」](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/index.mdx)とされています。`--headed` を付けると、ポインター コマンドで画面座標を指定できます。agent-desktop が起動した Chromium アプリや Electron アプリは、[agent-browser](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/guides/chromium-and-electron.mdx) が DevTools 経由で操作できます | 読み取れるコントロールへのクリック、値の設定、スクロールは、フォーカスを奪わず、カーソルも動かしません。ポインター コマンド、右クリック、キー単位の文字入力（`type`）には [`--headed`](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/guides/headed-mode.mdx) が必要で、これは「フォーカスを取得し、本物のカーソルを動かし、キーとポインターのイベントを合成する」ことを許可します。あなたのフォアグラウンドを奪う [`focus-window`](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/commands/app-window.mdx) と、最前面のウィンドウへのキー押下（`press`）には、フラグは必要ありません | アプリのウィンドウまたはディスプレイ |
| [Asctrl 0.3.0](https://github.com/yalosaws/Asctrl/blob/v0.3.0/README.md) | あなたのセッション、または自分でホストするリレーを介した別の PC のセッション | OCR と座標: [「Web ページ、ゲーム、キャンバス、単なる座標には、本物のマウス クリックが行われる」](https://github.com/yalosaws/Asctrl/blob/v0.3.0/src/console/mcp-server.ts#L367-L368)とあり、その前にウィンドウを前面に出します | あなたのマウスとキーボードが 1 秒間動かなければ、本物のマウスとキーボードを使います（[コードによると](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/mod.rs#L342-L380)、既定では最大 20 秒待ち、それでも使えなければ何もせず、その旨を伝えます）。一般的なプログラムのコントロールへの単純なクリックは、代わりに UI Automation を通します。「ユーザーのポインターはその場に留まる」とされ、[コードによると](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/pointer.rs#L88-L92)、あなたがマウスやキーボードを使っているか、エージェントが `mode: direct` を指定した場合を除き、そのウィンドウは前面に出ます。フィールドが値を直接受け付ける場合、値の設定はフォーカスを奪いません。また、Asctrl 自身のブラウザーのページ、拡張機能を入れたあなたのブラウザーのページ、Asctrl が起動した Electron アプリでは、マウスは不要です | 画面または 1 つのウィンドウ。ウィンドウをキャプチャすると、そのウィンドウが前面に出ることがあります（[コードによる](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/look.rs#L95-L118)） |
| [dsh-windows-parallel-mcp 0.8.2](https://github.com/drscrewdriver/dsh-windows-parallel-mcp/blob/v0.8.2/README.md) | あなたのセッション | ウィンドウが受け付ける場合はウィンドウ メッセージ。受け付けない場合は、コードを返して拒否します（[「OCR / Set-of-Marks / ピクセルによる代替手段はない」](https://github.com/drscrewdriver/dsh-windows-parallel-mcp/blob/v0.8.2/README.md#what-it-does-not-do)）。ただし、そのウィンドウへのキー入力をあなたが許可した場合は別です（次の列） | ウィンドウ メッセージはフォーカスを奪いませんが、隠れている位置への操作は拒否されます。UI Automation は「自動的に元に戻される、限定的な一瞬の切り替え 1 回」の間、フォーカスを取ることがあります。キーを注入するのは、明示的に有効にするモードだけです。このモードはあなたのフォーカスとポインターを借り、既定では、直近 3 秒以内にマウスやキーボードに触れていた場合は拒否します。マウス クリックは決して注入しません | あなたの画面上の 1 つのウィンドウの矩形、または要求された場合は画面全体 |
| [MXC 1.1.0 のセッション コンテナー](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/state-aware-rust.md)（Microsoft） | 新しい Windows アカウントで動く独立したセッション。そのウィンドウは、あなたのセッションからは「到達できず、見えない」 | 中のプログラムはウィンドウを開けます（「ウィンドウの作成、GDI、セッション独自のクリップボードはすべて動作する」。ただし、その[ワンショット ランナー](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/oneshot.md)は GUI アプリケーションを非対応としています）。ドキュメントには、それらのウィンドウを読み取ったりクリックしたりするツールの記載はありません | 「入力の注入だけがブロックされる」: `SendInput` は `ERROR_ACCESS_DENIED` を返します | ドキュメントに記載なし |

</details>

**他のツールのほうが合う場合。** agent-desktop、Asctrl、dsh-windows-parallel-mcp は、すでに開いているウィンドウを操作し、2 つ目の Windows セッションを必要とせず、Windows のエディションに関する制限も挙げていません。agent-desktop は ARM64、macOS、Linux でも動きます。ドキュメントによると、macOS VM（Apple シリコン搭載 Mac 上）、Linux コンテナー、ホスト型の Linux microVM で、エージェントに専用のデスクトップを与えることもできますが、いずれも Windows デスクトップではありません（[「Linux と Windows にはローカル プロバイダーがない」](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/sandboxes/index.mdx)）。Asctrl は別の PC を操作できます。MXC は computer use ツールではなく、コマンドのためのサンドボックスです。MXC のセッション コンテナーは新しい Windows アカウントで動きますが、Anode の seat はあなたとして動き、セキュリティ サンドボックスではありません。MXC の [OS 対応ページ](https://github.com/microsoft/mxc/blob/v1.1.0/docs/backends/process-container/os-version-support.md)には、セッション分離が使えるビルドとして 26100.9550（Windows 11 24H2）、26200.9550（25H2）、26300.9550（26H2）、28000.3086（26H1）以降、つまり 2026 年 9 月 22 日のプレビュー更新が挙げられています。また、[その後のページ](https://github.com/microsoft/mxc/blob/df29980a3202f0c4c14cc75c0e188b5965d284fd/docs/backends/isolation-session/availability.md)には、それでも Windows がこの機能をオフのままにすることがあると書かれています。Anode は Windows Home では動かず、エージェントは 1 つの seat を交代で使います。BgDesk は同じ種類のセッションを使い、複数のエージェントが同時に作業できます（[どれをいつ使うか](docs/COMPARISON.md)）。

## インストール

**必要なもの:** Windows 10/11 **Pro、Enterprise、Education** のいずれか、またはリモート デスクトップ ホストを備えた Windows Server。リリースの対象は **x64** で、ARM64 は検証していません。**Windows Home には対応していません。** リリース ビルドには .NET が含まれているため、SDK やランタイムは不要です。ViGEmBus はオプションです。

通常の PowerShell ターミナルで実行します。

```powershell
Invoke-WebRequest -UseBasicParsing https://github.com/skulitom/Anode/releases/latest/download/install.ps1 -OutFile install.ps1
# 実行する前に install.ps1 の内容を確認できます。
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

インストーラーは、リリース アーカイブの SHA-256 チェックサムを検証し、`%LOCALAPPDATA%\Programs\Anode` にインストールして、そのフォルダーをユーザーの PATH に追加します。さらに、スタート メニュー（ここから開くとビューアーが表示されます）と「インストールされているアプリ」（ここからアンインストールできます）に **Anode** を追加します。終わったら、**新しいターミナルを開いてください**。PC のセットアップとエージェントへの登録は、以下の別の手順です。

ポータブル版がよい場合は、[ZIP をダウンロード](https://github.com/skulitom/Anode/releases/latest/download/anode-windows-x64.zip)してフォルダー全体を展開し、`anode` の代わりに `.\anode.exe` を使ってください。現在のビルドには署名がないため、Windows が SmartScreen の警告を表示することがあります。[インストール先の変更、オフライン インストール、更新、削除 →](docs/INSTALL.md)

### その他のインストール方法

以下の 4 つの方法でも、後述の `anode setup` を一度実行する必要があります。プラグインを使う場合、Claude Code については `anode configure` は不要です。

- **winget:** `winget install skulitom.Anode`。`winget upgrade skulitom.Anode` の前に、`anode quit` を実行し、Anode を使っている MCP クライアントを閉じてください。
- **Scoop:** `scoop bucket add anode https://github.com/skulitom/Anode` を実行してから、`scoop install anode/anode` を実行します。`scoop update anode` の前に、`anode quit` を実行し、Anode を使っている MCP クライアントを閉じてください。
- **Claude Code プラグイン:** `anode` がすでに PATH にある状態で（上記のインストーラー、winget、Scoop のいずれかを使用）、Claude Code の中で `/plugin marketplace add skulitom/Anode`、続けて `/plugin install anode@anode` を実行します。MCP サーバーと `anode-desktop` スキルを登録しますが、`anode.exe` はインストールしません。プラグインと `anode configure claude` は、両方ではなくどちらか一方を使ってください。[Claude Code](docs/CONNECTING-AGENTS.md#1-claude-code) をご覧ください。
- **スキルのみ（Agent Skills を読み込むすべてのエージェント向け）:** `npx skills add skulitom/Anode` で、`anode-desktop` スキルをプロジェクトに追加できます。2026 年 11 月 16 日に skills 1.8.1 を使い、`npx skills add skulitom/Anode --skill anode-desktop --agent claude-code -y` で確認したところ、プロジェクト フォルダーに `.claude/skills/anode-desktop` と `skills-lock.json` が書き込まれました。このスキルは、Anode が適している場面と、あなたの同意を得たうえで、バージョンを固定しハッシュを検証するコマンドでインストールする方法をエージェントに伝えます。`anode.exe` のインストールや MCP サーバーの登録は行いません。`anode configure` は、同じスキルを Claude Code と Codex にすでにインストールします。そのため、この方法は、他のエージェントで使う場合や、1 つのプロジェクト内にコピーを置く場合のためのものです。

## セットアップと接続

```powershell
anode doctor | Out-Host           # 前提条件を報告。変更は行わない
anode setup | Out-Host            # 管理者の確認が 1 回、PC ごとに一度だけ
anode configure | Out-Host        # インストール済みの Codex / Claude Code の CLI を検出
```

`setup` は、リモート デスクトップと子セッションを有効にします。ファイアウォールの規則は追加しませんが、リモート デスクトップ サービスを再起動し、既存の RDP セッションを切断することがあります。[変更内容の詳細](docs/SECURITY.md#what-anode-setup-changes)をご覧ください。

`configure` は、クライアントの設定をバックアップし、Anode を絶対パスで登録し、ツールのタイムアウトを 420 秒に設定して、エージェントが自動的に見つけられる `anode-desktop` スキルをインストールします。クライアントを 1 つだけ選ぶには `anode configure codex` または `anode configure claude` を使い、MCP の登録だけを行うには `--no-skill` を付けます。Claude Code プラグインをインストールした場合は、Claude Code に Anode とスキルがすでに登録されているので、`anode configure` は不要です。Codex だけを追加するには `anode configure codex` を実行します。ツールを読み込むために、**エージェントのセッションを再起動してください**。Claude Desktop: [設定に Anode を追加する](docs/CONNECTING-AGENTS.md#claude-desktop)。VS Code、Cursor、その他のクライアント: [エージェントの接続](docs/CONNECTING-AGENTS.md#3-any-other-mcp-client)。

## 試してみる

バックグラウンドの seat を起動して確認します。

```powershell
anode start --hidden | Out-Host
anode capabilities | Out-Host
```

Windows Hello や PIN でのサインインのために自動ログインできない場合は、Anode のトレイ アイコン（またはビューアーのヘッダー）から **Sign in…**（サインイン）を選ぶと、Windows の資格情報ダイアログが開きます。Anode の起動時に `anode start --sign-in` を使うこともできます。[サインインのトラブルシューティング](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time)をご覧ください。

次に、エージェントに頼みます。

> Anode を使ってバックグラウンドの seat でメモ帳を開き、"Hello from Anode" と入力して、スクリーンショットを見せてください。ビューアーは非表示のままにし、私のメインのデスクトップは空けておいてください。

または、CLI で操作します。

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

PowerShell をお使いの方へ: 出力を `Out-Host`（または `Out-String`）にパイプすると、PowerShell はこの GUI 実行ファイルの終了を待ち、その出力を表示します。スクリプトでは、各コマンドの後に `$LASTEXITCODE` を確認してください。

## エージェント向け

ネイティブの Windows GUI の自動化や、ユーザーのメインのデスクトップを空けておくべき、画面表示ありのアプリやブラウザーのテストには、Anode を優先してください。それ以外の場合は、直接の API、ファイル ツール、ヘッドレス テストを使ってください。セットアップなしで読めるガイダンスを得るには、`anode_guide` を呼び出すか、`anode guide --json` を実行します。`seat_status` が何かを起動することはありません。デスクトップでの作業の前に、`action: "acquire"` を指定して `seat_lease` を呼び出してください。必要に応じて非表示の seat を起動し、別のエージェントが作業している間は順番を待ちます。デスクトップ操作のたびにリースは維持されるので、更新が必要なのは 120 秒を超えて間が空くときだけです。終わったら解放してください。MCP プロンプト `desktop_test` が一連の流れを案内します。`anode configure` の後なら Claude Code で `/mcp__anode__desktop_test` を使い、プラグインの場合は `/` を入力して `desktop_test` を検索します。[エージェント ガイド](docs/FOR-AGENTS.md)、[ポータブル スキル](skills/anode-desktop/SKILL.md)、[llms.txt ドキュメント索引](llms.txt)をご覧ください。

## 仕組み

```mermaid
flowchart LR
  subgraph yours["あなたのセッション: あなたのマウス、キーボード、アプリ"]
    agent["Claude Code / Codex / 任意の MCP クライアント"] -- "MCP (stdio)" --> mcp["anode mcp"]
    mcp -- "名前付きパイプ" --> daemon["Anode デーモン<br/>ビューアー + 停止ボタン"]
  end
  subgraph seat["seat: バックグラウンドの Windows 子セッション"]
    host["seat ホスト<br/>スクリーンショット、入力、UI Automation、コマンド ジョブ"] --> apps["アプリ、ブラウザー、ビルド、ゲーム"]
  end
  daemon -- "名前付きパイプ" --> host
```

## ドキュメント

| やりたいこと | ここから |
| --- | --- |
| インストール、更新、アンインストール | [インストール ガイド](docs/INSTALL.md) |
| Codex、Claude Code、Claude Desktop、VS Code、Cursor を接続する | [エージェントの接続](docs/CONNECTING-AGENTS.md) |
| 複数のエージェントでデスクトップを共有する | [1 つの seat の共有](docs/SHARING-A-SEAT.md): 順番待ち、リースが終わる条件、次のセッションを待たせる原因、ファイルとしてのスクリーンショット、最小のディスプレイ。完全な規則は[複数のエージェントとリース](docs/MULTI-AGENT.md)にあります |
| エージェントが Anode を見つけて選べるようにする | [エージェント ガイド](docs/FOR-AGENTS.md) |
| Anode と他のツールのどちらが合うかを決める | [どれをいつ使うか](docs/COMPARISON.md): Windows-MCP、Cua Driver、Slipwing、Sidehand、Desktop Commander、Windows 365 for Agents |
| Windows-MCP がクリックしている間も PC を使い続ける | [seat で Windows-MCP を実行する](docs/WINDOWS-MCP.md): エージェントのクリックと入力は seat の中に留まり、制御ゲートは作動しないはずです（PC の前に誰もいない状態で計測） |
| 実例に沿って進める | [Claude Code でデスクトップ アプリをテストする](docs/GUIDE-DESKTOP-APP.md)、[Web フォームに入力する](docs/GUIDE-WEB-FORM.md)、[Android アプリを確認する](docs/GUIDE-ANDROID.md) |
| アプリの実行、ビューアーの操作、ゲームパッドの使用 | [使用ガイド](docs/USAGE.md) |
| CLI のコマンドやオプションを調べる | [コマンド リファレンス](docs/USAGE.md#command-reference) |
| ネイティブ アプリとブラウザーをテストする | [開発とテスト](docs/DEVELOPMENT-TESTING.md) |
| 別の解像度と拡大率でアプリをテストする | [別のディスプレイ設定でのテスト](docs/DISPLAYS.md) |
| Android アプリをテストする、または自分のアカウントで Web コンソールを使う | [Android アプリと Web コンソール](docs/ANDROID.md) |
| 完成した例を見る | [Claude Code + Steam](https://github.com/skulitom/Anode/blob/main/examples/claude-code/README.md)、[開発テストで使う、画面表示ありの Playwright フィクスチャ](https://github.com/skulitom/Anode/blob/main/examples/development/browser-check.cjs) |
| ウィンドウとアクセシビリティ対応のコントロールを調べる | [デスクトップ ツール](docs/DESKTOP-TOOLS.md) |
| 権限と分離を理解する | [セキュリティ](docs/SECURITY.md) |
| Anode が扱うデータを知る | [プライバシー](docs/PRIVACY.md) |
| 起動、サインイン、キャプチャの問題を診断する | [トラブルシューティング](docs/TROUBLESHOOTING.md) |
| クライアントを統合する | [MCP と名前付きパイプのプロトコル](docs/PROTOCOL.md) |
| 実装を理解する | [アーキテクチャ](docs/ARCHITECTURE.md) |
| 所有者としてディレクトリ サイトに掲載情報を公開する | [公開ガイド](docs/PUBLISHING.md) |

## 知っておくべき制限

- seat は 1 台の PC で同時に 1 つだけです。エージェントと CLI クライアントは、それを共有して交代で使います。
- Windows Home や macOS、またはセキュリティ サンドボックスが必要な場合には向きません。代わりに何を使うかは、[どれをいつ使うか](docs/COMPARISON.md)に書いてあります。
- ファイル、アカウント、ネットワーク ポート、単一インスタンスのアプリは共有されます。Steam のゲームは、あなたのデスクトップにある Steam クライアントを使って seat で動きます。クライアントはデスクトップに残り、オーバーレイと Steam 入力は使えません。他の単一インスタンスのアプリは、すでにメインのセッションで動いていることがあります。ブラウザーのテストには、別のブラウザー プロファイルを使ってください。seat は 2 つ目のサインインなので、デスクトップ上のアプリの中にはそれに反応するものがあります。TeamViewer は seat が止まるまでサインアウトし、Raycast は終了します（[既知の例](docs/TROUBLESHOOTING.md#starting-a-seat-signs-an-app-out-or-closes-it-on-your-desktop)）。
- キャプチャと入力は、Windows とアプリに左右されます。`anode capabilities` で確認してください。seat が接続されているだけでは、スクリーンショットや入力が機能する証明にはなりません。
- 保護された動画と排他的フルスクリーンは、キャプチャできないことがあります。[HidHide](https://github.com/nefarius/HidHide/releases) がない場合、仮想ゲームパッドの入力は、メインのデスクトップのゲームにも届きます。

## プライバシー ポリシー

Anode は、メンテナーに何も送信しません。ランタイムには、テレメトリ、更新の確認、リモート エンドポイントのいずれもありません。スクリーンショットと UI のテキストは、それを要求した MCP クライアントまたは CLI にだけ渡されます。そのクライアントが、モデル プロバイダーに送信することはあります。[プライバシー ポリシー](docs/PRIVACY.md)をお読みください。

## ビルドと貢献

**.NET 10 SDK** をインストールしてから、次を実行します。

```powershell
git clone https://github.com/skulitom/Anode.git
cd Anode
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1 -QuickTest -Package
```

実行ファイルとドキュメントは `dist` に、ダウンロード用のパッケージとチェックサムは `artifacts\release` に作られます。クイック チェックには seat は不要で、デスクトップへの入力も送りません。[貢献とリリースの手順](CONTRIBUTING.md)をご覧ください。

問題を見つけた場合は、[バグを報告](https://github.com/skulitom/Anode/issues/new?template=bug_report.yml)するか、[改善を提案](https://github.com/skulitom/Anode/issues/new?template=feature_request.yml)してください。

## ライセンス

Anode は [MIT ライセンス](LICENSE)の自由ソフトウェアであり、これからも変わりません。すべてのリリースとこのリポジトリのすべてのコードは、企業内での利用も含め、誰でも無料で使用、変更、配布できます。

**仕事で Anode を使っていますか？** オプションの **Anode Business ライセンス**（Anode Business licence）は、開発者 1 人あたり年額 50 ポンドです（[Gumroad で購入](https://skulitom.gumroad.com/l/anode-business)）。何かの機能が解放されるわけではなく、MIT ライセンスの条件も変わりません。Anode を使うために必要になることは決してありません。含まれるものは次のとおりです。

- 調達とコンプライアンスのための、ライセンスの記録（条件と、対象の開発者数を記した領収書）と請求書
- 優先的な確認: ライセンスの確認後、タイトルが `[business]` で始まる issue を最初に確認します。ライセンスの確認は、メールで非公開で行えます（ベスト エフォートであり、サービス レベルの保証はありません。方法は条件に記載しています）。

よろしければ、先に [Business ライセンスの条件](docs/BUSINESS-LICENCE.md)をお読みください。ライセンスに関する質問は [issue](https://github.com/skulitom/Anode/issues/new) で歓迎します。タイトルに "licensing" と入れてください。issue は公開されるので、ライセンス キーや非公開の情報は決して書き込まないでください。

## 姉妹ツール

Anode は、同じ作者による、無料で MIT ライセンスのエージェント向けツール 5 つのうちの 1 つです。どれも MCP サーバーとしてローカルで動きます。

- [Pixelbolt](https://github.com/skulitom/Pixelbolt): 編集可能な JSON レシピからピクセル アートとスプライト アニメーションを作り、スプライト シート、アトラス、アニメーション PNG、GIF として書き出します。
- [Cutbolt](https://github.com/skulitom/Cutbolt): 正確なタイムライン、字幕、レンダリングを備えた動画編集エンジンです。
- [Inkbolt](https://github.com/skulitom/Inkbolt): 図やイラストのための、ベクター画像とラスター画像の編集ツールです。SVG の読み込みと、SVG と PDF の書き出しに対応しています。
- [Nestbolt](https://github.com/skulitom/Nestbolt): レーザー、CNC、プラズマ、ウォータージェットでの切断のために、板材に部品を 2D で配置（ネスティング）します。[ブラウザー](https://skulitom.github.io/Nestbolt/)でも使えます。

## クレジットとライセンス

ドキュメント化されている Windows の[子セッション](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions)、[リモート デスクトップ ActiveX コントロール](https://learn.microsoft.com/en-us/windows/win32/termserv/remote-desktop-activex-control)、[タスク スケジューラ](https://learn.microsoft.com/en-us/windows/win32/api/taskschd/nf-taskschd-iregisteredtask-runex)を基盤としています。オプションのゲームパッド対応には [ViGEmBus](https://github.com/nefarius/ViGEmBus) を使い、[HidHide](https://github.com/nefarius/HidHide) が仮想コントローラーを seat の中に留めます。関連プロジェクト: [Cathode](https://github.com/skulitom/CathodeDisplay)、[LibreAutomate](https://github.com/qgindi/LibreAutomate)、[BetterGI](https://github.com/babalae/better-genshin-impact)。

[MIT ライセンス](LICENSE)。
