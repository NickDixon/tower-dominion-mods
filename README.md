# Tower Dominion Toolkit

Two unofficial mods for the single-player game Tower Dominion, for [MelonLoader](https://github.com/LavaGang/MelonLoader) **or** [BepInEx 6](https://github.com/BepInEx/BepInEx).

Written against game version 1.66 (Steam build 22911335), MelonLoader 0.7.3 and BepInEx 6.0.0-be.788. A game update may break them. These are cheats: they change gameplay. Written with AI.

## Card Screen And Rerolls

| Key | What it does |
|---|---|
| F8 | Opens the card selection screen. Works in the build phase, between waves. |
| F9 | Deals new cards on the card screen that's open. Wait for the cards to finish appearing first. |
| F10 | Turns free map tile rerolls on or off. |

If the game deals an empty blueprint or doctrine reward, the mod replaces it with 200 supply. This is meant to prevent a crash seen after opening the card screen many times in one run.

## Increase Money Expanded

| Key | What it does |
|---|---|
| F1 | Adds 1,000 supply |
| F2 | Adds 100 recon |
| F3 | Adds 1 tech |
| Left Ctrl + F1, F2 or F3 | Adds ten times as much |
| F4 | Writes your current balances to the log |
| Insert | Adds 5 platform cards |
| Home | Adds 5 ammo depot cards |
| F11 or Delete | Removes the neutral structure you've selected or are pointing at |

**Quick place.** After you place a platform, its card stays selected, so each further platform is one click. Hold the left mouse button and drag to level the ground: the first tile gets one platform, and every tile you pass over is filled up to the highest one. Cliffs that platforms can't reach are ignored. Each platform still costs its normal price. Press Esc or click the card again to stop. It also stops when you run out of cards or supply. To go one level higher, drag again. Other cards on the list get one per tile.

On a map with hundreds of buildings, the game itself stalls for about a quarter of a second after each placement. A long drag then takes a while and the game stutters until it's done.

The `Cards` setting in the `QuickPlace` section (MelonLoader: `QuickPlace_Cards`) lists which cards do this. The default is `BPSB06` (Platform). `BPSB06, BPSB01` adds ammo depots, and `None` turns it off. See [Change the keys](#change-the-keys) for the settings file.

## Install

See [docs/INSTALL.txt](docs/INSTALL.txt). Each mod is its own DLL, so you can leave one out.

## Change the keys

Start the game once with the mods installed, close it, then edit:

- **MelonLoader:** `UserData/MelonPreferences.cfg`, in the `community_towerdominion_...` sections
- **BepInEx:** `BepInEx/config/community.towerdominion....cfg`

Use [Unity key names](https://docs.unity3d.com/ScriptReference/KeyCode.html), such as `F8`, `Insert` or `Alpha1`. Separate several keys with commas, or use `None` to turn one off.

## Build

You need PowerShell 7, the .NET SDK (6 or later), and the game with each loader you're building for installed and started once. The loaders generate files from the game that the build needs. They aren't included here and shouldn't be shared.

```powershell
pwsh scripts/package.ps1 -GameDir "C:\Path\To\Tower Dominion"
```

That makes the MelonLoader zip in `dist/`. For all three zips, add `-BepInExGameDir` with a game copy that has BepInEx, and `-DownloadBepInEx`.

## Release

1. Raise `<Version>` in `Directory.Build.props` and add a matching section to `CHANGELOG.md`.
2. Run `scripts/package.ps1` for both loaders and play-test the zips.
3. Commit to `main`, then run `scripts/release.ps1` to preview the release and `scripts/release.ps1 -Publish` to publish it.

Publishing also uploads the zips to Nexus Mods once that's set up. See [nexus/README.md](nexus/README.md).

## License

[MIT](LICENSE) for this repository's code.
