# Builds the mod and puts the release file in dist\ (LMDFreestyler.dll, the only release asset).
#   -Configuration  Release (default) or Debug; only a Debug build carries SelfCheck for the recon tool
#   -Install        also copies the DLL into the game's Mods folder, for test loops
#   -GameDir        where the game is installed (the project references MelonLoader's generated assemblies there)
param(
    [string]$Dotnet = "dotnet",
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Lonely Mountains - Downhill",
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",
    [switch]$Install
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
& $Dotnet build (Join-Path $root "src\LMDFreestyler\LMDFreestyler.csproj") -c $Configuration -nologo -v minimal "-p:GameDir=$GameDir"
if ($LASTEXITCODE -ne 0) { throw "build failed" }

$dll = Join-Path $root "src\LMDFreestyler\bin\$Configuration\net6.0\LMDFreestyler.dll"
if ($Configuration -eq "Release") {
    New-Item -ItemType Directory -Force (Join-Path $root "dist") | Out-Null
    Copy-Item $dll (Join-Path $root "dist") -Force
    "built $root\dist\LMDFreestyler.dll"
}
else {
    "built $dll"
}

if ($Install) {
    Copy-Item $dll (Join-Path $GameDir "Mods") -Force
    "installed to $GameDir\Mods"
}
