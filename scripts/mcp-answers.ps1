#requires -Version 5.1
param(
    [Parameter(Mandatory)][string]$Command,
    [string[]]$Arguments = @(),
    [string]$Out,
    [string]$Reference,
    [switch]$ExpectRefusal
)

$ErrorActionPreference = 'Stop'
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$timeoutMs = 60000
$timer = [Diagnostics.Stopwatch]::new()
$answers = [IO.MemoryStream]::new()
$buffer = [byte[]]::new(8192)
$requestId = 0
$step = 'start host'

function Wait-IO([Threading.Tasks.Task]$Task) {
    $remaining = $timeoutMs - $timer.ElapsedMilliseconds
    if ($remaining -le 0 -or -not $Task.Wait([int]$remaining)) { throw 'Timed out after 60 s.' }
}

function Read-ResponseLine {
    $line = [IO.MemoryStream]::new()
    try {
        while ($true) {
            $read = $stdout.ReadAsync($buffer, 0, $buffer.Length)
            Wait-IO $read
            $count = $read.Result
            if ($count -eq 0) { throw 'Host closed stdout before the response line ended.' }
            $lf = [Array]::IndexOf($buffer, [byte]10, 0, $count)
            if ($lf -lt 0) {
                $line.Write($buffer, 0, $count)
                continue
            }
            if ($lf -ne $count - 1) { throw 'Extra output after the response line.' }
            $line.Write($buffer, 0, $lf)
            # Windows writes CRLF. The reference uses LF and preserves every byte of the JSON.
            if ($line.Length -gt 0 -and $line.GetBuffer()[$line.Length - 1] -eq 13) {
                $line.SetLength($line.Length - 1)
            }
            $line.WriteByte(10)
            return ,$line.ToArray()
        }
    } finally { $line.Dispose() }
}

function Save-Response([byte[]]$Line) {
    if ($Reference) {
        for ($i = 0; $i -lt $Line.Length; $i++) {
            $offset = $answers.Length + $i
            if ($offset -ge $expected.Length -or $expected[$offset] -ne $Line[$i]) {
                throw "Reference differs at response byte $($i + 1) (file byte $($offset + 1))."
            }
        }
    }
    $answers.Write($Line, 0, $Line.Length)
}

function Invoke-Mcp([string]$Method, [hashtable]$Params, [switch]$Notification) {
    $script:step = $Method
    if ($Params -and $Params.name) { $script:step += " $($Params.name)" }
    $timer.Restart()
    $request = [ordered]@{ jsonrpc = '2.0'; method = $Method }
    if (-not $Notification) {
        $script:requestId++
        $request.id = $requestId
    }
    if ($null -ne $Params) { $request.params = $Params }
    $bytes = $utf8.GetBytes((ConvertTo-Json -InputObject $request -Depth 8 -Compress) + "`n")
    Wait-IO ($stdin.WriteAsync($bytes, 0, $bytes.Length))
    Wait-IO ($stdin.FlushAsync())
    if ($Notification) { return }

    $line = Read-ResponseLine
    if ($Method -ne 'tools/call') { Save-Response $line }
    $reply = ConvertFrom-Json -InputObject $utf8.GetString($line)
    if ($reply.jsonrpc -cne '2.0' -or $reply.id -ne $requestId) { throw 'Unexpected response envelope or id.' }
    if ($Method -ne 'tools/call' -and $null -eq $reply.result) { throw "Expected a result, got $($reply.error.message)." }
    if ($Params -and $Params._meta -and $reply.result.resultType -cne 'complete') {
        throw 'Expected a complete MCP 2026-07-28 result.'
    }
    return $reply
}

try {
    if ($Reference) {
        $step = 'read reference'
        $expected = [IO.File]::ReadAllBytes((Convert-Path -LiteralPath $Reference))
    }
    $step = 'start host'
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = (Get-Command -CommandType Application -Name $Command -TotalCount 1).Source
    $start.WorkingDirectory = (Get-Location).ProviderPath
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    if ($null -ne $start.ArgumentList) {
        foreach ($arg in $Arguments) { $start.ArgumentList.Add($arg) }
    } else {
        # Windows PowerShell 5.1 needs one command line. Backslashes before a quote must be doubled.
        $quoted = foreach ($arg in $Arguments) {
            '"' + ($arg -replace '(\\*)"', '$1$1\"' -replace '(\\+)$', '$1$1') + '"'
        }
        $start.Arguments = $quoted -join ' '
    }
    $process = [Diagnostics.Process]::Start($start)
    try {
        $stdin = $process.StandardInput.BaseStream
        $stdout = $process.StandardOutput.BaseStream
        $init = Invoke-Mcp 'initialize' @{
            protocolVersion = '2025-11-25'
            capabilities = @{}
            clientInfo = @{ name = 'anode-mcp-answers'; version = '1' }
        }
        if ($init.result.protocolVersion -cne '2025-11-25') { throw 'Unexpected protocol version.' }
        Invoke-Mcp 'notifications/initialized' -Notification
        $tools = (Invoke-Mcp 'tools/list').result.tools
        if (-not $tools) { throw 'Missing tools.' }
        $prompts = (Invoke-Mcp 'prompts/list').result.prompts
        if (-not $prompts) { throw 'Missing prompts.' }
        foreach ($prompt in $prompts) {
            $reply = Invoke-Mcp 'prompts/get' @{ name = $prompt.name }
            if (-not $reply.result.messages) { throw 'Missing prompt messages.' }
        }
        $meta = @{
            'io.modelcontextprotocol/protocolVersion' = '2026-07-28'
            'io.modelcontextprotocol/clientCapabilities' = @{}
        }
        $discover = (Invoke-Mcp 'server/discover' @{ _meta = $meta }).result
        $versions = '2024-11-05,2025-03-26,2025-06-18,2025-11-25,2026-07-28'
        if ($discover.supportedVersions -isnot [array] -or $discover.supportedVersions.Count -ne 5 -or
            ($discover.supportedVersions -join ',') -cne $versions) {
            throw 'Unexpected discovery version list.'
        }
        $null = Invoke-Mcp 'tools/list' @{ _meta = $meta }
        $null = Invoke-Mcp 'prompts/list' @{ _meta = $meta }
        $null = Invoke-Mcp 'prompts/get' @{ name = $prompts[0].name; _meta = $meta }
        if ($Reference -and $expected.Length -gt $answers.Length) {
            throw "Extra reference data after this response at file byte $($answers.Length + 1)."
        }

        if ($ExpectRefusal) {
            $refusal = 'Anode needs Windows 10 or 11 Pro, Enterprise or Education, or Windows Server. ' +
                "This host only lists Anode's tools; none of them can run here. Install Anode on a Windows PC: " +
                'https://github.com/skulitom/Anode/blob/main/docs/INSTALL.md'
            function Assert-Refusal([hashtable]$Params) {
                $result = (Invoke-Mcp 'tools/call' $Params).result
                if ($result.isError -isnot [bool] -or -not $result.isError -or $result.content.Count -ne 1 -or
                    $result.content[0].type -cne 'text' -or $result.content[0].text -cne $refusal) {
                    throw 'Expected the Windows refusal as an isError text result.'
                }
            }
            foreach ($tool in $tools) { Assert-Refusal @{ name = $tool.name } }
            Assert-Refusal @{ name = 'seat_status'; _meta = $meta }
            $reply = Invoke-Mcp 'tools/call' @{ name = 'unknown_anode_tool' }
            if ($reply.error.code -ne -32602) { throw 'Expected error -32602 for an unknown tool.' }
        }

        $step = 'host exit'
        $timer.Restart()
        $process.StandardInput.Close()
        $read = $stdout.ReadAsync($buffer, 0, 1)
        Wait-IO $read
        if ($read.Result -ne 0) { throw 'Unexpected trailing stdout.' }
        if (-not $process.WaitForExit([int][Math]::Max(0, $timeoutMs - $timer.ElapsedMilliseconds))) {
            throw 'Host did not exit within 60 s.'
        }
        if ($process.ExitCode -ne 0) { throw "Host exited with code $($process.ExitCode)." }
    } finally {
        try {
            if (-not $process.HasExited) {
                $process.Kill()
                if (-not $process.WaitForExit($timeoutMs)) { throw 'Host did not exit after being killed.' }
            }
        } finally { $process.Dispose() }
    }
    if ($Out) {
        $step = 'write answers'
        $path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
        [IO.File]::WriteAllBytes($path, $answers.ToArray())
    }
    $summary = "MCP discovery passed ($($tools.Count) tools, $($prompts.Count) prompts)."
    if ($ExpectRefusal) { $summary += " All $($tools.Count) tools refused. The unknown tool returned -32602." }
    Write-Host $summary
} catch {
    throw "MCP check failed at ${step}: $($_.Exception.Message)"
} finally { $answers.Dispose() }
