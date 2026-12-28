<#
Builds the mods and writes the release zips to dist/:
  TowerDominion-Toolkit-<version>-melonloader.zip    for players with MelonLoader
  TowerDominion-Toolkit-<version>-bepinex.zip        for players with BepInEx 6 (IL2CPP)
  TowerDominion-Toolkit-<version>-with-BepInEx.zip   BepInEx 6 plus the mods

  pwsh scripts/package.ps1 -GameDir "D:\Games\Tower Dominion" -BepInExGameDir "D:\Games\TD-BepInEx" -DownloadBepInEx

Without -BepInExGameDir only the MelonLoader zip is made. That folder is a game copy where BepInEx has run once.
-DownloadBepInEx fetches the pinned BepInEx build for the bundle into .cache/ if it isn't there yet.
#>
param(
    [Parameter(Mandatory)] [string] $GameDir,
    [string] $BepInExGameDir,
    [switch] $DownloadBepInEx
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$mods = 'CardScreenAndRerolls', 'IncreaseMoneyExpanded'
$version = ([xml](Get-Content "$root/Directory.Build.props" -Raw)).SelectSingleNode('//Version').InnerText

$bepUrl = 'https://builds.bepinex.dev/projects/bepinex_be/788/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.788%2B5b766a3.zip'
$bepSha = 'f4cc496bd098a0df4164b81e3737297707f13a47c2478dba2f60eefab784817a'
$bepLicenseUrl = 'https://raw.githubusercontent.com/BepInEx/BepInEx/master/LICENSE'
$bepZip = "$root/.cache/BepInEx-6.0.0-be.788.zip"
$bepLicense = "$root/.cache/LICENSE-BepInEx.txt"

function Build-Mods([string] $loader, [string] $dir) {
    foreach ($mod in $mods) {
        dotnet build "$root/src/$mod" -c Release --nologo -v q "-p:Loader=$loader" "-p:GameDir=$dir" | Out-Host
        if ($LASTEXITCODE) { throw "$mod failed to build for $loader" }
    }
}

function New-ReleaseZip([string] $kind, [string] $loader, [string] $modFolder, [string] $baseZip) {
    $path = "$root/dist/TowerDominion-Toolkit-$version-$kind.zip"
    if ($baseZip) { Copy-Item $baseZip $path -Force } elseif (Test-Path $path) { Remove-Item $path }
    $zip = [IO.Compression.ZipFile]::Open($path, 'Update')
    try {
        $add = { param($file, $name) [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file, $name) }
        foreach ($mod in $mods) { & $add "$root/src/$mod/bin/$loader/Release/$mod.dll" "$modFolder/$mod.dll" }
        if ($baseZip) { & $add $bepLicense 'BepInEx/LICENSE-BepInEx.txt' }
        & $add "$root/docs/INSTALL.txt" 'TowerDominion-Toolkit-README.txt'
        & $add "$root/LICENSE" 'TowerDominion-Toolkit-LICENSE.txt'
    }
    finally { $zip.Dispose() }
    "{0}  {1:N0} bytes  sha256 {2}" -f (Split-Path $path -Leaf), (Get-Item $path).Length, (Get-FileHash $path).Hash.ToLower()
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
New-Item -ItemType Directory -Force "$root/dist", "$root/.cache" | Out-Null

Build-Mods MelonLoader $GameDir
if ($BepInExGameDir) {
    Build-Mods BepInEx $BepInExGameDir
    if ($DownloadBepInEx -and -not (Test-Path $bepZip)) { Invoke-WebRequest $bepUrl -OutFile $bepZip -UserAgent 'Mozilla/5.0' }
    if ($DownloadBepInEx -and -not (Test-Path $bepLicense)) { Invoke-WebRequest $bepLicenseUrl -OutFile $bepLicense }
    if (-not (Test-Path $bepZip) -or -not (Test-Path $bepLicense)) { throw 'BepInEx is not in .cache/. Add -DownloadBepInEx to fetch it.' }
    if ((Get-FileHash $bepZip).Hash -ne $bepSha) { throw 'The BepInEx zip does not match the pinned SHA-256.' }
}

New-ReleaseZip melonloader MelonLoader Mods
if ($BepInExGameDir) {
    New-ReleaseZip bepinex BepInEx BepInEx/plugins
    New-ReleaseZip with-BepInEx BepInEx BepInEx/plugins $bepZip
}
