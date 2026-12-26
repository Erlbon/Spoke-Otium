# Packages Spoke-Otium into release\Spoke-Otium-<version>-win-x64.zip, which has .NET in it, and Spoke-Otium-<version>-win-x64-net10.zip,
# for Roda, which gives its Spokes one .NET 10 to share; + SHA256SUMS. Roda's Spokes page reads these files.
# -MaxCpu caps the build's threads (0: no cap).
param([int]$MaxCpu = 0)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

# SDL3 reads the controllers. The same release and checksum as Roda's own copy (src\Roda\Roda.csproj there).
$sdlVersion = '3.4.22'
$sdlSha256 = '274a51d063f1e66dc4a529af80e52e5f9de382be3f045b84f0560d76b277f417'

$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
$name = "Spoke-Otium-$version-win-x64"
if (Test-Path release) { Remove-Item release -Recurse -Force }

$cap = if ($MaxCpu -gt 0) { @("-m:$MaxCpu", '-nr:false', '-p:UseSharedCompilation=false') } else { @() }
$sdl = Join-Path $PSScriptRoot 'release\sdl'
New-Item -ItemType Directory $sdl | Out-Null
$ProgressPreference = 'SilentlyContinue'
Invoke-WebRequest -UseBasicParsing "https://github.com/libsdl-org/SDL/releases/download/release-$sdlVersion/SDL3-$sdlVersion-win32-x64.zip" -OutFile "$sdl\sdl.zip"
if ((Get-FileHash "$sdl\sdl.zip" -Algorithm SHA256).Hash -ne $sdlSha256) { throw 'The SDL3 package does not have the expected checksum.' }
Expand-Archive "$sdl\sdl.zip" $sdl

foreach ($withDotNet in $true, $false) {
    $zip = if ($withDotNet) { $name } else { "$name-net10" }
    $dir = Join-Path $PSScriptRoot "release\$zip"
    $with = $withDotNet.ToString().ToLowerInvariant()
    & dotnet publish src\Otium.Cli\Otium.Cli.csproj -c Release -r win-x64 --self-contained $with -p:PublishSingleFile=true `
        -p:EnableCompressionInSingleFile=$with -p:IncludeNativeLibrariesForSelfExtract=true -o $dir @cap
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
    Get-ChildItem $dir -Filter *.pdb | Remove-Item
    Copy-Item "$sdl\SDL3.dll" $dir
    Copy-Item "$sdl\LICENSE.txt" "$dir\LICENSE-SDL3.txt"
    Copy-Item LICENSE, THIRD-PARTY-NOTICES.md, README.md, part.json $dir
    Compress-Archive -Path "$dir\*" -DestinationPath "release\$zip.zip"
    Remove-Item $dir -Recurse -Force
}
Remove-Item $sdl -Recurse -Force
Copy-Item part.json release   # Roda reads it from the release before it downloads the zip
$sums = Get-ChildItem release -File | ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Name)`n" }
[IO.File]::WriteAllText("$PSScriptRoot\release\SHA256SUMS", -join $sums)
Get-ChildItem release
