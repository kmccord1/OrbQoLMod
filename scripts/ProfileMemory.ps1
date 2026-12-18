[CmdletBinding()]
param(
    [ValidateRange(5, 300)][int]$DurationSeconds = 20,
    [ValidateRange(1024, 65535)][int]$Port = 8899,
    [ValidatePattern('^[A-Za-z0-9._-]+$')][string]$Label = 'live',
    [string]$GamePath = 'C:\Program Files (x86)\Steam\steamapps\common\Orb of Creation'
)

# USER-RUN live capture. This starts the normal windowed game with the local
# Owlcat Profiler Bridge enabled and records the Mono managed heap externally.
# Coding agents must not invoke this script; they may only analyze its capture.
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$profilesRoot = Join-Path $repoRoot 'profiles'
$owlcatRoot = Join-Path $profilesRoot 'tools\OwlcatMonoProfiler'

function Find-LocalFile {
    param([string[]]$Candidates, [string]$Purpose)
    foreach ($candidate in $Candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    }
    throw "Missing $Purpose. Expected one of: $($Candidates -join '; '). See docs/PROFILING.md for the local build steps."
}

$captureExe = Find-LocalFile -Purpose 'Owlcat owl_capture.exe' -Candidates @(
    (Join-Path $profilesRoot '_owlcat-build-ninja\owl_capture\owl_capture.exe'),
    (Join-Path $owlcatRoot 'owl_capture.exe')
)
$runtimeDll = Find-LocalFile -Purpose 'Owlcat mono_profiler_mono.dll' -Candidates @((Join-Path $owlcatRoot 'runtime\mono_profiler_mono.dll'))
$bridgeDll = Find-LocalFile -Purpose 'OwlcatProfilerBridge.dll' -Candidates @(
    (Join-Path $repoRoot 'tools\owlcat-bridge\bin\Release\netstandard2.1\OwlcatProfilerBridge.dll'),
    (Join-Path $owlcatRoot 'bridge\OwlcatProfilerBridge.dll')
)
$gameExe = Join-Path $GamePath 'Orb Of Creation.exe'
$pluginDir = Join-Path $GamePath 'BepInEx\plugins'
if (-not (Test-Path -LiteralPath $gameExe -PathType Leaf)) { throw "Orb Of Creation.exe was not found in $GamePath" }
if (-not (Test-Path -LiteralPath $pluginDir -PathType Container)) { throw "BepInEx was not found in $GamePath" }
$existing = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'Orb Of Creation.exe' })
if ($existing.Count -gt 0) { throw 'Close Orb of Creation before starting a profiling run.' }

$stagedBridge = Join-Path $pluginDir 'OwlcatProfilerBridge.dll'
$captureDir = Join-Path $profilesRoot 'memory'
$logDir = Join-Path $captureDir 'logs'
foreach ($dir in @($captureDir, $logDir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$stem = "memory-$Label-$stamp"
$capturePath = Join-Path $captureDir ($stem + '.owl')
$captureLog = Join-Path $logDir ($stem + '.capture.log')
$captureErrorLog = Join-Path $logDir ($stem + '.capture.stderr.log')
if (Test-Path -LiteralPath $capturePath) { throw "Capture path already exists: $capturePath" }

$gameProc = $null
$saved = $false
$oldPort = $env:OWLCAT_PROFILER_PORT
try {
    # This extra local plugin is dormant unless -owlcat-memory is present.
    Copy-Item -LiteralPath $bridgeDll -Destination $stagedBridge -Force
    $env:OWLCAT_PROFILER_PORT = "$Port"
    $gameArgs = @('-owlcat-memory', '-owlcat-runtime', ('"' + $runtimeDll + '"'))
    Write-Host ''
    Write-Host "Starting the modded game with Owlcat memory recording for $DurationSeconds seconds."
    Write-Host 'Use the game window normally to reproduce the allocation growth target.'
    Write-Host 'The capture includes startup; recording stops automatically. Managed Mono heap data can be multi-GB and gameplay runs 20-30% slower.'
    Write-Host "Capture: $capturePath"
    Write-Host ''
    $gameProc = Start-Process -FilePath $gameExe -ArgumentList $gameArgs -WorkingDirectory $GamePath -PassThru
    Start-Sleep -Milliseconds 1500
    $owlArgs = @('--attach', '--out', ('"' + $capturePath + '"'), '--seconds', "$DurationSeconds", '--port', "$Port")
    # Use a native process handle rather than PowerShell's stderr pipeline: Owlcat
    # emits high-volume diagnostic warnings, which must not become terminating errors.
    $captureProc = Start-Process -FilePath $captureExe -ArgumentList $owlArgs -NoNewWindow -Wait -PassThru -RedirectStandardOutput $captureLog -RedirectStandardError $captureErrorLog
    $code = $captureProc.ExitCode
    $saved = ($code -eq 0 -and (Test-Path -LiteralPath $capturePath -PathType Leaf))
    if ($saved) {
        $item = Get-Item -LiteralPath $capturePath
        Write-Host ''
        Write-Host ("Memory capture saved ({0:N1} MiB): {1}" -f ($item.Length / 1MB), $item.FullName)
        Write-Host 'You can close Orb of Creation normally now. Waiting for it to exit so the local bridge can be removed...'
        Wait-Process -Id $gameProc.Id -ErrorAction SilentlyContinue
    } else {
        if (-not $gameProc.HasExited) {
            Stop-Process -Id $gameProc.Id -Force -ErrorAction SilentlyContinue
            [void]$gameProc.WaitForExit(5000)
        }
        Write-Error "Owlcat capture failed (exit $code). See $captureLog, $captureErrorLog and the game's BepInEx\LogOutput.log."
    }
} finally {
    if ($gameProc -and -not $saved -and -not $gameProc.HasExited) {
        Stop-Process -Id $gameProc.Id -Force -ErrorAction SilentlyContinue
        [void]$gameProc.WaitForExit(5000)
    }
    if ($gameProc) {
        $gameProc.Refresh()
        if ($gameProc.HasExited -and (Test-Path -LiteralPath $stagedBridge -PathType Leaf)) {
            # Remove only the local bridge file this script staged, never OrbQoLMod.dll or the game's other plugins.
            Remove-Item -LiteralPath $stagedBridge -Force -ErrorAction SilentlyContinue
        }
    }
    if ($null -eq $oldPort) { Remove-Item Env:OWLCAT_PROFILER_PORT -ErrorAction SilentlyContinue } else { $env:OWLCAT_PROFILER_PORT = $oldPort }
}
if ($saved) { Write-Host 'Memory profiling session complete. Ask the agent to inspect the saved capture path.'; exit 0 }
exit 1
