# Make-GameNames.ps1 - builds src\Otium.Engine\GameNames.tsv.gz, the list GameNames reads: one line per game file,
# "console id <tab> CRC32 <tab> proper name" (DOS rows add the file's name and size), from libretro-database's clrmamepro lists (CC BY-SA 4.0,
# https://github.com/libretro/libretro-database). Run it again to take in a newer libretro-database.
#
#   powershell -NoProfile -File tools\Make-GameNames.ps1 [-Commit <libretro-database commit or branch>]
#
# The lists are read from GitHub's raw files at that commit; nothing else is fetched. The commit used is written into
# THIRD-PARTY-NOTICES.md by hand when the file is renewed.
param(
    [string]$Commit = 'cfa993720857619c41e117863462e857fa3db9a9'
)
$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..')
$out = Join-Path $repo 'src\Otium.Engine\GameNames.tsv.gz'

# console id (GameSystems.cs) = path of its list in libretro-database
$lists = [ordered]@{}
foreach ($line in (Get-Content (Join-Path $PSScriptRoot 'game-name-lists.txt'))) {
    if ($line -match '^\s*(#|$)') { continue }
    $id, $path = $line -split '\s*=\s*', 2
    $lists[$id] = $path
}

$rows = New-Object System.Collections.Generic.List[string]
$client = New-Object System.Net.WebClient
foreach ($id in $lists.Keys) {
    $escaped = (($lists[$id] -split '/') | ForEach-Object { [Uri]::EscapeDataString($_) }) -join '/'
    $url = "https://raw.githubusercontent.com/libretro/libretro-database/$Commit/$escaped"
    $text = [Text.Encoding]::UTF8.GetString($client.DownloadData($url))
    $count = 0
    # a game block: game ( name "..." ... rom ( name "..." size N crc XXXXXXXX ... ) ); a disc game lists one rom per track,
    # and the first track is the one Roda checks
    foreach ($game in [regex]::Matches($text, '(?ms)^game \((.*?)^\)')) {
        $body = $game.Groups[1].Value
        $name = [regex]::Match($body, '(?m)^\s*name "((?:[^"\\]|\\.)*)"').Groups[1].Value
        $rom = [regex]::Match($body, 'rom \( name "((?:[^"\\]|\\.)*)" size (\d+) crc ([0-9A-Fa-f]{8})')
        $crc = [regex]::Match($body, 'rom \(.*?\bcrc ([0-9A-Fa-f]{8})').Groups[1].Value
        if ($id -eq 'dos' -and $name -and $rom.Success) {
            # a DOS game is a folder: Roda finds it by a program's file name and size before reading its checksum
            $rows.Add("$id`t$($rom.Groups[3].Value.ToUpperInvariant())`t$($name -replace '\t', ' ')`t$($rom.Groups[1].Value.ToUpperInvariant())`t$($rom.Groups[2].Value)")
            $count++
        }
        elseif ($name -and $crc) {
            $rows.Add("$id`t$($crc.ToUpperInvariant())`t$($name -replace '\t', ' ')")
            $count++
        }
    }
    Write-Host ("{0,-8} {1,6} games  {2}" -f $id, $count, $lists[$id])
    if ($count -eq 0) { throw "No games read from $url" }
}

$bytes = [Text.Encoding]::UTF8.GetBytes(($rows -join "`n") + "`n")
$file = [IO.File]::Create($out)
try {
    $gzip = New-Object IO.Compression.GZipStream($file, [IO.Compression.CompressionLevel]::Optimal)
    $gzip.Write($bytes, 0, $bytes.Length)
    $gzip.Dispose()
}
finally { $file.Dispose() }
Write-Host ("{0} names, {1:N0} KB: {2}" -f $rows.Count, ((Get-Item $out).Length / 1KB), $out)
