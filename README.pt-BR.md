# <img src="assets/anode.svg" width="36" height="36" alt=""> Anode — computer use em segundo plano no Windows para Claude Code e Codex

[English](https://github.com/skulitom/Anode/blob/main/README.md) · [简体中文](https://github.com/skulitom/Anode/blob/main/README.zh-CN.md) · [日本語](https://github.com/skulitom/Anode/blob/main/README.ja.md) · [한국어](https://github.com/skulitom/Anode/blob/main/README.ko.md) · [Español](https://github.com/skulitom/Anode/blob/main/README.es.md) · Português (Brasil)

> Esta é uma tradução completa do README em inglês, feita a partir da versão de 22 de dezembro de 2026. Se houver diferenças, vale o [README em inglês](https://github.com/skulitom/Anode/blob/main/README.md). Os documentos e as páginas de comparação indicados nos links estão em inglês.

**Agentes de computer use que operam a sua área de trabalho do Windows podem tomar conta do seu mouse e do seu teclado; o Anode dá a eles uma área de trabalho própria.** O Anode é um servidor MCP e uma ferramenta de linha de comando (CLI) para Windows, feitos para computer use (um agente de IA operando a interface do PC) em segundo plano, testes isolados de interface gráfica e automação de interfaces. O Claude Code, o Codex ou outro cliente MCP local (stdio) recebe uma sessão interativa separada do Windows, com tela, ponteiro e foco de teclado próprios, chamada *seat*. Se você a vê ou não é definido quando o próprio Anode inicia: se o seu agente inicia o Anode via MCP, ou se você o inicia com `anode start --hidden`, o seat fica oculto; se você o inicia com `anode start` ou `anode up`, o visualizador dele se abre. `anode show` abre o visualizador mais tarde. O agente opera ali aplicativos nativos e navegadores com janela visível (headed) usando as ferramentas do Anode, e faz capturas de tela enquanto você continua trabalhando na sua sessão. O Anode não altera o computer use integrado do Claude nem o do Codex: em vez disso, o agente trabalha com as ferramentas MCP do Anode.

**Enquanto o agente trabalha no seat oculto, nenhuma borda de captura aparece na sua tela, o seu aplicativo mantém o foco do teclado e o seu mouse continua sendo seu:** os cliques, as teclas e as capturas dele acontecem todos no seat.

**Os limites, logo de início:** Windows 10/11 Pro, Enterprise ou Education, ou Windows Server com um host de Área de Trabalho Remota, em x64; não funciona no Windows Home, no macOS nem no Linux. O seat é uma segunda sessão do Windows conectada com o seu usuário, com os seus arquivos, a sua conta e a sua rede, portanto não é um sandbox. Há um seat por PC de cada vez, e os agentes se revezam nele. Se você entra no Windows apenas com um PIN ou com o Windows Hello, o seat precisa da sua senha do Windows: você mesmo a digita em uma caixa de diálogo do Windows, o que um agente não pode fazer, e o Windows a pede de novo a cada reconexão (Reconnect) e pode pedi-la quando você criar outro seat ([entrada no Windows](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time)).

![Um agente clicando na Calculadora e marcando uma tarefa em um aplicativo web de exemplo, dentro do seat em segundo plano do Anode](assets/demo.gif)

<sub>Gravado dentro do seat com o Anode 0.11.0, a partir de chamadas reais de ferramentas MCP. O tempo ocioso entre as chamadas foi cortado, e os nove cliques, que levaram 0,4 s, aparecem quatro vezes mais lentos.</sub>

[![Release](https://img.shields.io/github/v/release/skulitom/Anode)](https://github.com/skulitom/Anode/releases/latest)
[![Windows build](https://github.com/skulitom/Anode/actions/workflows/build.yml/badge.svg)](https://github.com/skulitom/Anode/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

- **Para quem é:** desenvolvedores no Windows que deixam um agente de IA testar seus aplicativos desktop, páginas no navegador ou aplicativos Android, ou fazer outras tarefas em programas reais do Windows, enquanto continuam usando o mesmo PC; e quem executa vários agentes que se revezam em uma única área de trabalho em segundo plano.
- **Use quando** um agente precisar clicar, digitar, ler controles e fazer capturas de tela em aplicativos nativos ou em um navegador com janela visível, sem tomar conta do seu mouse, do seu teclado ou da sua tela.
- **Não use quando** você estiver no Windows Home ou no macOS, quando precisar de um sandbox de segurança (o seat roda com o seu usuário, com os seus arquivos e a sua rede) ou quando a tarefa não precisar de área de trabalho nenhuma: uma API, um shell ou um teste de navegador headless é mais simples. [Quando usar cada um](docs/COMPARISON.md) compara as alternativas.
- **Em comparação com** BgDesk, Windows-MCP, Desktop Touch MCP, windows-computer-use-mcp e Terminator, quanto a se o agente move o seu ponteiro real, com os resultados medidos do Anode: [comparação de ferramentas de automação da área de trabalho do Windows para agentes de IA](https://skulitom.github.io/Anode/compare/windows-desktop-automation-for-ai-agents/) (verificado em 24 de outubro de 2026; Slipwing e Sidehand foram acrescentados em 2 de dezembro de 2026, a partir dos READMEs deles).
- **Usa o Windows-MCP?** Desde a versão 0.8.8, o mecanismo de controle dele (control gate) pausa o agente enquanto você usa o seu próprio mouse ou teclado. Execute-o dentro do seat, para que a sua entrada fique na sua própria sessão: [Windows-MCP em segundo plano](https://skulitom.github.io/Anode/compare/windows-mcp-in-the-background/) (testado em 22 de outubro de 2026 sem ninguém no PC: 13 chamadas de ferramentas, nenhuma pausa, e o ponteiro do PC não se moveu em nenhum momento; ainda não medido com alguém trabalhando).
- **Usa o computer use do Codex, do Claude, do GitHub Copilot, do agent-desktop ou do Cua Driver?** Segundo a própria documentação deles, o Codex toma conta do seu ponteiro e do primeiro plano no Windows, o Claude oculta as suas outras janelas enquanto trabalha ali (o modo em segundo plano dele é só para macOS), e o aplicativo do Copilot, o agent-desktop e o Cua Driver trabalham em segundo plano quando podem, na sua própria sessão. Como isso se compara com o seat do Anode: [computer use com IA em segundo plano no Windows](https://skulitom.github.io/Anode/compare/windows-computer-use-in-the-background/) (verificado em 6 de novembro de 2026; os demais, com base na documentação deles, não executados por nós). Uma sessão separada em comparação com o agent-desktop, o Asctrl, o dsh-windows-parallel-mcp e os contêineres de sessão da Microsoft: [o que uma sessão separada do Windows acrescenta](#o-que-uma-sessão-separada-do-windows-acrescenta) (29 de novembro de 2026, com base na documentação e no código deles, nenhum executado por nós).
- **Usa o Claude Code?** Segundo a documentação dele, o computer use da própria CLI não está disponível no Windows. Com o servidor MCP do Anode, o Claude Code em modo headless compilou um aplicativo Windows Forms, iniciou-o no seat, encontrou ali um total errado, corrigiu o código-fonte, recompilou e verificou de novo em 5 de 6 execuções, e o aplicativo nunca teve uma janela nem o primeiro plano na área de trabalho do próprio PC: [computer use em segundo plano no Windows para o Claude Code](https://skulitom.github.io/Anode/compare/claude-code-background-computer-use-windows/) (testado em 15 de novembro de 2026 com o Claude Code 2.1.325 e o Anode 0.11.4; na execução que parou, a nossa própria lista de permissões recusou uma ferramenta; um aplicativo pequeno, seis execuções).
- **Usa o Codex ou o Orca e recebeu a recomendação de usar uma máquina virtual?** Segundo a documentação da OpenAI, o computer use do Codex no Windows não consegue trabalhar em segundo plano, e ela sugere uma máquina virtual Windows; os documentos de design dos contêineres de sessão MXC da Microsoft dizem que a entrada sintética é bloqueada neles, e o Agent Workspace ainda está em versão prévia privada. Como registrar o Anode no Codex em vez disso, e quando uma máquina virtual, o Windows Sandbox ou o MXC ainda é a melhor escolha: [computer use em segundo plano no Windows sem máquina virtual](https://skulitom.github.io/Anode/compare/background-computer-use-windows-without-vm/) (verificado em 19 de novembro de 2026; Codex, Orca e MXC com base na documentação deles, não executados por nós). Para adicionar o Anode ao Orca: [passos com base na documentação do Orca](docs/CONNECTING-AGENTS.md#orca) (21 de dezembro de 2026, não testados por nós).

## Instalação em 3 comandos

**Antes de começar:** o Anode precisa do Windows 10/11 Pro, Enterprise ou Education (não Home) em x64, e de direitos de administrador uma única vez, para `anode setup`. Em um PC de trabalho gerenciado, uma política que bloqueie programas não assinados ou que mantenha a Área de Trabalho Remota desativada vai impedir o uso; [veja exatamente o que `anode setup` altera](docs/SECURITY.md#what-anode-setup-changes).

No PowerShell, execute a primeira linha e depois abra um **novo terminal** para as duas seguintes:

```powershell
iwr -UseBasicParsing https://github.com/skulitom/Anode/releases/latest/download/install.ps1 -OutFile install.ps1; powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
anode setup | Out-Host       # em um terminal NOVO: um pedido de administrador, uma vez por máquina
anode configure | Out-Host   # registra o Anode nas CLIs do Claude Code e/ou do Codex que estiverem no seu PATH
```

`anode setup` pode reiniciar os Serviços de Área de Trabalho Remota, o que desconecta qualquer sessão de Área de Trabalho Remota aberta neste PC, então execute-o diretamente na própria máquina. Se você entra no Windows apenas com um PIN ou com o Windows Hello, o seat precisa da sua senha do Windows para entrar, e o Windows pode pedi-la de novo quando você criar outro seat: veja [entrada no Windows](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time).

Reinicie a sessão do seu agente e peça:

> Use o Anode para abrir o Bloco de Notas no seat em segundo plano, digite "Hello from Anode" e me mostre uma captura de tela. Mantenha o visualizador oculto e deixe a minha área de trabalho principal livre.

Veja [Instalação](#instalação) para locais personalizados e instalação offline, ou [outras formas de instalar](#outras-formas-de-instalar) para winget, Scoop e o plugin do Claude Code.

**Bom saber:** o seat é uma sessão filha do Windows que roda com o seu usuário: isolamento da área de trabalho, não um sandbox de segurança. **Ctrl+Alt+Shift+K** o encerra (se outro programa estiver usando esse atalho, use **Stop seat** no visualizador ou `anode kill`). Compilações não assinadas podem acionar o SmartScreen. Sem telemetria.

## O que dá para fazer com ele?

- **Desenvolver e testar aplicativos:** execute compilações e servidores locais, colete a saída de comandos, inspecione controles nativos, teste formulários no navegador e faça capturas de tela na área de trabalho em segundo plano.
- **Dar uma área de trabalho a um agente:** 41 ferramentas MCP para orientação, capturas de tela, áudio, entrada de mouse e teclado, acessibilidade, esperas de interface, mudanças de tela, emuladores Android, abertura de aplicativos e jobs de comandos canceláveis.
- **Acompanhar ou parar:** `anode show` abre o visualizador e `anode hide` o fecha. **Ctrl+Alt+Shift+K** ou `anode kill` encerra a sessão do seat e fecha todos os aplicativos nele, inclusive com trabalho não salvo.
- **Automatizar jogos:** suporte opcional a um controle virtual de Xbox 360 por meio do ViGEmBus, mantido dentro do seat pelo HidHide para que você possa jogar os seus próprios jogos enquanto isso.
- **Coordenar vários agentes:** reservas (leases) exclusivas da área de trabalho e jobs de comandos separados por agente. Os agentes compartilham um seat e se revezam; veja [vários agentes](docs/MULTI-AGENT.md).
- **Ouvir e reproduzir som:** com `--audio`, definido quando o Anode inicia, os agentes podem gravar o que toca no seat, como um navegador ou um jogo, e reproduzir clipes curtos WAV PCM de 16 bits. Isso também envia o som do seat para os seus alto-falantes. Veja [áudio](docs/AUDIO.md).
- **Testar outras telas:** os agentes mudam a resolução do seat e a escala do Windows enquanto os aplicativos dele continuam rodando, de 640x480 a 8192x8192, inclusive em retrato, nos níveis de escala do Windows de 100% a 500%; o Anode restaura a tela inicial quando eles terminam e informa o que o Windows realmente aplicou. Veja [testar outras telas](docs/DISPLAYS.md).
- **Testar aplicativos Android e usar consoles web:** os agentes iniciam os seus AVDs em modo somente leitura em um emulador no seat, os controlam por adb, abrem ali o Android Studio com um perfil próprio e abrem consoles web como o Google Play Console em um perfil de navegador do seat no qual você faz login (os sites podem pedir que você faça login de novo). Veja [aplicativos Android e consoles web](docs/ANDROID.md).

**Em uso:** o [haltere](https://github.com/skulitom/haltere), projeto de pesquisa do autor em que o conectoma de uma mosca-das-frutas pilota um drone FPV em um simulador de corridas, executa o jogo, a captura e o controle virtual no seat do Anode. Com o HidHide instalado, o Anode mantém o controle dentro do seat (o haltere verifica `anode gamepad state`), então os voos continuam enquanto o usuário joga na área de trabalho principal. Veja [a configuração do jogo no haltere](https://github.com/skulitom/haltere/blob/main/docs/liftoff_setup.md).

O seat é uma *sessão filha* do Windows (child session): uma segunda sessão da sua própria conta, criada pelo recurso de Área de Trabalho Remota em loopback que já vem no Windows. Ele tem ponteiro e foco próprios; adicionar um monitor virtual à sua sessão atual não oferece isso. O seat roda com o seu usuário do Windows e compartilha os seus arquivos, a sua conta e a sua rede. **Isto é isolamento da área de trabalho, não um sandbox de segurança.** Os controles virtuais só ficam restritos ao seat com o HidHide instalado. Veja [segurança e isolamento](docs/SECURITY.md).

### O que uma sessão separada do Windows acrescenta

Você precisa de uma sessão separada (ou de outro PC, ou de uma máquina virtual) quando quer continuar trabalhando enquanto um agente usa um aplicativo que não tem controles utilizáveis nem aceita mensagens de janela, ou executa um passo que precisa de foco, teclas ou ponteiro reais. Caso contrário, uma ferramenta na sua própria sessão pode bastar. A tabela vem da documentação e das descrições de ferramentas de cada projeto na versão indicada, e do código dele onde isso está dito (lidos em 29 de novembro de 2026). Nós fazemos o Anode e não executamos nenhum dos outros. A linha do Anode também vem da documentação dele; as execuções medidas estão nos links do início. Os trechos entre aspas na tabela e no parágrafo depois dela foram traduzidos do inglês.

<details>
<summary>A tabela: Anode, agent-desktop, Asctrl, dsh-windows-parallel-mcp e MXC, com base na documentação e no código deles</summary>

| | Onde o aplicativo roda | Uma janela sem controles legíveis (um jogo, um canvas) | Entrada que precisa de foco real ou do ponteiro | Capturas de tela |
| --- | --- | --- | --- | --- |
| **Anode 0.11.5** (o nosso) | Uma segunda sessão do Windows, conectada com o seu usuário | Capturas de tela, o ponteiro do seat e as teclas dele ([limites](docs/DESKTOP-TOOLS.md#limits-to-expect)) | O seat tem ponteiro, foco e fila de entrada próprios. Não serve para avisos do UAC, telas seguras de entrada nem janelas com privilégios elevados ([quando a entrada falha](docs/TROUBLESHOOTING.md#capture-works-but-focus-and-input-do-not)) | A área de trabalho do seat, mas não [tela cheia exclusiva nem vídeo protegido](docs/TROUBLESHOOTING.md#the-game-shows-a-black-screen-in-the-viewer); [a captura com o visualizador oculto também pode falhar](docs/TROUBLESHOOTING.md#hidden-viewer-capture-fails) |
| [agent-desktop 1.3.1](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/platforms/windows.mdx) | A sua sessão | Ele ["não consegue ver uma interface que não publica uma árvore de acessibilidade"](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/index.mdx). Com `--headed`, os comandos de ponteiro dele aceitam coordenadas de tela. Um aplicativo Chromium ou Electron iniciado por ele pode ser controlado via DevTools pelo [agent-browser](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/guides/chromium-and-electron.mdx) | Cliques, valores e rolagem em um controle que ele consegue ler não tomam o foco nem movem o cursor. Comandos de ponteiro, cliques com o botão direito e teclas digitadas (`type`) precisam de [`--headed`](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/guides/headed-mode.mdx), que permite a ele "tomar o foco, mover o cursor real e sintetizar teclas e eventos de ponteiro". [`focus-window`](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/commands/app-window.mdx), que toma o seu primeiro plano, e pressionamentos de tecla (`press`) enviados à janela da frente não precisam de nenhuma opção | A janela de um aplicativo ou uma tela |
| [Asctrl 0.3.0](https://github.com/yalosaws/Asctrl/blob/v0.3.0/README.md) | A sua sessão, ou a de outro PC por meio de um relay hospedado por você | OCR e coordenadas: ["páginas web, jogos, canvas e coordenadas simples recebem um clique de mouse real"](https://github.com/yalosaws/Asctrl/blob/v0.3.0/src/console/mcp-server.ts#L367-L368), com a janela trazida para a frente antes | O mouse e o teclado reais, depois que os seus ficam parados por um segundo ([segundo o código](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/mod.rs#L342-L380), por padrão ele espera até 20 s, depois não faz nada e avisa). Já um clique simples em um controle de um programa comum passa pelo UI Automation: "o ponteiro do usuário fica onde está", e [segundo o código](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/pointer.rs#L88-L92) a janela dele vem para a frente, a menos que você esteja usando o mouse ou o teclado ou que o agente peça `mode: direct`. Definir um valor não toma o foco quando o campo o aceita diretamente, e as páginas no navegador próprio dele, no seu com a extensão dele e nos aplicativos Electron que ele inicia não precisam de mouse | A tela ou uma janela; capturar uma janela pode trazê-la para a frente ([segundo o código](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/look.rs#L95-L118)) |
| [dsh-windows-parallel-mcp 0.8.2](https://github.com/drscrewdriver/dsh-windows-parallel-mcp/blob/v0.8.2/README.md) | A sua sessão | Uma mensagem de janela, quando a janela a aceita. Caso contrário, recusa com um código (["Sem OCR / Set-of-Marks / alternativa por pixels"](https://github.com/drscrewdriver/dsh-windows-parallel-mcp/blob/v0.8.2/README.md#what-it-does-not-do)), a menos que você permita digitar nela (próxima coluna) | Mensagens de janela não tomam o foco, mas um ponto encoberto é recusado. O UI Automation pode tomar o foco por "um único lampejo limitado, revertido automaticamente". As teclas só são injetadas em um modo que precisa ser ativado, que toma emprestados o seu foco e o seu ponteiro e que, por padrão, se recusa a agir se você tocou no mouse ou no teclado nos últimos 3 s. Cliques de mouse nunca são injetados | O retângulo de uma janela na sua tela, ou a tela inteira quando pedido |
| [Contêiner de sessão do MXC 1.1.0](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/state-aware-rust.md) (Microsoft) | Uma sessão separada com uma conta nova do Windows; as janelas dela são "inalcançáveis e invisíveis" a partir da sua | Um programa ali pode abrir janelas ("criação de janelas, GDI e a área de transferência da própria sessão funcionam"; o [executor de uso único](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/oneshot.md) dele lista aplicativos com interface gráfica como não compatíveis). A documentação não descreve nenhuma ferramenta que as leia ou clique nelas | "só a injeção de entrada é bloqueada": `SendInput` retorna `ERROR_ACCESS_DENIED` | A documentação não descreve nenhuma |

</details>

**Quando outro se encaixa melhor.** O agent-desktop, o Asctrl e o dsh-windows-parallel-mcp agem sobre as janelas que você já tem abertas, não precisam de uma segunda sessão do Windows e não citam limite de edição do Windows. O agent-desktop também roda em ARM64, macOS e Linux, e a documentação dele dá a um agente uma área de trabalho própria em uma máquina virtual macOS (em um Mac com Apple Silicon), em um contêiner Linux ou em uma microVM Linux hospedada, nenhum deles uma área de trabalho do Windows (["Linux e Windows não têm provedor local"](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/sandboxes/index.mdx)). O Asctrl pode controlar outro PC. O MXC é um sandbox para comandos, e não uma ferramenta de computer use: o contêiner de sessão dele roda com uma conta nova do Windows, enquanto o seat do Anode roda com o seu usuário e não é um sandbox de segurança. A [página de compatibilidade do MXC com sistemas operacionais](https://github.com/microsoft/mxc/blob/v1.1.0/docs/backends/process-container/os-version-support.md) lista o isolamento de sessão a partir das compilações 26100.9550 (Windows 11 24H2), 26200.9550 (25H2), 26300.9550 (26H2) e 28000.3086 (26H1), as atualizações prévias de 22 de setembro de 2026, e [uma página posterior](https://github.com/microsoft/mxc/blob/df29980a3202f0c4c14cc75c0e188b5965d284fd/docs/backends/isolation-session/availability.md) diz que o Windows ainda pode deixá-lo desativado. O Anode não roda no Windows Home, e os agentes se revezam em um único seat; o BgDesk usa o mesmo tipo de sessão com vários agentes ao mesmo tempo ([quando usar cada um](docs/COMPARISON.md)).

## Instalação

**Requisitos:** Windows 10/11 **Pro, Enterprise ou Education**, ou Windows Server com um host de Área de Trabalho Remota. A versão publicada é para **x64**; ARM64 não foi validado. **O Windows Home não é compatível.** As versões publicadas incluem o .NET; você não precisa de SDK nem de runtime. O ViGEmBus é opcional.

Execute em um terminal comum do PowerShell:

```powershell
Invoke-WebRequest -UseBasicParsing https://github.com/skulitom/Anode/releases/latest/download/install.ps1 -OutFile install.ps1
# Você pode inspecionar o install.ps1 antes de executá-lo.
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

O instalador verifica a soma de verificação SHA-256 do arquivo publicado, instala em `%LOCALAPPDATA%\Programs\Anode`, adiciona essa pasta ao PATH do seu usuário e adiciona o **Anode** ao menu Iniciar, onde abri-lo mostra o visualizador, e a Aplicativos instalados, onde você pode desinstalá-lo. Depois, **abra um novo terminal**. A preparação da máquina e o registro nos agentes são etapas separadas, mais abaixo.

Prefere uma versão portátil? [Baixe o ZIP](https://github.com/skulitom/Anode/releases/latest/download/anode-windows-x64.zip), extraia a pasta inteira e use `.\anode.exe` no lugar de `anode`. Por enquanto, as compilações não são assinadas; o Windows pode mostrar um aviso do SmartScreen. [Locais personalizados, instalação offline, atualizações e remoção →](docs/INSTALL.md)

### Outras formas de instalar

Todas as quatro ainda precisam que você execute `anode setup` uma vez, mais abaixo; quem usa o plugin pula `anode configure` para o Claude Code.

- **winget:** `winget install skulitom.Anode`. Execute `anode quit` e feche os clientes MCP que usam o Anode antes de `winget upgrade skulitom.Anode`.
- **Scoop:** `scoop bucket add anode https://github.com/skulitom/Anode` e depois `scoop install anode/anode`. Execute `anode quit` e feche os clientes MCP que usam o Anode antes de `scoop update anode`.
- **Plugin do Claude Code:** com `anode` já no seu PATH (pelo instalador acima, pelo winget ou pelo Scoop), execute `/plugin marketplace add skulitom/Anode` e depois `/plugin install anode@anode` dentro do Claude Code. Ele registra o servidor MCP e a skill `anode-desktop`, mas não instala o `anode.exe`. Use o plugin ou `anode configure claude`, não os dois; veja [Claude Code](docs/CONNECTING-AGENTS.md#1-claude-code).
- **Só a skill, para qualquer agente que leia Agent Skills:** `npx skills add skulitom/Anode` adiciona a skill `anode-desktop` a um projeto. Verificado em 16 de novembro de 2026 com skills 1.8.1, como `npx skills add skulitom/Anode --skill anode-desktop --agent claude-code -y`: ele gravou `.claude/skills/anode-desktop` e um `skills-lock.json` na pasta do projeto. A skill diz ao agente quando o Anode é adequado e como instalá-lo, depois do seu sim, com comandos de versão fixa e hash verificado. Ela não instala o `anode.exe` nem registra o servidor MCP. `anode configure` já instala a mesma skill para o Claude Code e o Codex, então esta opção é para outros agentes e para manter uma cópia dentro de um único projeto.

## Configurar e conectar

```powershell
anode doctor | Out-Host           # informa os pré-requisitos; não altera nada
anode setup | Out-Host            # um pedido de administrador, uma vez por máquina
anode configure | Out-Host        # detecta as CLIs do Codex / Claude Code instaladas
```

`setup` ativa a Área de Trabalho Remota e as sessões filhas. Ele não adiciona regras de firewall, mas pode reiniciar os Serviços de Área de Trabalho Remota e desconectar sessões RDP existentes. [Veja exatamente o que muda](docs/SECURITY.md#what-anode-setup-changes).

`configure` faz backup das configurações dos clientes, registra o Anode pelo caminho absoluto, define um tempo limite de 420 segundos para as ferramentas e instala a skill `anode-desktop`, que os agentes conseguem descobrir. Use `anode configure codex` ou `anode configure claude` para escolher um só cliente, ou acrescente `--no-skill` para fazer apenas o registro MCP. Instalou o plugin do Claude Code? Ele já registra o Anode e a skill ali, então pule `anode configure`, ou execute `anode configure codex` para adicionar apenas o Codex. **Reinicie a sessão do seu agente** para carregar as ferramentas. Claude Desktop: [adicione o Anode à configuração dele](docs/CONNECTING-AGENTS.md#claude-desktop). VS Code, Cursor e outros clientes: [conectar agentes](docs/CONNECTING-AGENTS.md#3-any-other-mcp-client).

## Experimente

Inicie e verifique o seat em segundo plano:

```powershell
anode start --hidden | Out-Host
anode capabilities | Out-Host
```

Se a entrada com Windows Hello/PIN impedir o login automático, escolha **Sign in…** (entrar) no ícone do Anode na bandeja do sistema (ou no cabeçalho do visualizador) para abrir a caixa de diálogo de credenciais do Windows. Ao iniciar o Anode, você também pode usar `anode start --sign-in`. Veja [solução de problemas de entrada](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time).

Depois peça ao seu agente:

> Use o Anode para abrir o Bloco de Notas no seat em segundo plano, digite "Hello from Anode" e me mostre uma captura de tela. Mantenha o visualizador oculto e deixe a minha área de trabalho principal livre.

Ou trabalhe pela CLI:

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

Para quem usa PowerShell: enviar a saída por pipe para `Out-Host` (ou `Out-String`) faz o PowerShell esperar por este executável de interface gráfica e mostrar a saída dele. Scripts devem verificar `$LASTEXITCODE` depois de cada comando.

## Para agentes

Prefira o Anode para automação de interfaces nativas do Windows e para testes de aplicativos ou navegadores com janela visível que devam deixar livre a área de trabalho principal do usuário; nos demais casos, use APIs diretas, ferramentas de arquivos e testes headless. Chame `anode_guide` ou execute `anode guide --json` para obter orientação sem nenhuma configuração prévia. `seat_status` nunca inicia nada. Chame `seat_lease` com `action: "acquire"` antes de trabalhar na área de trabalho; ele inicia um seat oculto se necessário e espera na fila enquanto outro agente trabalha. Cada ação na área de trabalho mantém a reserva, então renove-a apenas em pausas de mais de 120 segundos, e libere-a ao terminar. O prompt MCP `desktop_test` guia por todo o processo: `/mcp__anode__desktop_test` no Claude Code depois de `anode configure`, ou digite `/` e procure `desktop_test` se usar o plugin. Veja [o guia para agentes](docs/FOR-AGENTS.md), a [skill portátil](skills/anode-desktop/SKILL.md) e o [índice da documentação llms.txt](llms.txt).

## Como funciona

```mermaid
flowchart LR
  subgraph yours["A sua sessão: seu mouse, seu teclado e seus aplicativos"]
    agent["Claude Code / Codex / qualquer cliente MCP"] -- "MCP (stdio)" --> mcp["anode mcp"]
    mcp -- "pipe nomeado" --> daemon["Daemon do Anode<br/>visualizador + botão de parar"]
  end
  subgraph seat["O seat: uma sessão filha do Windows em segundo plano"]
    host["host do seat<br/>capturas de tela, entrada, UI Automation, jobs de comandos"] --> apps["aplicativos, navegadores, compilações, jogos"]
  end
  daemon -- "pipe nomeado" --> host
```

## Documentação

| Eu quero… | Comece aqui |
| --- | --- |
| Instalar, atualizar ou desinstalar | [Guia de instalação](docs/INSTALL.md) |
| Conectar Codex, Claude Code, Claude Desktop, VS Code ou Cursor | [Conectar agentes](docs/CONNECTING-AGENTS.md) |
| Compartilhar a área de trabalho entre agentes | [Compartilhar um seat](docs/SHARING-A-SEAT.md): esperar na fila, o que encerra uma reserva, o que mantém a próxima sessão esperando, capturas de tela como arquivos, a menor tela; as regras completas em [vários agentes e reservas](docs/MULTI-AGENT.md) |
| Ajudar um agente a descobrir e escolher o Anode | [Guia para agentes](docs/FOR-AGENTS.md) |
| Decidir se o Anode ou outra ferramenta é mais adequada | [Quando usar cada um](docs/COMPARISON.md): Windows-MCP, Cua Driver, Slipwing, Sidehand, Desktop Commander, Windows 365 for Agents |
| Continuar usando o meu PC enquanto o Windows-MCP clica | [Executar o Windows-MCP no seat](docs/WINDOWS-MCP.md): os cliques e a digitação do agente ficam no seat, e o mecanismo de controle não deve ser acionado (medido sem ninguém no PC) |
| Seguir um exemplo passo a passo | [Testar um aplicativo desktop com o Claude Code](docs/GUIDE-DESKTOP-APP.md), [preencher um formulário web](docs/GUIDE-WEB-FORM.md), [verificar um aplicativo Android](docs/GUIDE-ANDROID.md) |
| Executar aplicativos, controlar o visualizador ou usar um controle de jogo | [Guia de uso](docs/USAGE.md) |
| Consultar um comando ou uma opção da CLI | [Referência de comandos](docs/USAGE.md#command-reference) |
| Testar aplicativos nativos e navegadores | [Desenvolvimento e testes](docs/DEVELOPMENT-TESTING.md) |
| Testar aplicativos em outras resoluções e escalas | [Testar outras telas](docs/DISPLAYS.md) |
| Testar aplicativos Android, ou trabalhar em consoles web com a minha conta | [Aplicativos Android e consoles web](docs/ANDROID.md) |
| Ver exemplos completos | [Claude Code + Steam](https://github.com/skulitom/Anode/blob/main/examples/claude-code/README.md), [fixture do Playwright com janela visível usada pelo teste de desenvolvimento](https://github.com/skulitom/Anode/blob/main/examples/development/browser-check.cjs) |
| Inspecionar janelas e controles acessíveis | [Ferramentas da área de trabalho](docs/DESKTOP-TOOLS.md) |
| Entender as permissões e o isolamento | [Segurança](docs/SECURITY.md) |
| Saber quais dados o Anode manipula | [Privacidade](docs/PRIVACY.md) |
| Diagnosticar problemas de inicialização, entrada ou captura | [Solução de problemas](docs/TROUBLESHOOTING.md) |
| Integrar um cliente | [Protocolo MCP e de pipe nomeado](docs/PROTOCOL.md) |
| Entender a implementação | [Arquitetura](docs/ARCHITECTURE.md) |
| Publicar as fichas em diretórios como proprietário | [Guia de publicação](docs/PUBLISHING.md) |

## Limites que você precisa conhecer

- Um seat por PC de cada vez: agentes e clientes da CLI o compartilham e se revezam.
- Não serve para Windows Home ou macOS, nem quando você precisa de um sandbox de segurança: [quando usar cada um](docs/COMPARISON.md) diz o que usar no lugar.
- Arquivos, contas, portas de rede e aplicativos de instância única são compartilhados. Os jogos da Steam rodam no seat usando o cliente Steam da sua área de trabalho, que continua lá, sem o overlay nem o Steam Input; outros aplicativos de instância única podem já pertencer à sua sessão principal. Use perfis de navegador separados para testes de navegador. Um seat é uma segunda entrada no Windows, então alguns aplicativos da sua área de trabalho reagem a ele: o TeamViewer sai da conta até o seat parar, e o Raycast é encerrado ([casos conhecidos](docs/TROUBLESHOOTING.md#starting-a-seat-signs-an-app-out-or-closes-it-on-your-desktop)).
- A captura e a entrada dependem do Windows e do aplicativo. Use `anode capabilities` para verificar; um seat conectado, por si só, não prova que as capturas de tela ou a entrada funcionam.
- Vídeo protegido e tela cheia exclusiva podem não ser capturados. Sem o [HidHide](https://github.com/nefarius/HidHide/releases), os controles virtuais também chegam aos jogos na sua área de trabalho principal.

## Política de privacidade

O Anode não envia nada a quem o mantém: o programa não tem telemetria, verificação de atualizações nem servidor remoto. Capturas de tela e textos da interface vão apenas para o cliente MCP ou a CLI que os pediu, e esse cliente pode enviá-los ao provedor de modelo dele. Leia a [política de privacidade](docs/PRIVACY.md).

## Compilar e contribuir

Instale o **SDK do .NET 10** e depois:

```powershell
git clone https://github.com/skulitom/Anode.git
cd Anode
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1 -QuickTest -Package
```

O executável e a documentação ficam em `dist`; o pacote para download e as somas de verificação ficam em `artifacts\release`. As verificações rápidas não exigem um seat nem enviam entrada à área de trabalho. [Como contribuir e processo de publicação](CONTRIBUTING.md).

Encontrou um problema? [Relate um bug](https://github.com/skulitom/Anode/issues/new?template=bug_report.yml) ou [sugira uma melhoria](https://github.com/skulitom/Anode/issues/new?template=feature_request.yml).

## Licenciamento

O Anode é software livre sob a [licença MIT](LICENSE), e continuará assim. Todas as versões publicadas e todo o código deste repositório podem ser usados, alterados e distribuídos por qualquer pessoa, inclusive dentro de empresas, sem custo.

**Usa o Anode no trabalho?** A **licença Anode Business**, opcional, custa £50 por desenvolvedor por ano ([no Gumroad](https://skulitom.gumroad.com/l/anode-business)). Ela não desbloqueia nada e não altera os termos da licença MIT: você nunca precisa dela para usar o Anode. Ela oferece:

- um registro de licença (os termos e o seu recibo com o número de desenvolvedores cobertos) e uma fatura, para compras e conformidade;
- triagem prioritária: issues cujo título começa com `[business]` são vistas primeiro depois que a licença é confirmada, o que você pode fazer em particular por e-mail (na medida do possível, sem nível de serviço garantido; os termos explicam como).

Se quiser, leia antes os [termos da licença Business](docs/BUSINESS-LICENCE.md). Perguntas sobre licenciamento são bem-vindas como [issues](https://github.com/skulitom/Anode/issues/new): coloque "licensing" no título. As issues são públicas, então nunca publique nelas a sua chave de licença nem nada privado.

## Ferramentas irmãs

O Anode é uma das cinco ferramentas gratuitas para agentes, com licença MIT, do mesmo autor. Cada uma roda localmente como servidor MCP:

- [Pixelbolt](https://github.com/skulitom/Pixelbolt): pixel art e animação de sprites a partir de receitas JSON editáveis, exportadas como sprite sheets, atlas, PNGs animados e GIFs.
- [Cutbolt](https://github.com/skulitom/Cutbolt): um motor de edição de vídeo com linhas do tempo exatas, legendas e renderização.
- [Inkbolt](https://github.com/skulitom/Inkbolt): edição de imagens vetoriais e bitmap para diagramas e ilustrações, com importação de SVG e exportação para SVG e PDF.
- [Nestbolt](https://github.com/skulitom/Nestbolt): encaixe 2D (nesting) de peças em chapas para corte a laser, CNC, plasma e jato d'água, também [no seu navegador](https://skulitom.github.io/Nestbolt/).

## Créditos e licença

Construído sobre recursos documentados do Windows: as [sessões filhas](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions), o [controle ActiveX da Área de Trabalho Remota](https://learn.microsoft.com/en-us/windows/win32/termserv/remote-desktop-activex-control) e o [Agendador de Tarefas](https://learn.microsoft.com/en-us/windows/win32/api/taskschd/nf-taskschd-iregisteredtask-runex). O suporte opcional a controles usa o [ViGEmBus](https://github.com/nefarius/ViGEmBus), e o [HidHide](https://github.com/nefarius/HidHide) mantém os controles virtuais dentro do seat. Projetos relacionados: [Cathode](https://github.com/skulitom/CathodeDisplay), [LibreAutomate](https://github.com/qgindi/LibreAutomate) e [BetterGI](https://github.com/babalae/better-genshin-impact).

[Licença MIT](LICENSE).
