# Checks the packed program before a release, as Roda uses it: it finds a game, reads the pads, and says why a game cannot
# start. It starts no emulator, and writes to a temporary folder only.
param([Parameter(Mandatory)][string]$Zip, [Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'

$dir = Join-Path ([IO.Path]::GetTempPath()) "otium-$([guid]::NewGuid().ToString('N'))"
Expand-Archive $Zip $dir
$exe = Join-Path $dir 'otium.exe'
$has = (Get-Item $exe).VersionInfo.FileVersion
if ($has -ne $Version) { throw "otium.exe has version $has, not $Version" }

$utf8 = New-Object Text.UTF8Encoding $false
function Start-Otium([string[]]$Arguments) {
    $start = New-Object Diagnostics.ProcessStartInfo $exe
    $Arguments | ForEach-Object { $start.ArgumentList.Add($_) }
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $start.RedirectStandardOutput = $true
    $start.StandardInputEncoding = $start.StandardOutputEncoding = $utf8
    [Diagnostics.Process]::Start($start)
}

function Wait-End($p, [int]$Code) {
    if (-not $p.WaitForExit(30000)) { $p.Kill(); throw 'otium.exe did not end in 30 seconds' }
    if ($p.ExitCode -ne $Code) { throw "otium.exe ended with code $($p.ExitCode), not $Code" }
}

& $exe help
if ($LASTEXITCODE -ne 0) { throw "otium help ended with code $LASTEXITCODE" }

# A scan finds the sample game
$games = Join-Path $dir 'games'
New-Item -ItemType Directory $games | Out-Null
$nes = Join-Path $games 'Sample.nes'
Set-Content $nes 'sample'
$library = Join-Path $dir 'library.json'
ConvertTo-Json @{ folders = @($games) } | Set-Content $library
$p = Start-Otium 'scan', '--library', $library, '--known', (Join-Path $dir 'known.json'), '--covers', (Join-Path $dir 'covers')
$scan = $p.StandardOutput.ReadToEnd() | ConvertFrom-Json
Wait-End $p 0
if (@($scan.games).Count -ne 1 -or $scan.games[0].system -ne 'nes') { throw "The scan did not find the sample game: $($scan.games | ConvertTo-Json)" }
Write-Host "Scan: found $($scan.games[0].name) for $($scan.games[0].system)"

# Games that cannot start, with what Roda then shows
function Test-NotStarted($Game, $Programs, [string]$Expected) {
    $request = @{ game = $Game; library = $library; programs = $Programs; saves = $dir; aresSettings = (Join-Path $dir 'settings.bml'); scummVmConfig = ''; dosBoxConfig = '' }
    $p = Start-Otium 'run'
    $p.StandardInput.WriteLine((ConvertTo-Json $request -Compress -Depth 5))
    $said = $p.StandardOutput.ReadToEnd() | ConvertFrom-Json
    Wait-End $p 1
    if ($said.event -ne 'notStarted' -or $said.problems[0].text -ne $Expected) { throw "Expected '$Expected', not: $($said | ConvertTo-Json -Depth 5)" }
    Write-Host "Not started: $($said.problems[0].text)"
}
$noAres = Join-Path $dir 'no\ares.exe'
$noGame = Join-Path $games 'Gone.nes'
Test-NotStarted @{ path = $nes; system = 'nes'; name = 'Sample' } @{} 'ares is not on this PC.'
Test-NotStarted @{ path = $games; system = 'dos'; name = 'Sample'; dos = @{ folder = $games; setups = @() } } @{} 'DOSBox Staging is not on this PC.'
Test-NotStarted @{ path = $nes; system = 'nes'; name = 'Sample' } @{ ares = $noAres } "ares was not found: $noAres"
Test-NotStarted @{ path = $noGame; system = 'nes'; name = 'Gone' } @{ ares = $exe } "The game file was not found: $noGame"

# The pads: a list at the start (empty here), which also shows that SDL3.dll loads; the end of input ends the command
$p = Start-Otium 'pads'
$line = $p.StandardOutput.ReadLineAsync()
if (-not $line.Wait(30000)) { $p.Kill(); throw 'otium pads said nothing in 30 seconds' }
if ($line.Result -notmatch '"pads"') { throw "otium pads said: $($line.Result)" }
$p.StandardInput.Close()
Wait-End $p 0
Write-Host "Pads: $($line.Result)"
