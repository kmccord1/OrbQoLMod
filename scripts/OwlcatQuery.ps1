[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)][string]$Capture,
    [Parameter(Position = 1)][string]$Command = 'summary',
    [Parameter(Position = 2, ValueFromRemainingArguments = $true)][string[]]$QueryOptions
)

# Read-only Owlcat analysis wrapper. Sets a writable extraction root, because
# owl_query otherwise fails to create its temp database in the default TEMP.
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$profilesRoot = Join-Path $repoRoot 'profiles'
$captureFull = (Resolve-Path -LiteralPath $Capture -ErrorAction Stop).Path
$candidates = @(
    (Join-Path $profilesRoot '_owlcat-build-ninja\owl_query\owl_query.exe'),
    (Join-Path $profilesRoot 'tools\OwlcatMonoProfiler\owl_query.exe')
)
$queryExe = $null
foreach ($candidate in $candidates) {
    if (Test-Path -LiteralPath $candidate -PathType Leaf) { $queryExe = $candidate; break }
}
if (-not $queryExe) { throw "owl_query.exe was not found. Expected one of: $($candidates -join '; '). See docs/PROFILING.md." }
$tempRoot = Join-Path $profilesRoot 'tmp'
New-Item -ItemType Directory -Force -Path $tempRoot | Out-Null
$env:TEMP = $tempRoot
$env:TMP = $tempRoot
if ($null -eq $QueryOptions) { $QueryOptions = @() }
& $queryExe $captureFull $Command @QueryOptions
exit $LASTEXITCODE