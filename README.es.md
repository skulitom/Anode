# <img src="assets/anode.svg" width="36" height="36" alt=""> Anode — computer use en segundo plano en Windows para Claude Code y Codex

[English](https://github.com/skulitom/Anode/blob/main/README.md) · [简体中文](https://github.com/skulitom/Anode/blob/main/README.zh-CN.md) · [日本語](https://github.com/skulitom/Anode/blob/main/README.ja.md) · [한국어](https://github.com/skulitom/Anode/blob/main/README.ko.md) · Español · [Português (Brasil)](https://github.com/skulitom/Anode/blob/main/README.pt-BR.md)

> Esta es una traducción completa del README en inglés, hecha a partir de la versión del 22 de diciembre de 2026. Si hay diferencias, prevalece el [README en inglés](https://github.com/skulitom/Anode/blob/main/README.md). Los documentos y las páginas comparativas enlazados están en inglés.

**Los agentes de computer use que manejan tu escritorio de Windows pueden apoderarse de tu ratón y tu teclado; Anode les da un escritorio propio.** Anode es un servidor MCP y una herramienta de línea de comandos (CLI) para Windows, pensados para el computer use (que un agente de IA maneje la interfaz del PC) en segundo plano, las pruebas aisladas de interfaces gráficas y la automatización de interfaces. Claude Code, Codex u otro cliente MCP local (stdio) recibe una sesión interactiva de Windows independiente, con su propia pantalla, su propio puntero y su propio foco de teclado, llamada *seat*. Que la veas o no se decide cuando arranca el propio Anode: si tu agente inicia Anode por MCP, o si lo inicias tú con `anode start --hidden`, el seat queda oculto; si lo inicias con `anode start` o `anode up`, se abre su visor. `anode show` abre el visor más tarde. El agente maneja allí aplicaciones nativas y navegadores con ventana visible (headed) con las herramientas de Anode, y hace capturas de pantalla mientras tú sigues trabajando en tu sesión. Anode no cambia el computer use integrado de Claude ni el de Codex: el agente trabaja con las herramientas MCP de Anode en su lugar.

**Mientras el agente trabaja en el seat oculto, no aparece ningún borde de captura en tu pantalla, tu aplicación conserva el foco del teclado y tu ratón sigue siendo tuyo:** sus clics, sus teclas y sus capturas ocurren dentro del seat.

**Los límites, por adelantado:** Windows 10/11 Pro, Enterprise o Education, o Windows Server con un host de Escritorio remoto, en x64; no funciona en Windows Home, macOS ni Linux. El seat es una segunda sesión de Windows iniciada con tu usuario, con tus archivos, tu cuenta y tu red, así que no es un sandbox. Solo hay un seat por PC a la vez, y los agentes se turnan para usarlo. Si inicias sesión en Windows solo con un PIN o con Windows Hello, el seat necesita tu contraseña de Windows: la escribes tú en un cuadro de diálogo de Windows, algo que un agente no puede hacer, y Windows la vuelve a pedir en cada reconexión (Reconnect) y puede pedirla cuando crees otro seat ([inicio de sesión](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time)).

![Un agente hace clic en la Calculadora y marca una tarea en una aplicación web de ejemplo, dentro del seat en segundo plano de Anode](assets/demo.gif)

<sub>Grabado dentro del seat con Anode 0.11.0, a partir de llamadas reales a herramientas MCP. Se ha recortado el tiempo de espera entre llamadas, y los nueve clics, que duraron 0,4 s, se muestran cuatro veces más lentos.</sub>

[![Release](https://img.shields.io/github/v/release/skulitom/Anode)](https://github.com/skulitom/Anode/releases/latest)
[![Windows build](https://github.com/skulitom/Anode/actions/workflows/build.yml/badge.svg)](https://github.com/skulitom/Anode/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

- **Para quién es:** desarrolladores en Windows que dejan que un agente de IA pruebe sus aplicaciones de escritorio, sus páginas web o sus aplicaciones Android, o que haga otras tareas en programas reales de Windows, mientras ellos siguen usando el mismo PC; y cualquiera que ejecute varios agentes que se turnan en un mismo escritorio en segundo plano.
- **Úsalo cuando** un agente tenga que hacer clic, escribir, leer controles y hacer capturas en aplicaciones nativas o en un navegador con ventana visible, sin apoderarse de tu ratón, tu teclado ni tu pantalla.
- **No lo uses cuando** estés en Windows Home o macOS, cuando necesites un sandbox de seguridad (el seat se ejecuta con tu usuario, con tus archivos y tu red) o cuando la tarea no necesite ningún escritorio: una API, un shell o una prueba de navegador headless son más sencillos. [Cuándo usar cada uno](docs/COMPARISON.md) compara las alternativas.
- **Comparado con** BgDesk, Windows-MCP, Desktop Touch MCP, windows-computer-use-mcp y Terminator, según si el agente mueve tu puntero real, con los resultados medidos de Anode: [comparativa de automatización del escritorio de Windows para agentes de IA](https://skulitom.github.io/Anode/compare/windows-desktop-automation-for-ai-agents/) (comprobado el 24 de octubre de 2026; Slipwing y Sidehand se añadieron el 2 de diciembre de 2026, a partir de sus README).
- **¿Usas Windows-MCP?** Desde la versión 0.8.8, su mecanismo de control (control gate) pausa al agente mientras usas tu propio ratón o teclado. Ejecútalo dentro del seat para que tu entrada se quede en tu propia sesión: [Windows-MCP en segundo plano](https://skulitom.github.io/Anode/compare/windows-mcp-in-the-background/) (probado el 22 de octubre de 2026 sin nadie ante el PC: 13 llamadas a herramientas, ninguna pausa y el puntero del PC no se movió en ningún momento; aún no se ha medido con alguien trabajando).
- **¿Usas el computer use de Codex, Claude, GitHub Copilot, agent-desktop o Cua Driver?** Según su propia documentación, Codex se apodera de tu puntero y del primer plano en Windows, Claude oculta tus demás ventanas mientras trabaja allí (su modo en segundo plano es solo para macOS), y la aplicación de Copilot, agent-desktop y Cua Driver trabajan en segundo plano cuando pueden, en tu propia sesión. Cómo se compara eso con el seat de Anode: [computer use con IA en segundo plano en Windows](https://skulitom.github.io/Anode/compare/windows-computer-use-in-the-background/) (comprobado el 6 de noviembre de 2026; los demás, según su documentación, sin que los hayamos ejecutado). Una sesión independiente frente a agent-desktop, Asctrl, dsh-windows-parallel-mcp y los contenedores de sesión de Microsoft: [qué aporta una sesión de Windows independiente](#qué-aporta-una-sesión-de-windows-independiente) (29 de noviembre de 2026, según su documentación y su código, sin que hayamos ejecutado ninguno).
- **¿Usas Claude Code?** Según su documentación, el computer use propio de la CLI no está disponible en Windows. Con el servidor MCP de Anode, Claude Code en modo headless compiló una aplicación de Windows Forms, la inició en el seat, encontró allí un total incorrecto, corrigió el código fuente, la recompiló y la volvió a comprobar en 5 de 6 ejecuciones, y la aplicación nunca tuvo una ventana ni el primer plano en el escritorio propio del PC: [computer use en segundo plano en Windows para Claude Code](https://skulitom.github.io/Anode/compare/claude-code-background-computer-use-windows/) (probado el 15 de noviembre de 2026 con Claude Code 2.1.325 y Anode 0.11.4; en la ejecución que se detuvo, nuestra propia lista de permisos denegó una herramienta; una aplicación pequeña, seis ejecuciones).
- **¿Usas Codex u Orca y te han dicho que uses una máquina virtual?** Según la documentación de OpenAI, el computer use de Codex en Windows no puede trabajar en segundo plano, y sugieren una máquina virtual de Windows; los documentos de diseño de los contenedores de sesión MXC de Microsoft dicen que en ellos la entrada sintética está bloqueada, y Agent Workspace sigue en versión preliminar privada. Cómo registrar Anode en Codex en su lugar, y cuándo una máquina virtual, Windows Sandbox o MXC siguen siendo la mejor opción: [computer use en segundo plano en Windows sin máquina virtual](https://skulitom.github.io/Anode/compare/background-computer-use-windows-without-vm/) (comprobado el 19 de noviembre de 2026; Codex, Orca y MXC, según su documentación, sin que los hayamos ejecutado). Para añadir Anode a Orca: [pasos según la documentación de Orca](docs/CONNECTING-AGENTS.md#orca) (21 de diciembre de 2026, no los hemos probado).

## Instalación en 3 comandos

**Antes de empezar:** Anode necesita Windows 10/11 Pro, Enterprise o Education (no Home) en x64, y derechos de administrador una sola vez, para `anode setup`. En un PC de trabajo administrado, una directiva que bloquee programas sin firmar o que mantenga desactivado Escritorio remoto impedirá usarlo; [consulta exactamente qué cambia `anode setup`](docs/SECURITY.md#what-anode-setup-changes).

En PowerShell, ejecuta la primera línea y después abre un **terminal nuevo** para las dos siguientes:

```powershell
iwr -UseBasicParsing https://github.com/skulitom/Anode/releases/latest/download/install.ps1 -OutFile install.ps1; powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
anode setup | Out-Host       # en un terminal NUEVO: una petición de administrador, una vez por equipo
anode configure | Out-Host   # registra Anode en las CLI de Claude Code y/o Codex que haya en tu PATH
```

`anode setup` puede reiniciar los Servicios de Escritorio remoto, lo que desconecta cualquier sesión de Escritorio remoto abierta en este PC, así que ejecútalo delante del propio equipo. Si inicias sesión en Windows solo con un PIN o con Windows Hello, el seat necesita tu contraseña de Windows para iniciar sesión, y Windows puede volver a pedirla cuando crees otro seat: consulta [inicio de sesión](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time).

Reinicia la sesión de tu agente y pídele:

> Usa Anode para abrir el Bloc de notas en el seat en segundo plano, escribe "Hello from Anode" y enséñame una captura de pantalla. Mantén el visor oculto y deja libre mi escritorio principal.

Consulta [Instalación](#instalación) para ubicaciones personalizadas e instalación sin conexión, u [otras formas de instalarlo](#otras-formas-de-instalarlo) para winget, Scoop y el plugin de Claude Code.

**Conviene saber:** el seat es una sesión secundaria de Windows que se ejecuta con tu usuario: aísla el escritorio, no es un sandbox de seguridad. **Ctrl+Alt+Shift+K** lo detiene (si otro programa ocupa ese atajo, usa **Stop seat** en el visor o `anode kill`). Las compilaciones sin firmar pueden activar SmartScreen. Sin telemetría.

## ¿Qué puedes hacer con él?

- **Desarrollar y probar aplicaciones:** ejecuta compilaciones y servidores locales, recoge la salida de los comandos, inspecciona controles nativos, prueba formularios en el navegador y haz capturas de pantalla en el escritorio en segundo plano.
- **Dar un escritorio a un agente:** 41 herramientas MCP para orientación, capturas de pantalla, audio, entrada de ratón y teclado, accesibilidad, esperas de interfaz, cambios de pantalla, emuladores de Android, inicio de aplicaciones y trabajos de comandos cancelables.
- **Observarlo o detenerlo:** `anode show` abre el visor y `anode hide` lo cierra. **Ctrl+Alt+Shift+K** o `anode kill` cierran la sesión del seat y todas las aplicaciones que haya en él, incluido el trabajo sin guardar.
- **Automatizar juegos:** compatibilidad opcional con un mando virtual de Xbox 360 mediante ViGEmBus, que HidHide mantiene dentro del seat para que tú puedas jugar a tus propios juegos mientras tanto.
- **Coordinar varios agentes:** reservas (leases) exclusivas del escritorio y trabajos de comandos separados por agente. Los agentes comparten un seat y se turnan; consulta [varios agentes](docs/MULTI-AGENT.md).
- **Escuchar y reproducir sonido:** con `--audio`, que se indica al iniciar Anode, los agentes pueden grabar lo que suena en el seat, como un navegador o un juego, y reproducir clips cortos WAV PCM de 16 bits. Esto también envía el sonido del seat a tus altavoces. Consulta [audio](docs/AUDIO.md).
- **Probar otras pantallas:** los agentes cambian la resolución del seat y el escalado de Windows mientras sus aplicaciones siguen en marcha, de 640x480 a 8192x8192, también en vertical, con los niveles de escalado de Windows del 100 % al 500 %; Anode restaura la pantalla inicial cuando terminan e informa de lo que Windows aplicó realmente. Consulta [probar otras pantallas](docs/DISPLAYS.md).
- **Probar aplicaciones Android y usar consolas web:** los agentes arrancan tus AVD en modo de solo lectura en un emulador dentro del seat, los manejan con adb, abren allí Android Studio con su propio perfil y abren consolas web como Google Play Console en un perfil de navegador del seat en el que tú inicias sesión (los sitios pueden pedirte que vuelvas a iniciarla). Consulta [aplicaciones Android y consolas web](docs/ANDROID.md).

**En uso:** [haltere](https://github.com/skulitom/haltere), el proyecto de investigación del autor en el que el conectoma de una mosca de la fruta pilota un dron FPV en un simulador de carreras, ejecuta el juego, su captura y su mando virtual en el seat de Anode. Con HidHide instalado, Anode mantiene el mando dentro del seat (haltere comprueba `anode gamepad state`), así que los vuelos continúan mientras el usuario juega en el escritorio principal. Consulta [la configuración del juego de haltere](https://github.com/skulitom/haltere/blob/main/docs/liftoff_setup.md).

El seat es una *sesión secundaria* de Windows (child session): una segunda sesión de tu propia cuenta, creada por la función de Escritorio remoto en bucle local (loopback) que Windows trae integrada. Tiene su propio puntero y su propio foco; añadir un monitor virtual a tu sesión actual no te da eso. El seat se ejecuta con tu usuario de Windows y comparte tus archivos, tu cuenta y tu red. **Esto es aislamiento del escritorio, no un sandbox de seguridad.** Los mandos virtuales solo se quedan en el seat si HidHide está instalado. Consulta [seguridad y aislamiento](docs/SECURITY.md).

### Qué aporta una sesión de Windows independiente

Necesitas una sesión independiente (u otro PC, o una máquina virtual) cuando quieres seguir trabajando mientras un agente usa una aplicación que no tiene controles utilizables ni acepta mensajes de ventana, o da un paso que necesita foco, teclas o puntero reales. Si no, puede bastar con una herramienta en tu propia sesión. La tabla se basa en la documentación y las descripciones de herramientas de cada proyecto en la versión indicada, y en su código donde así se dice (leídos el 29 de noviembre de 2026). Nosotros hacemos Anode y no hemos ejecutado ninguno de los demás. La fila de Anode también sale de su documentación; sus ejecuciones medidas están en los enlaces del principio. Los textos entre comillas de la tabla y del párrafo que la sigue están traducidos del inglés.

<details>
<summary>La tabla: Anode, agent-desktop, Asctrl, dsh-windows-parallel-mcp y MXC, según su documentación y su código</summary>

| | Dónde se ejecuta la aplicación | Una ventana sin controles legibles (un juego, un lienzo) | Entrada que necesita foco real o el puntero | Capturas de pantalla |
| --- | --- | --- | --- | --- |
| **Anode 0.11.5** (el nuestro) | Una segunda sesión de Windows, iniciada con tu usuario | Capturas, el puntero del seat y sus teclas ([límites](docs/DESKTOP-TOOLS.md#limits-to-expect)) | El seat tiene su propio puntero, su propio foco y su propia cola de entrada. No sirve para avisos de UAC, pantallas seguras de inicio de sesión ni ventanas con privilegios elevados ([cuando falla la entrada](docs/TROUBLESHOOTING.md#capture-works-but-focus-and-input-do-not)) | El escritorio del seat, pero no la [pantalla completa exclusiva ni el vídeo protegido](docs/TROUBLESHOOTING.md#the-game-shows-a-black-screen-in-the-viewer); [la captura con el visor oculto también puede fallar](docs/TROUBLESHOOTING.md#hidden-viewer-capture-fails) |
| [agent-desktop 1.3.1](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/platforms/windows.mdx) | Tu sesión | [«No puede ver una interfaz que no publica un árbol de accesibilidad»](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/index.mdx). Con `--headed`, sus comandos de puntero aceptan coordenadas de pantalla. Una aplicación Chromium o Electron iniciada por él puede manejarse a través de DevTools con [agent-browser](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/guides/chromium-and-electron.mdx) | Los clics, los valores y el desplazamiento en un control que puede leer no toman el foco ni mueven el cursor. Los comandos de puntero, los clics derechos y las pulsaciones escritas (`type`) necesitan [`--headed`](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/guides/headed-mode.mdx), que le permite «tomar el foco, mover el cursor real y sintetizar teclas y eventos de puntero». [`focus-window`](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/commands/app-window.mdx), que se queda con tu primer plano, y las pulsaciones de teclas (`press`) enviadas a la ventana que está delante no necesitan ninguna opción | La ventana de una aplicación o una pantalla |
| [Asctrl 0.3.0](https://github.com/yalosaws/Asctrl/blob/v0.3.0/README.md) | Tu sesión, o la de otro PC a través de un relé que alojas tú | OCR y coordenadas: [«las páginas web, los juegos, los lienzos y las coordenadas simples reciben un clic de ratón real»](https://github.com/yalosaws/Asctrl/blob/v0.3.0/src/console/mcp-server.ts#L367-L368), y antes trae la ventana al frente | El ratón y el teclado reales, cuando los tuyos llevan un segundo quietos ([según su código](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/mod.rs#L342-L380), de forma predeterminada espera hasta 20 s; después no hace nada y lo dice). Un clic simple en un control de un programa corriente pasa, en cambio, por UI Automation: «el puntero del usuario se queda donde está», y [según su código](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/pointer.rs#L88-L92) su ventana pasa al frente salvo que estés usando el ratón o el teclado, o que el agente pida `mode: direct`. Establecer un valor no toma el foco cuando el campo lo acepta directamente, y las páginas de su propio navegador, las del tuyo con su extensión y las aplicaciones Electron que él inicia no necesitan ratón | La pantalla o una ventana; capturar una ventana puede traerla al frente ([según su código](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/look.rs#L95-L118)) |
| [dsh-windows-parallel-mcp 0.8.2](https://github.com/drscrewdriver/dsh-windows-parallel-mcp/blob/v0.8.2/README.md) | Tu sesión | Un mensaje de ventana, si la ventana lo acepta. Si no, lo rechaza con un código ([«Sin OCR / Set-of-Marks / alternativa por píxeles»](https://github.com/drscrewdriver/dsh-windows-parallel-mcp/blob/v0.8.2/README.md#what-it-does-not-do)), salvo que le permitas escribir en ella (columna siguiente) | Los mensajes de ventana no toman el foco, pero un punto tapado se rechaza. UI Automation puede tomar el foco durante «un único destello acotado que se revierte automáticamente». Solo inyecta teclas en un modo que hay que activar, que toma prestados tu foco y tu puntero y que, de forma predeterminada, se niega si has tocado el ratón o el teclado en los últimos 3 s. Nunca inyecta clics de ratón | El rectángulo de una ventana en tu pantalla, o la pantalla completa si se le pide |
| [El contenedor de sesión de MXC 1.1.0](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/state-aware-rust.md) (Microsoft) | Una sesión independiente con una cuenta de Windows nueva; sus ventanas son «inalcanzables e invisibles» desde la tuya | Un programa puede abrir ventanas allí («la creación de ventanas, GDI y el portapapeles propio de la sesión funcionan»; su [ejecutor de un solo uso](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/oneshot.md) indica que las aplicaciones gráficas no son compatibles). Su documentación no describe ninguna herramienta que las lea o haga clic en ellas | «solo se bloquea la inyección de entrada»: `SendInput` devuelve `ERROR_ACCESS_DENIED` | Su documentación no describe ninguna |

</details>

**Cuándo encaja mejor otra herramienta.** agent-desktop, Asctrl y dsh-windows-parallel-mcp actúan sobre las ventanas que ya tienes abiertas, no necesitan una segunda sesión de Windows y no mencionan límites de edición de Windows. agent-desktop también funciona en ARM64, macOS y Linux, y su documentación da a un agente un escritorio propio en una máquina virtual de macOS (en un Mac con Apple Silicon), en un contenedor de Linux o en una microVM de Linux alojada; ninguno de ellos es un escritorio de Windows ([«Linux y Windows no tienen proveedor local»](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/sandboxes/index.mdx)). Asctrl puede manejar otro PC. MXC es un sandbox para comandos más que una herramienta de computer use: su contenedor de sesión se ejecuta con una cuenta de Windows nueva, mientras que el seat de Anode se ejecuta con tu usuario y no es un sandbox de seguridad. La [página de compatibilidad de MXC con sistemas operativos](https://github.com/microsoft/mxc/blob/v1.1.0/docs/backends/process-container/os-version-support.md) indica que el aislamiento de sesión está disponible a partir de las compilaciones 26100.9550 (Windows 11 24H2), 26200.9550 (25H2), 26300.9550 (26H2) y 28000.3086 (26H1), las actualizaciones preliminares del 22 de septiembre de 2026, y [una página posterior](https://github.com/microsoft/mxc/blob/df29980a3202f0c4c14cc75c0e188b5965d284fd/docs/backends/isolation-session/availability.md) dice que Windows aún puede dejarlo desactivado. Anode no funciona en Windows Home, y los agentes se turnan en un solo seat; BgDesk usa el mismo tipo de sesión con varios agentes a la vez ([cuándo usar cada uno](docs/COMPARISON.md)).

## Instalación

**Requisitos:** Windows 10/11 **Pro, Enterprise o Education**, o Windows Server con un host de Escritorio remoto. La versión publicada es para **x64**; ARM64 no está validado. **Windows Home no es compatible.** Las versiones publicadas incluyen .NET; no necesitas instalar un SDK ni un entorno de ejecución. ViGEmBus es opcional.

Ejecuta esto en un terminal de PowerShell normal:

```powershell
Invoke-WebRequest -UseBasicParsing https://github.com/skulitom/Anode/releases/latest/download/install.ps1 -OutFile install.ps1
# Puedes revisar install.ps1 antes de ejecutarlo.
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

El instalador verifica la suma de comprobación SHA-256 del archivo publicado, instala en `%LOCALAPPDATA%\Programs\Anode`, añade esa carpeta al PATH de tu usuario y añade **Anode** al menú Inicio, desde donde se abre el visor, y a Aplicaciones instaladas, desde donde puedes desinstalarlo. Después, **abre un terminal nuevo**. La preparación del equipo y el registro en los agentes son pasos aparte, más abajo.

¿Prefieres una versión portátil? [Descarga el ZIP](https://github.com/skulitom/Anode/releases/latest/download/anode-windows-x64.zip), extrae la carpeta completa y usa `.\anode.exe` en lugar de `anode`. Por ahora las compilaciones no están firmadas; Windows puede mostrar una advertencia de SmartScreen. [Ubicaciones personalizadas, instalación sin conexión, actualizaciones y desinstalación →](docs/INSTALL.md)

### Otras formas de instalarlo

Las cuatro siguen necesitando ejecutar una vez `anode setup`, más abajo; quienes usen el plugin se saltan `anode configure` para Claude Code.

- **winget:** `winget install skulitom.Anode`. Ejecuta `anode quit` y cierra los clientes MCP que usen Anode antes de `winget upgrade skulitom.Anode`.
- **Scoop:** `scoop bucket add anode https://github.com/skulitom/Anode` y después `scoop install anode/anode`. Ejecuta `anode quit` y cierra los clientes MCP que usen Anode antes de `scoop update anode`.
- **Plugin de Claude Code:** con `anode` ya en tu PATH (con el instalador de arriba, winget o Scoop), ejecuta `/plugin marketplace add skulitom/Anode` y después `/plugin install anode@anode` dentro de Claude Code. Registra el servidor MCP y la skill `anode-desktop`, pero no instala `anode.exe`. Usa el plugin o `anode configure claude`, no ambos; consulta [Claude Code](docs/CONNECTING-AGENTS.md#1-claude-code).
- **Solo la skill, para cualquier agente que lea Agent Skills:** `npx skills add skulitom/Anode` añade la skill `anode-desktop` a un proyecto. Comprobado el 16 de noviembre de 2026 con skills 1.8.1, con el comando `npx skills add skulitom/Anode --skill anode-desktop --agent claude-code -y`: escribió `.claude/skills/anode-desktop` y un `skills-lock.json` en la carpeta del proyecto. La skill le dice al agente cuándo encaja Anode y cómo instalarlo, después de que tú digas que sí, con comandos de versión fija y hash verificado. No instala `anode.exe` ni registra el servidor MCP. `anode configure` ya instala la misma skill para Claude Code y Codex, así que esta opción es para otros agentes y para tener una copia dentro de un solo proyecto.

## Configuración y conexión

```powershell
anode doctor | Out-Host           # informa de los requisitos previos; no cambia nada
anode setup | Out-Host            # una petición de administrador, una vez por equipo
anode configure | Out-Host        # detecta las CLI de Codex / Claude Code instaladas
```

`setup` activa Escritorio remoto y las sesiones secundarias. No añade reglas de firewall, pero puede reiniciar los Servicios de Escritorio remoto y desconectar las sesiones RDP existentes. [Consulta exactamente qué cambia](docs/SECURITY.md#what-anode-setup-changes).

`configure` hace una copia de seguridad de la configuración de los clientes, registra Anode con su ruta absoluta, fija un tiempo de espera de 420 segundos para las herramientas e instala la skill `anode-desktop`, que los agentes pueden descubrir. Usa `anode configure codex` o `anode configure claude` para elegir un solo cliente, o añade `--no-skill` para hacer solo el registro MCP. ¿Instalaste el plugin de Claude Code? Ya registra allí Anode y la skill, así que sáltate `anode configure`, o ejecuta `anode configure codex` para añadir solo Codex. **Reinicia la sesión de tu agente** para cargar las herramientas. Claude Desktop: [añade Anode a su configuración](docs/CONNECTING-AGENTS.md#claude-desktop). VS Code, Cursor y otros clientes: [conectar agentes](docs/CONNECTING-AGENTS.md#3-any-other-mcp-client).

## Pruébalo

Inicia y comprueba el seat en segundo plano:

```powershell
anode start --hidden | Out-Host
anode capabilities | Out-Host
```

Si el inicio de sesión con Windows Hello o PIN impide el inicio automático, elige **Sign in…** (iniciar sesión) en el icono de Anode de la bandeja del sistema (o en la cabecera del visor) para pedir el cuadro de diálogo de credenciales de Windows. Al iniciar Anode también puedes usar `anode start --sign-in`. Consulta [problemas de inicio de sesión](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time).

Después pídele a tu agente:

> Usa Anode para abrir el Bloc de notas en el seat en segundo plano, escribe "Hello from Anode" y enséñame una captura de pantalla. Mantén el visor oculto y deja libre mi escritorio principal.

O trabaja desde la CLI:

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

Si usas PowerShell: al canalizar la salida a `Out-Host` (o `Out-String`), PowerShell espera a este ejecutable de interfaz gráfica y muestra su salida. Los scripts deben comprobar `$LASTEXITCODE` después de cada comando.

## Para agentes

Prefiere Anode para la automatización de interfaces nativas de Windows y para las pruebas de aplicaciones o navegadores con ventana visible que deban dejar libre el escritorio principal del usuario; en los demás casos, usa API directas, herramientas de archivos y pruebas headless. Llama a `anode_guide` o ejecuta `anode guide --json` para obtener orientación sin configuración previa. `seat_status` nunca inicia nada. Llama a `seat_lease` con `action: "acquire"` antes de trabajar en el escritorio; inicia un seat oculto si hace falta y espera su turno mientras trabaja otro agente. Cada acción de escritorio mantiene la reserva, así que renuévala solo en pausas de más de 120 segundos, y libérala al terminar. El prompt MCP `desktop_test` guía por todo el proceso: `/mcp__anode__desktop_test` en Claude Code después de `anode configure`, o escribe `/` y busca `desktop_test` si usas el plugin. Consulta [la guía para agentes](docs/FOR-AGENTS.md), la [skill portátil](skills/anode-desktop/SKILL.md) y el [índice de documentación llms.txt](llms.txt).

## Cómo funciona

```mermaid
flowchart LR
  subgraph yours["Tu sesión: tu ratón, tu teclado y tus aplicaciones"]
    agent["Claude Code / Codex / cualquier cliente MCP"] -- "MCP (stdio)" --> mcp["anode mcp"]
    mcp -- "canalización con nombre" --> daemon["Daemon de Anode<br/>visor + botón de detener"]
  end
  subgraph seat["El seat: una sesión secundaria de Windows en segundo plano"]
    host["host del seat<br/>capturas, entrada, UI Automation, trabajos de comandos"] --> apps["aplicaciones, navegadores, compilaciones, juegos"]
  end
  daemon -- "canalización con nombre" --> host
```

## Documentación

| Quiero… | Empieza aquí |
| --- | --- |
| Instalar, actualizar o desinstalar | [Guía de instalación](docs/INSTALL.md) |
| Conectar Codex, Claude Code, Claude Desktop, VS Code o Cursor | [Conectar agentes](docs/CONNECTING-AGENTS.md) |
| Compartir el escritorio entre agentes | [Compartir un seat](docs/SHARING-A-SEAT.md): esperar turno, qué pone fin a una reserva, qué hace esperar a la sesión siguiente, capturas como archivos, la pantalla más pequeña; las reglas completas, en [varios agentes y reservas](docs/MULTI-AGENT.md) |
| Ayudar a un agente a descubrir y elegir Anode | [Guía para agentes](docs/FOR-AGENTS.md) |
| Decidir si encaja Anode u otra herramienta | [Cuándo usar cada uno](docs/COMPARISON.md): Windows-MCP, Cua Driver, Slipwing, Sidehand, Desktop Commander, Windows 365 for Agents |
| Seguir usando mi PC mientras Windows-MCP hace clic | [Ejecutar Windows-MCP en el seat](docs/WINDOWS-MCP.md): los clics y la escritura del agente se quedan en el seat, y el mecanismo de control no debería activarse (medido sin nadie ante el PC) |
| Seguir un ejemplo paso a paso | [Probar una aplicación de escritorio con Claude Code](docs/GUIDE-DESKTOP-APP.md), [rellenar un formulario web](docs/GUIDE-WEB-FORM.md), [comprobar una aplicación Android](docs/GUIDE-ANDROID.md) |
| Ejecutar aplicaciones, controlar el visor o usar un mando | [Guía de uso](docs/USAGE.md) |
| Consultar un comando o una opción de la CLI | [Referencia de comandos](docs/USAGE.md#command-reference) |
| Probar aplicaciones nativas y navegadores | [Desarrollo y pruebas](docs/DEVELOPMENT-TESTING.md) |
| Probar aplicaciones con otras resoluciones y escalados | [Probar otras pantallas](docs/DISPLAYS.md) |
| Probar aplicaciones Android, o trabajar en consolas web con mi cuenta | [Aplicaciones Android y consolas web](docs/ANDROID.md) |
| Ver ejemplos completos | [Claude Code + Steam](https://github.com/skulitom/Anode/blob/main/examples/claude-code/README.md), [fixture de Playwright con ventana visible que usa la prueba de desarrollo](https://github.com/skulitom/Anode/blob/main/examples/development/browser-check.cjs) |
| Inspeccionar ventanas y controles accesibles | [Herramientas de escritorio](docs/DESKTOP-TOOLS.md) |
| Entender los permisos y el aislamiento | [Seguridad](docs/SECURITY.md) |
| Saber qué datos maneja Anode | [Privacidad](docs/PRIVACY.md) |
| Diagnosticar problemas de arranque, inicio de sesión o captura | [Solución de problemas](docs/TROUBLESHOOTING.md) |
| Integrar un cliente | [Protocolo MCP y de canalización con nombre](docs/PROTOCOL.md) |
| Entender la implementación | [Arquitectura](docs/ARCHITECTURE.md) |
| Publicar las fichas en directorios como propietario | [Guía de publicación](docs/PUBLISHING.md) |

## Límites que debes conocer

- Un seat por PC a la vez: los agentes y los clientes de la CLI lo comparten y se turnan.
- No sirve para Windows Home ni macOS, ni cuando necesitas un sandbox de seguridad: [cuándo usar cada uno](docs/COMPARISON.md) dice qué usar en su lugar.
- Los archivos, las cuentas, los puertos de red y las aplicaciones de instancia única se comparten. Los juegos de Steam se ejecutan en el seat usando el cliente de Steam de tu escritorio, que se queda allí, sin el overlay ni Steam Input; otras aplicaciones de instancia única pueden pertenecer ya a tu sesión principal. Usa perfiles de navegador separados para las pruebas de navegador. Un seat es un segundo inicio de sesión, así que algunas aplicaciones de tu escritorio reaccionan a él: TeamViewer cierra su sesión hasta que el seat se detiene, y Raycast se cierra ([casos conocidos](docs/TROUBLESHOOTING.md#starting-a-seat-signs-an-app-out-or-closes-it-on-your-desktop)).
- La captura y la entrada dependen de Windows y de la aplicación. Usa `anode capabilities` para comprobarlo; que el seat esté conectado no demuestra por sí solo que funcionen las capturas o la entrada.
- Puede que el vídeo protegido y la pantalla completa exclusiva no se capturen. Sin [HidHide](https://github.com/nefarius/HidHide/releases), los mandos virtuales también llegan a los juegos de tu escritorio principal.

## Política de privacidad

Anode no envía nada a quienes lo mantienen: el programa no tiene telemetría, comprobación de actualizaciones ni servidor remoto. Las capturas de pantalla y el texto de la interfaz van solo al cliente MCP o a la CLI que los pidió, y ese cliente puede enviarlos a su proveedor de modelos. Lee la [política de privacidad](docs/PRIVACY.md).

## Compilar y contribuir

Instala el **SDK de .NET 10** y después:

```powershell
git clone https://github.com/skulitom/Anode.git
cd Anode
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1 -QuickTest -Package
```

El ejecutable y la documentación quedan en `dist`; el paquete descargable y las sumas de comprobación, en `artifacts\release`. Las comprobaciones rápidas no necesitan un seat ni envían entrada al escritorio. [Cómo contribuir y proceso de publicación](CONTRIBUTING.md).

¿Has encontrado un problema? [Informa de un error](https://github.com/skulitom/Anode/issues/new?template=bug_report.yml) o [sugiere una mejora](https://github.com/skulitom/Anode/issues/new?template=feature_request.yml).

## Licencias

Anode es software libre con [licencia MIT](LICENSE), y seguirá siéndolo. Cualquiera puede usar, modificar y distribuir todas las versiones publicadas y todo el código de este repositorio, también dentro de empresas, sin coste.

**¿Usas Anode en el trabajo?** La **licencia Anode Business**, opcional, cuesta £50 por desarrollador al año ([en Gumroad](https://skulitom.gumroad.com/l/anode-business)). No desbloquea nada ni cambia los términos de la licencia MIT: nunca la necesitas para usar Anode. Te da:

- un justificante de licencia (los términos y tu recibo con el número de desarrolladores cubiertos) y una factura, para compras y cumplimiento normativo;
- prioridad en la revisión: las incidencias cuyo título empieza por `[business]` se miran primero una vez confirmada la licencia, cosa que puedes hacer en privado por correo electrónico (en la medida de lo posible, sin nivel de servicio garantizado; los términos explican cómo).

Si quieres, lee antes los [términos de la licencia Business](docs/BUSINESS-LICENCE.md). Las preguntas sobre licencias son bienvenidas como [incidencias](https://github.com/skulitom/Anode/issues/new): pon "licensing" en el título. Las incidencias son públicas, así que nunca publiques en ellas tu clave de licencia ni nada privado.

## Herramientas hermanas

Anode es una de las cinco herramientas gratuitas para agentes, con licencia MIT, del mismo autor. Cada una se ejecuta en local como servidor MCP:

- [Pixelbolt](https://github.com/skulitom/Pixelbolt): pixel art y animación de sprites a partir de recetas JSON editables, exportados como hojas de sprites, atlas, PNG animados y GIF.
- [Cutbolt](https://github.com/skulitom/Cutbolt): un motor de edición de vídeo con líneas de tiempo exactas, subtítulos y renderizado.
- [Inkbolt](https://github.com/skulitom/Inkbolt): edición de imágenes vectoriales y de mapa de bits para diagramas e ilustraciones, con importación de SVG y exportación a SVG y PDF.
- [Nestbolt](https://github.com/skulitom/Nestbolt): anidado 2D de piezas en planchas para corte por láser, CNC, plasma y chorro de agua, también [en tu navegador](https://skulitom.github.io/Nestbolt/).

## Créditos y licencia

Construido sobre funciones documentadas de Windows: las [sesiones secundarias](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions), el [control ActiveX de Escritorio remoto](https://learn.microsoft.com/en-us/windows/win32/termserv/remote-desktop-activex-control) y el [Programador de tareas](https://learn.microsoft.com/en-us/windows/win32/api/taskschd/nf-taskschd-iregisteredtask-runex). La compatibilidad opcional con mandos usa [ViGEmBus](https://github.com/nefarius/ViGEmBus), y [HidHide](https://github.com/nefarius/HidHide) mantiene los mandos virtuales dentro del seat. Proyectos relacionados: [Cathode](https://github.com/skulitom/CathodeDisplay), [LibreAutomate](https://github.com/qgindi/LibreAutomate) y [BetterGI](https://github.com/babalae/better-genshin-impact).

[Licencia MIT](LICENSE).
