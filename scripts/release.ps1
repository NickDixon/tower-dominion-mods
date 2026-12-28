<#
Publishes the zips in dist/ as a GitHub release. Run scripts/package.ps1 and play-test the zips first.

  pwsh scripts/release.ps1            # checks everything and shows what would be published
  pwsh scripts/release.ps1 -Publish   # tags, pushes and publishes

The version comes from Directory.Build.props and the notes from the matching section of CHANGELOG.md.
Publishing also starts the Nexus Mods upload if that has been set up (.github/workflows/nexus-upload.yml).
#>
param([switch] $Publish)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
Set-Location $root
$gh = (Get-Command gh -ErrorAction SilentlyContinue)?.Source ?? "$env:ProgramFiles\GitHub CLI\gh.exe"

$version = ([xml](Get-Content Directory.Build.props -Raw)).SelectSingleNode('//Version').InnerText
$tag = "v$version"
$match = [regex]::Match((Get-Content CHANGELOG.md -Raw), "(?ms)^## $([regex]::Escape($version))\s*?\n(.*?)(?=^## |\z)")
$zips = 'melonloader', 'bepinex', 'with-BepInEx' | ForEach-Object { "dist/TowerDominion-Toolkit-$version-$_.zip" }

$problems = @()
if (-not $match.Success) { $problems += "CHANGELOG.md has no '## $version' section." }
foreach ($zip in $zips) { if (-not (Test-Path $zip)) { $problems += "$zip is missing. Run scripts/package.ps1." } }
if (git status --porcelain) { $problems += 'There are uncommitted changes.' }
if ((git branch --show-current) -ne 'main') { $problems += 'Not on the main branch.' }
if (git tag --list $tag) { $problems += "$tag already exists. Raise the version in Directory.Build.props." }
if ($problems) { $problems | ForEach-Object { Write-Warning $_ }; exit 1 }

$notes = $match.Groups[1].Value.Trim() + "`n`n" + (Get-Content scripts/release-notes-footer.md -Raw).Replace('{version}', $version)
"Release $tag with:"; $zips; ''; $notes
if (-not $Publish) { "`nNothing published. Add -Publish to publish it."; exit 0 }

git tag $tag
git push origin main $tag
if ($LASTEXITCODE) { throw 'Push failed.' }
New-Item -ItemType Directory -Force .cache | Out-Null
Set-Content .cache/release-notes.md $notes
& $gh release create $tag @zips --title "Tower Dominion Toolkit $version" --notes-file .cache/release-notes.md
if ($LASTEXITCODE) { throw 'Creating the release failed.' }
