# Packages Spoke-Otium into release\Spoke-Otium-<version>-win-x64.zip + SHA256SUMS, the files Roda's Spokes page reads.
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
$dir = Join-Path $PSScriptRoot "release\$name"

$cap = if ($MaxCpu -gt 0) { @("-m:$MaxCpu", '-nr:false', '-p:UseSharedCompilation=false') } else { @() }
& dotnet publish src\Otium.Cli\Otium.Cli.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $dir @cap
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
Get-ChildItem $dir -Filter *.pdb | Remove-Item

$sdl = Join-Path $PSScriptRoot 'release\sdl'
New-Item -ItemType Directory $sdl | Out-Null
$ProgressPreference = 'SilentlyContinue'
Invoke-WebRequest -UseBasicParsing "https://github.com/libsdl-org/SDL/releases/download/release-$sdlVersion/SDL3-$sdlVersion-win32-x64.zip" -OutFile "$sdl\sdl.zip"
if ((Get-FileHash "$sdl\sdl.zip" -Algorithm SHA256).Hash -ne $sdlSha256) { throw 'The SDL3 package does not have the expected checksum.' }
Expand-Archive "$sdl\sdl.zip" $sdl
Copy-Item "$sdl\SDL3.dll" $dir
Copy-Item "$sdl\LICENSE.txt" "$dir\LICENSE-SDL3.txt"
Remove-Item $sdl -Recurse -Force
Copy-Item LICENSE, THIRD-PARTY-NOTICES.md, README.md, part.json $dir

Compress-Archive -Path "$dir\*" -DestinationPath "release\$name.zip"
Remove-Item $dir -Recurse -Force
Copy-Item part.json release   # Roda reads it from the release before it downloads the zip
$sums = Get-ChildItem release -File | ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Name)`n" }
[IO.File]::WriteAllText("$PSScriptRoot\release\SHA256SUMS", -join $sums)
Get-ChildItem release
