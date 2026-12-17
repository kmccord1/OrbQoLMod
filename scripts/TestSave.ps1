param(
    [int]$Slot = 1,
    [int]$Seconds = 0,
    [int]$ReadyTimeoutSeconds = 10,
    [int]$SaveTimeoutSeconds = 10,
    [int]$CloseTimeoutSeconds = 10,
    [int]$TestTimeoutSeconds = 30,
    [string]$GamePath = "C:\Program Files (x86)\Steam\steamapps\common\Orb of Creation",
    [string]$SaveDir = "$env:USERPROFILE\AppData\LocalLow\MarpleGames\Orb Of Creation",
    [switch]$VerboseLogs
)

$ErrorActionPreference = "Stop"
$scriptWatch = [System.Diagnostics.Stopwatch]::StartNew()
$testsEnabled = $env:OOC_MULTIBUY_TEST -eq "1"

function Get-GameLogText {
    $text = ""
    if (Test-Path -LiteralPath $bepInExLog) {
        $text += (Get-Content -LiteralPath $bepInExLog -Raw -ErrorAction SilentlyContinue) + "`n"
    }
    if (Test-Path -LiteralPath $unityLog) {
        $text += (Get-Content -LiteralPath $unityLog -Raw -ErrorAction SilentlyContinue) + "`n"
    }
    return $text
}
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

function Stop-TestProcesses([datetime]$StartedAt, [int]$TimeoutSeconds = 10) {
    $stopWatch = [System.Diagnostics.Stopwatch]::StartNew()
    foreach ($process in (Get-TestProcesses)) {
        Stop-Process -Id $process.ProcessId -Force -ErrorAction SilentlyContinue
    }

    Get-Process UnityCrashHandler64 -ErrorAction SilentlyContinue |
        Where-Object { $_.StartTime -ge $StartedAt } |
        Stop-Process -Force -ErrorAction SilentlyContinue

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (-not (Get-TestProcesses)) {
            break
        }
        Start-Sleep -Milliseconds 50
    }

    $stopWatch.Stop()
    return [math]::Round($stopWatch.Elapsed.TotalMilliseconds, 1)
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
$totalWatch = [System.Diagnostics.Stopwatch]::StartNew()
$launchWatch = $null
$mainSceneMs = $null
$saveLoadedMs = $null
$readyMs = $null
$testDoneMs = $null
$saveRequestMs = $null
$saveCompleteMs = $null
$closeMs = $null
$process = $null
$ready = $false
$testsFinished = $false
$failedMarker = $false
$gameWasRunning = $true

try {
    Write-Step "launching headless test (temp saves enabled)"
    $launchWatch = [System.Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process -FilePath $exePath -ArgumentList $arguments -WorkingDirectory $GamePath -PassThru

    $deadline = (Get-Date).AddSeconds($ReadyTimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path -LiteralPath $bepInExLog) {
            $logText = Get-GameLogText
            if ($logText) {
                if ($null -eq $mainSceneMs -and $logText.Contains("[TestSave] scene-loaded=Main")) {
                    $mainSceneMs = $launchWatch.Elapsed.TotalMilliseconds
                }
                if ($null -eq $saveLoadedMs -and $logText.Contains("[TestSave] save-loaded=True")) {
                    $saveLoadedMs = $launchWatch.Elapsed.TotalMilliseconds
                }
                if ($logText.Contains("[TestSave] READY")) {
                    $readyMs = $launchWatch.Elapsed.TotalMilliseconds
                    $ready = $true
                    break
                }
                if ($logText.Contains("[TestSave] ERROR")) {
                    $failedMarker = $true
                    break
                }
            }
        }

        if ($process -and $process.HasExited) {
            break
        }

        Start-Sleep -Milliseconds 50
    }

    if ($ready) {
        if ($testsEnabled) {
            $testDeadline = (Get-Date).AddSeconds($TestTimeoutSeconds)
            while ((Get-Date) -lt $testDeadline) {
                if ((Test-Path -LiteralPath $unityLog) -or (Test-Path -LiteralPath $bepInExLog)) {
                    $logText = Get-GameLogText
                    if ($logText -and $logText.Contains("[MultiBuyTest] DONE")) {
                        $testDoneMs = $launchWatch.Elapsed.TotalMilliseconds
                        $testsFinished = $true
                        break
                    }
                }
                if ($process -and $process.HasExited) {
                    break
                }
                Start-Sleep -Milliseconds 50
            }
            if (-not $testsFinished) {
                Write-Step "test suite did not report [MultiBuyTest] DONE before the save request"
            }
        }

        Write-Step "READY; exercising the loaded save for $Seconds second(s), then saving to temp"
        if ($Seconds -gt 0) {
            Start-Sleep -Seconds $Seconds
        }

        if (Test-Path -LiteralPath $tempSavePath) {
            $tempSaveBefore = (Get-Item -LiteralPath $tempSavePath).LastWriteTimeUtc
        }
        if (-not (Test-Path -LiteralPath $tempDir)) {
            New-Item -ItemType Directory -Path $tempDir | Out-Null
        }

        $saveRequestMs = $launchWatch.Elapsed.TotalMilliseconds
        New-Item -ItemType File -Path $requestPath -Force | Out-Null
        Write-Step "requested temp save"

        $saveDeadline = (Get-Date).AddSeconds($SaveTimeoutSeconds)
        while ((Get-Date) -lt $saveDeadline) {
            if (Test-Path -LiteralPath $bepInExLog) {
                $logText = Get-GameLogText
                if ($logText -and $logText.Contains("[TestSave] save-complete")) {
                    $saveCompleteMs = $launchWatch.Elapsed.TotalMilliseconds
                    break
                }
            }
            if ($process -and $process.HasExited) {
                break
            }
            Start-Sleep -Milliseconds 50
        }

        $process.Refresh()
        $gameWasRunning = $process -and -not $process.HasExited
    }
}
finally {
    $closeMs = Stop-TestProcesses $startedAt $CloseTimeoutSeconds
    $totalWatch.Stop()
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

$gameLogText = $bepInExText + "`n" + $unityText
$testSaveLines = ($gameLogText -split "`r?`n") | Where-Object { $_ -match "\[TestSave\]" }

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
if ($testsEnabled -and $ready -and -not $testsFinished) {
    $problems.Add("the multibuy suite did not finish before the save request")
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
Write-Host "=== timings ==="
function Format-Ms($value) {
    if ($null -eq $value) { return "n/a" }
    return ("{0:F1}" -f [double]$value)
}
Write-Step ("launch-to-main-ms=" + (Format-Ms $mainSceneMs))
Write-Step ("main-to-save-loaded-ms=" + (Format-Ms $(if ($null -ne $mainSceneMs -and $null -ne $saveLoadedMs) { $saveLoadedMs - $mainSceneMs } else { $null })))
Write-Step ("launch-to-ready-ms=" + (Format-Ms $readyMs))
Write-Step ("ready-to-test-done-ms=" + (Format-Ms $(if ($null -ne $readyMs -and $null -ne $testDoneMs) { $testDoneMs - $readyMs } else { $null })))
Write-Step ("ready-to-save-request-ms=" + (Format-Ms $(if ($null -ne $readyMs -and $null -ne $saveRequestMs) { $saveRequestMs - $readyMs } else { $null })))
Write-Step ("save-request-to-saved-ms=" + (Format-Ms $(if ($null -ne $saveRequestMs -and $null -ne $saveCompleteMs) { $saveCompleteMs - $saveRequestMs } else { $null })))
Write-Step ("close-request-to-closed-ms=" + (Format-Ms $closeMs))
Write-Step ("total-ms=" + (Format-Ms $totalWatch.Elapsed.TotalMilliseconds))

$stageLines = @()
if ($bepInExText) {
    $stageLines = ($gameLogText -split "`r?`n") | Where-Object { $_ -match "\[MultiBuyTest\] (stage|DONE)" }
}
if ($stageLines.Count -gt 0) {
    Write-Host ""
    Write-Host "=== test stage timings ==="
    $stageLines | ForEach-Object { Write-Host $_ }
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
Write-Step ("wall-ms=" + (Format-Ms $scriptWatch.Elapsed.TotalMilliseconds))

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
        ($gameLogText -split "`r?`n") | Select-Object -Last 40 | ForEach-Object { Write-Host $_ }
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
