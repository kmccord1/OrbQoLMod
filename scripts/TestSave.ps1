param(
    [int]$Slot = 1,
    [int]$Seconds = 15,
    [int]$ReadyTimeoutSeconds = 10,
    [string]$GamePath = "C:\Program Files (x86)\Steam\steamapps\common\Orb of Creation",
    [string]$SaveDir = "$env:USERPROFILE\AppData\LocalLow\MarpleGames\Orb Of Creation",
    [switch]$VerboseLogs
)

$ErrorActionPreference = "Stop"

function Write-Step([string]$Message) {
    Write-Host "[testsave] $Message"
}

function Get-SaveSnapshot([string]$Directory) {
    $snapshot = @{}
    if (Test-Path -LiteralPath $Directory) {
        Get-ChildItem -LiteralPath $Directory -File -Filter "ooc_save_*" -ErrorAction SilentlyContinue | ForEach-Object {
            $snapshot[$_.Name] = [pscustomobject]@{
                Hash             = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
                Length           = $_.Length
                LastWriteTimeUtc = $_.LastWriteTimeUtc.Ticks
            }
        }
    }
    return $snapshot
}

function Compare-SaveSnapshots($Before, $After) {
    $changes = New-Object System.Collections.Generic.List[string]

    foreach ($name in $Before.Keys) {
        if (-not $After.ContainsKey($name)) {
            $changes.Add("removed: $name")
            continue
        }
        $a = $Before[$name]
        $b = $After[$name]
        if ($a.Hash -ne $b.Hash) {
            $changes.Add("content changed: $name")
        }
        if ($a.Length -ne $b.Length) {
            $changes.Add("size changed: $name")
        }
        if ($a.LastWriteTimeUtc -ne $b.LastWriteTimeUtc) {
            $changes.Add("timestamp changed: $name")
        }
    }

    foreach ($name in $After.Keys) {
        if (-not $Before.ContainsKey($name)) {
            $changes.Add("created: $name")
        }
    }

    return $changes
}

function Get-TestProcesses {
    Get-CimInstance Win32_Process -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -and $_.CommandLine -like "*-testsave*" -and $_.Name -like "Orb Of Creation*" }
}

function Stop-TestProcesses([datetime]$StartedAt) {
    foreach ($process in (Get-TestProcesses)) {
        Stop-Process -Id $process.ProcessId -Force -ErrorAction SilentlyContinue
    }

    Get-Process UnityCrashHandler64 -ErrorAction SilentlyContinue |
        Where-Object { $_.StartTime -ge $StartedAt } |
        Stop-Process -Force -ErrorAction SilentlyContinue
}

$exePath = Join-Path $GamePath "Orb Of Creation.exe"
$bepInExLog = Join-Path $GamePath "BepInEx\LogOutput.log"
$pluginDll = Join-Path $GamePath "BepInEx\plugins\OrbQoLMod.dll"
$savePath = Join-Path $SaveDir "ooc_save_$Slot.sav"
$runId = Get-Date -Format "yyyyMMdd-HHmmss"
$unityLog = Join-Path $env:TEMP "orbqolmod-testsave-$runId.unity.log"

if (-not (Test-Path -LiteralPath $exePath)) {
    Write-Host "FAIL: game executable not found: $exePath"
    exit 2
}
if (-not (Test-Path -LiteralPath $pluginDll)) {
    Write-Host "FAIL: OrbQoLMod.dll not found at $pluginDll (build first: dotnet build OrbQoLMod/OrbQoLMod.csproj)"
    exit 2
}
if (-not (Test-Path -LiteralPath $savePath)) {
    Write-Host "FAIL: save slot $Slot not found: $savePath"
    exit 2
}

$alreadyRunning = Get-TestProcesses
if ($alreadyRunning) {
    Write-Host "FAIL: a -testsave game is already running (stop it first)."
    exit 2
}

$before = Get-SaveSnapshot $SaveDir
$saveHashBefore = (Get-FileHash -LiteralPath $savePath -Algorithm SHA256).Hash
Write-Step "slot=$Slot save=$savePath"
Write-Step "sha256(before)=$saveHashBefore"

if (Test-Path -LiteralPath $bepInExLog) {
    Remove-Item -LiteralPath $bepInExLog -Force -ErrorAction SilentlyContinue
}
if (Test-Path -LiteralPath $unityLog) {
    Remove-Item -LiteralPath $unityLog -Force -ErrorAction SilentlyContinue
}

$arguments = @("-batchmode", "-nographics", "-testsave")
if ($Slot -ne 1) {
    $arguments += @("-testsave-slot", "$Slot")
}
$arguments += @("-logFile", "`"$unityLog`"")

$tempDir = Join-Path $SaveDir "orbqolmod-testsave"
$tempSavePath = Join-Path $tempDir "ooc_save_$Slot.sav"
$requestPath = Join-Path $tempDir "save-request"
$tempSaveBefore = $null
$tempSaveWritten = $false

if (Test-Path -LiteralPath $requestPath) {
    Remove-Item -LiteralPath $requestPath -Force -ErrorAction SilentlyContinue
}

$startedAt = Get-Date
$process = $null
$ready = $false
$failedMarker = $false
$gameWasRunning = $true

try {
    Write-Step "launching headless test (temp saves enabled)"
    $process = Start-Process -FilePath $exePath -ArgumentList $arguments -WorkingDirectory $GamePath -PassThru

    $deadline = (Get-Date).AddSeconds($ReadyTimeoutSeconds)
    $nextProcessCheck = Get-Date
    while ((Get-Date) -lt $deadline) {
        if (Test-Path -LiteralPath $bepInExLog) {
            $logText = Get-Content -LiteralPath $bepInExLog -Raw -ErrorAction SilentlyContinue
            if ($logText -and $logText.Contains("[TestSave] READY")) {
                $ready = $true
                break
            }
            if ($logText -and $logText.Contains("[TestSave] ERROR")) {
                $failedMarker = $true
                break
            }
        }

        if ((Get-Date) -ge $nextProcessCheck) {
            if (-not (Get-TestProcesses)) {
                break
            }
            $nextProcessCheck = (Get-Date).AddSeconds(1)
        }

        Start-Sleep -Milliseconds 100
    }

    if ($ready) {
        Write-Step "READY; exercising the loaded save for $Seconds second(s), then saving to temp"
        $exerciseSeconds = [Math]::Max(0, $Seconds - 2)
        if ($exerciseSeconds -gt 0) {
            Start-Sleep -Seconds $exerciseSeconds
        }

        if (Test-Path -LiteralPath $tempSavePath) {
            $tempSaveBefore = (Get-Item -LiteralPath $tempSavePath).LastWriteTimeUtc
        }
        if (-not (Test-Path -LiteralPath $tempDir)) {
            New-Item -ItemType Directory -Path $tempDir | Out-Null
        }

        New-Item -ItemType File -Path $requestPath -Force | Out-Null
        Write-Step "requested temp save"

        $saveDeadline = (Get-Date).AddSeconds(10)
        while ((Get-Date) -lt $saveDeadline) {
            if (Test-Path -LiteralPath $bepInExLog) {
                $logText = Get-Content -LiteralPath $bepInExLog -Raw -ErrorAction SilentlyContinue
                if ($logText -and $logText.Contains("[TestSave] save-complete")) {
                    break
                }
            }
            Start-Sleep -Milliseconds 250
        }

        Start-Sleep -Seconds 1
        $gameWasRunning = @(Get-TestProcesses).Count -gt 0
    }
}
finally {
    Stop-TestProcesses $startedAt
    Start-Sleep -Seconds 1
}

$after = Get-SaveSnapshot $SaveDir
$saveChanges = Compare-SaveSnapshots $before $after

if ($ready -and (Test-Path -LiteralPath $tempSavePath)) {
    $tempItem = Get-Item -LiteralPath $tempSavePath
    $tempSaveWritten = ($null -eq $tempSaveBefore) -or ($tempItem.LastWriteTimeUtc -ne $tempSaveBefore)
}

$bepInExText = ""
if (Test-Path -LiteralPath $bepInExLog) {
    $bepInExText = Get-Content -LiteralPath $bepInExLog -Raw -ErrorAction SilentlyContinue
}
$unityText = ""
if (Test-Path -LiteralPath $unityLog) {
    $unityText = Get-Content -LiteralPath $unityLog -Raw -ErrorAction SilentlyContinue
}

$testSaveLines = @()
if ($bepInExText) {
    $testSaveLines = ($bepInExText -split "`r?`n") | Where-Object { $_ -match "\[TestSave\]" }
}

$saveLoaded = $testSaveLines -match "save-loaded=True"
$exceptions = @()
if ($bepInExText) {
    $exceptions += @(($bepInExText -split "`r?`n") | Where-Object { $_ -match "Exception|HarmonyException|Failed to patch|save-loaded=False" })
}
if ($unityText) {
    $exceptions += @(($unityText -split "`r?`n") | Where-Object { $_ -match "NullReferenceException|MissingReferenceException|ArgumentException|TypeInitializationException|Unhandled exception" })
}

$problems = New-Object System.Collections.Generic.List[string]
if (-not $ready) {
    if ($failedMarker) {
        $problems.Add("the mod reported a [TestSave] ERROR marker")
    }
    elseif ($process -and $process.HasExited) {
        $problems.Add("the game exited before reaching READY")
    }
    else {
        $problems.Add("READY was not reached within $ReadyTimeoutSeconds seconds")
    }
}
if ($ready -and -not $saveLoaded) {
    $problems.Add("the save was not loaded (save-loaded=True not found)")
}
if ($saveChanges.Count -gt 0) {
    $problems.Add("real save files changed: " + ($saveChanges -join ", "))
}
if ($ready -and -not $tempSaveWritten) {
    $problems.Add("the temp save was not written after the save request")
}
if ($exceptions.Count -gt 0) {
    $problems.Add("exceptions found in logs")
}
if ($ready -and -not $gameWasRunning) {
    $problems.Add("the game stopped before the test window finished")
}

Write-Host ""
Write-Host "=== [TestSave] markers ==="
if ($testSaveLines.Count -gt 0) {
    $testSaveLines | Select-Object -Last 12 | ForEach-Object { Write-Host $_ }
}
else {
    Write-Host "(none)"
}

Write-Host ""
Write-Host "=== real save verification ==="
Write-Step "files checked: $($before.Count)"
Write-Step "content/timestamp changes: $($saveChanges.Count)"
Write-Step "sha256(after)=$((Get-FileHash -LiteralPath $savePath -Algorithm SHA256).Hash)"
Write-Step "temp save: $tempSavePath"
if (Test-Path -LiteralPath $tempSavePath) {
    $tempItem = Get-Item -LiteralPath $tempSavePath
    Write-Step "temp save written: $tempSaveWritten size=$($tempItem.Length) sha256=$((Get-FileHash -LiteralPath $tempSavePath -Algorithm SHA256).Hash)"
}
else {
    Write-Step "temp save missing"
}

if ($problems.Count -eq 0) {
    Write-Host ""
    Write-Host "RESULT: PASS"
    Write-Host "The game booted into slot $Slot headlessly, loaded the save, wrote a temp save, and the real save files were not modified."
    exit 0
}

Write-Host ""
Write-Host "RESULT: FAIL"
foreach ($problem in $problems) {
    Write-Host " - $problem"
}

if ($VerboseLogs) {
    Write-Host ""
    Write-Host "=== BepInEx log tail ==="
    if ($bepInExText) {
        ($bepInExText -split "`r?`n") | Select-Object -Last 40 | ForEach-Object { Write-Host $_ }
    }
    Write-Host ""
    Write-Host "=== Unity log tail ==="
    if ($unityText) {
        ($unityText -split "`r?`n") | Select-Object -Last 40 | ForEach-Object { Write-Host $_ }
    }
}

Write-Host ""
Write-Host "BepInEx log: $bepInExLog"
Write-Host "Unity log:   $unityLog"
exit 1
