[CmdletBinding()]
param(
    [ValidateRange(5, 600)][int]$DurationSeconds = 30,
    [ValidateRange(10, 8190)][int]$FrequencyHz = 8190,
    [ValidateRange(32, 8192)][int]$MaxSizeMiB = 1024,
    [switch]$NoResolve,
    [ValidatePattern('^[A-Za-z0-9._-]+$')][string]$Label = 'live',
    [string]$GamePath = 'C:\Program Files (x86)\Steam\steamapps\common\Orb of Creation',
    [string]$SuperluminalPath = 'C:\Program Files\Superluminal\Performance'
)

# USER-RUN live capture. The game is intentionally launched windowed here.
# Coding agents must not invoke this script; they may only analyze its capture.
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Superluminal CPU capture needs administrator rights; requesting Windows elevation...'
    $forward = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $PSCommandPath + '"'), '-DurationSeconds', "$DurationSeconds", '-FrequencyHz', "$FrequencyHz", '-MaxSizeMiB', "$MaxSizeMiB", '-Label', $Label, '-GamePath', ('"' + $GamePath + '"'), '-SuperluminalPath', ('"' + $SuperluminalPath + '"'))
    if ($NoResolve) { $forward += '-NoResolve' }
    try {
        $child = Start-Process -FilePath 'powershell.exe' -Verb RunAs -ArgumentList $forward -PassThru -Wait
        exit $child.ExitCode
    } catch {
        Write-Error ('Could not elevate the CPU capture: ' + $_.Exception.Message)
        exit 1
    }
}

$cmd = Join-Path $SuperluminalPath 'SuperluminalCmd.exe'
$agentSource = Join-Path $SuperluminalPath 'Unity\x64\mono-profiler-superluminal.dll'
$gameExe = Join-Path $GamePath 'Orb Of Creation.exe'
if (-not (Test-Path -LiteralPath $cmd -PathType Leaf)) { throw "SuperluminalCmd.exe was not found at $cmd" }
if (-not (Test-Path -LiteralPath $agentSource -PathType Leaf)) { throw "The x64 Unity agent was not found at $agentSource" }
if (-not (Test-Path -LiteralPath $gameExe -PathType Leaf)) { throw "Orb Of Creation.exe was not found in $GamePath" }
$running = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'Orb Of Creation.exe' })
if ($running.Count -gt 0) { throw 'Close Orb of Creation before starting a profiling run.' }

# Unity must find its Superluminal agent beside the player executable when it starts.
$stagedAgent = Join-Path $GamePath 'mono-profiler-superluminal.dll'
$sourceHash = (Get-FileHash -LiteralPath $agentSource -Algorithm SHA256).Hash
$stagedHash = if (Test-Path -LiteralPath $stagedAgent) { (Get-FileHash -LiteralPath $stagedAgent -Algorithm SHA256).Hash } else { '' }
if ($stagedHash -ne $sourceHash) {
    Copy-Item -LiteralPath $agentSource -Destination $stagedAgent -Force
    Write-Host 'Staged the installed Superluminal Unity agent.'
}

$captureDir = Join-Path $repoRoot 'profiles\cpu'
$logDir = Join-Path $captureDir 'logs'
$symbolCache = Join-Path $captureDir 'symbol-cache'
foreach ($dir in @($captureDir, $logDir, $symbolCache)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
$captureStem = Join-Path $captureDir ("cpu-$Label-" + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$capturePath = $captureStem + '.etl'
if (Test-Path -LiteralPath $capturePath) { throw "Capture path already exists: $capturePath" }

$cmdArgs = @('--log-dir', $logDir, 'run', 'windows', '--freq', "$FrequencyHz", '--max-duration', "$DurationSeconds", '--max-size', "$MaxSizeMiB", '--capture-path', $capturePath)
if (-not $NoResolve) { $cmdArgs += @('--resolve', '--symbol-cache-dir', $symbolCache) }
$cmdArgs += @($gameExe, '-monoProfiler', 'superluminal')

Write-Host ''
Write-Host "Starting the modded game under Superluminal for $DurationSeconds seconds."
Write-Host 'Use the game window normally to reproduce the slow or allocation-heavy target.'
Write-Host "The capture includes startup; Superluminal stops the game when the timer expires (frequency $FrequencyHz Hz)."
Write-Host "Capture: $capturePath"
Write-Host 'Leave this window open until symbol resolution and the completion message appear.'
Write-Host ''
& $cmd @cmdArgs
$code = $LASTEXITCODE
if ($code -eq 0) {
    $savedPath = $null
    if ($NoResolve) {
        if (Test-Path -LiteralPath $capturePath -PathType Leaf) { $savedPath = $capturePath }
    } else {
        # The analyzed session is the .session file inside a directory named after
        # the capture stem. Open that file (not the directory) in MCP session.Open.
        $sessionDir = $captureStem
        $sessionFile = Join-Path $sessionDir ((Split-Path -Leaf $captureStem) + '.session')
        if (Test-Path -LiteralPath $sessionFile -PathType Leaf) { $savedPath = $sessionFile }
    }
    if ($savedPath) {
        $item = Get-Item -LiteralPath $savedPath
        Write-Host ''
        Write-Host ("CPU capture saved ({0:N1} MiB): {1}" -f ($item.Length / 1MB), $item.FullName)
        if (-not $NoResolve) { Write-Host "Raw ETL: $capturePath" }
        Write-Host 'Ask the agent to inspect this path using the linked Superluminal MCP tools.'
        exit 0
    }
}
Write-Error "Superluminal capture failed (exit $code). Check $captureDir\logs and the CLI output above."
exit $(if ($code -eq 0) { 1 } else { $code })
