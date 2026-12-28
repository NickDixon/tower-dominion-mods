# Game notes

How Tower Dominion works inside, as far as these mods needed to know. Checked against game version 1.66 (Steam build 22911335). A game update can change any of it.

Each finding comes from one of three places:

- **Names**: class and method names in the files the loader generates. Reliable, but they don't show what a method does.
- **Traced**: read from a disassembly of the game. Good for what calls what, less so for exact conditions.
- **Played**: seen in the log during a real run.

## Basics

- Unity, compiled with IL2CPP. There is no C# code to decompile, only names plus native code.
- Game code is in `Assembly-CSharp`, mostly under `Nvizzio.Game`. Screens are managed by a separate assembly, `Copper.ViewManager.Code`.
- MelonLoader puts `Il2Cpp` in front of the game's namespaces (`Il2CppNvizzio.Game...`). BepInEx doesn't (`Nvizzio.Game...`). That is why the mods have two sets of `using` lines.
- For MelonLoader's `MelonGame` attribute, the developer is `Parallel45` and the game is `tower-dominion`.

| What | Where |
|---|---|
| Generated assemblies, MelonLoader | `MelonLoader\Il2CppAssemblies` |
| Generated assemblies, BepInEx | `BepInEx\interop` |
| Log, MelonLoader | `MelonLoader\Latest.log` |
| Log, BepInEx | `BepInEx\LogOutput.log` |
| Saves | `%USERPROFILE%\AppData\LocalLow\Parallel45\tower-dominion\SaveFolder` |
| Unity's own log | `Player.log`, one folder above the saves |

The game saves during a run, for example on every tile reroll. Back up `SaveFolder` before testing anything risky.

## Services

`Nvizzio.Game.Services.Services` has static properties for the main systems. They can be null outside a run.

| Property | What it covers |
|---|---|
| `GameRoundService` | Rounds, waves, the HQ, endless mode |
| `GamePlayContextService` | What the player is doing: main loop, placing or selecting a building |
| `CurrenciesService` | Supply, recon, tech and other counters |
| `BlueprintsService` | Building cards |
| `SkillService` | Doctrines |
| `SpecialRewardService` | Queue of bonus card rewards |
| `ProgressDataService` | The run's save data |

There are also `AddressablesService`, `GameEffectsService`, `EnemySwarmService`, `RandomService`, `UnlockablesService`, `SettingsDataService` and `ExtendedLogSaveDataService`. The mods don't use them, so they haven't been looked into.

**Is a run in progress?** The mods check that `GameRoundService` and its `HQ` are not null.

**Is it the build phase?** Check that `View.SendWaveView` is active in `ViewManager.Instance`. That is the "send wave" button. It rules out waves, tile placement, loading and the game's own card screen.

## Card screen

After a wave, `MainLoopContext.DisplayReinforcementScreen` saves the game, waits for queued bonus rewards, clears the round's leftovers and starts a `WaveEndContext`. That context opens `WaveEndView`, waits for a pick, pays it out and closes the view.

**F8** starts a new `WaveEndContext` through `CoroutineRunner.RunCoroutine`, skipping the steps before it. The mod keeps a reference to the context so it isn't collected while the game is using it.

- `WaveEndView.CreateContent` deals the cards.
- `WaveEndView.OnCardPick` removes the cards you didn't pick and starts the payout.
- `SpecialRewardView` is the bonus card screen. It has its own `CreateContent` and `OnCardPick`.
- The card screen and the "send wave" button are on different UI layers, so one doesn't push the other out.

**F9** clears the cards and calls `CreateContent` again. The game has no card reroll of its own. Two things make it unsafe at the wrong time:

- `foregroundRaycastBlocker` is active while the cards animate in, and that animation walks the same card list. Rerolling then would change the list under it.
- After a pick, the payout is already running.

## Cards and doctrines

- `BundleDataRoot.GetAKit` returns a `BundleKit`, which holds `BundleCard`s, which hold `BundleCardItem`s.
- An item's `RewardType` is `Supply`, `Reconnaissance`, `Blueprint`, `Doctrine`, `Tech`, `NegativeSkill` or `HelpSkill`. Blueprints use `BlueprintData`. The two skill types and doctrines use `SkillData`.
- `SkillService` counts how often each doctrine has been offered. `AddProposedDoctrine` adds one and `RemoveProposedDoctrine` takes one away. If you throw cards away, call `RemoveProposedDoctrine` for each doctrine on them, as the game does, or the run uses them up faster.

**Crash when doctrines run out.** In one test, F8 was used 60 times in about six minutes. The game's next end-of-wave screen then crashed in `BundleCardItemUI`. The likely cause is an item with no doctrine left to show. A run stuck like this can't continue, because the game waits for a pick that can't happen.

The mod now changes items like that to 200 supply, right after `GetAKit`. **This fix has not been seen working in a run.** The log would say `replaced with 200 supply`.

## Map tile rerolls

- `PlayerEntity.ZoneRerollCost` gives the price, normally in recon. There is no limit on the number of rerolls, only the cost.
- It builds a new `CurrencyData` each time it's read, so changing the returned object doesn't change the real price. **F10** sets it to 0 there.
- `ZoneRerollButton` keeps its own copy of the price in `cost`. A button already on screen has to be updated separately.
- The button turns itself off when clicked and back on when the currency changes. A free reroll may not trigger that, so the mod calls `UpdateButtonState` after each click.

## Currencies

`CurrenciesService.Add(space, type, amount)` needs calling twice:

- `CurrencySpace.Live` is the real balance.
- `CurrencySpace.Display` is the number on screen.

The useful types are `Supply`, `Reconnaissance` and `Tech`. `CurrencyType` also holds things that aren't money, such as hero counters and card weight bonuses.

## Neutral structures

- `BuildingEntity.IsNeutralTower` tells you if a building is neutral, and `isSelected` if it's selected.
- `NeutralBuildingHelper` is the info box shown when you point at one. Its `currentBuilding` is the building under the mouse while `isVisible` is true.
- `BuildingEntity.RemoveAndDestroyEntityNow` closes the building's panel, removes it from the save data, then removes the building.
- Deselect first with `selectBuildingContext.OnClickEmptiness()`, so the game doesn't hold on to a destroyed building.
- In the first test, Delete never reached the mod. The reason wasn't found. F11 was added as a second key.

## Placing buildings

All of this section is Traced, unless it says otherwise.

- Cards of one type are one `BlueprintUI` in `BlueprintHand` with a `Count`. Selecting it calls `OnToggleValueChange`, which makes the building and its preview and starts a `PlaceTheNewBuildingContext`.
- A click goes `MouseCollisionManager` -> `ClickableCollider` -> `ZoneManager.OnTileBasementLeftClick` -> the context. The context checks `ValidatePlacement` and calls `PlaceIt`.
- A frame or so later `BlueprintHand.BuildingPlacementComplete` deselects the card and takes one off the count. That deselecting is why the game needs two clicks per building. Quick place selects the card again at the end of that frame.
- The game counts a click on release, and only if the button was down for less than 0.25 seconds.
- Left-drag isn't used for anything (right mouse moves the camera by default).
- Quick place acts on press, so it blocks the game's own click on tiles already done in that drag.
- A tile stays free after a platform is placed on it, because platforms can be stacked. Other buildings take the tile.
- `TileBasementCollider.isActive` says if the game allows the tile now. It is false for every tile between placements.
- Hover-in is only raised when `ClickableCollider.isHover` changes to true. After selecting a card again, the tile already under the mouse shows no preview until that flag is reset.
- Selecting a card makes a new preview. `BuildingPreview` only fills its materials in `Start`, so a hover in the same frame crashes in `SetType`. That is why quick place selects the card in `LateUpdate`, after the game has read the mouse. (Confirmed in game: selecting it in `Update` broke dragging.)
- Platform (`SB06`) is 1x1 and raises its tile by one. `SB06A` to `SB06G` are the bigger shapes.
- `BuildingEntity.ValidatePlacement` wants every tile under a building to be free, at the same `TileBasement.TileHeight`, and between the building's `minimumHeightAllowed` and `maximumHeightAllowed`. `TileHeight` includes platforms.
- One placement makes two buildings (the preview and the real one), and enables every tile on the map. It doesn't save to disk, except the first time a type of building is placed.
- `BuildingEntity.PlaceIt` with `playAnimation` false skips the construction effect. The game does that when it loads a save. Quick place does it for every platform in a drag after the first.
- `ZoneManager.BuildingPlacementPhaseStart` and `BuildingPlacementPhaseEnd` make every building on the map switch its collider and re-register for events. The end runs twice per placement: when it is placed, and when the card is deselected.
- Quick place waits up to 0.1 seconds after a slow frame before placing the next one. It logs every drag of 5 or more.

**Slow on big maps, cause not found.** Played with 780 buildings: the game stalls for about 0.26 seconds after each placement, with single frames of 230 to 290 ms. A drag of 71 platforms took 25.5 seconds. What is known so far:

- It isn't the calls that place the building and select the card again. Together they took 4 to 7 ms per platform.
- It isn't the placing phase above. No start or end of it took 50 ms, and skipping it between placements didn't make the stall any shorter.
- Skipping the construction effect helped only a little.
- What's left is work outside those calls, such as rendering, physics or effects. The next step would be a profiler.

Other things found along the way:

- `SaveFolder/*.gd` is gzipped JSON in base64. `Progress.gd` lists every building with its tile, in the order they were placed.
- `InputBindingUtils` holds the default keys. `Home` and `Insert` aren't used by the game.

## Building codes

The game names its data by code, not by English name. Searching blueprints for "platform" finds nothing, because Platform is `SB06`. A building's card is its code with `BP` in front: `BlueprintsService.AddBlueprint("BPSB06")` adds a Platform card. That card and `BPSB01` (Ammo depot, the Home key) have been tested. Others should work the same way.

| Card | Name | Card | Name |
|---|---|---|---|
| BPCB01 | Sturdy bunker | BPF1H10CB01 | Laethissa |
| BPCB02 | Bastion | BPF201 | Armored staging ground |
| BPCB03 | Durendal position | BPF202 | Tactical Fortress |
| BPCB04 | Warwolf position | BPF207 | The Stars Call |
| BPCB05 | Sanction Cannon | BPF2H09CB01 | Flame of the Tsarstvo |
| BPCB06 | Slovek Howitzer | BPF2H10CB01 | Xeno-prognosis |
| BPCB07 | Scout hideout | BPF301 | Joint operations |
| BPCB08 | Plasma fence | BPF301A | Assault Team |
| BPCB09 | Retribution position | BPF302 | Barricade |
| BPCB10 | Omega emitter | BPF3H07CB01 | Experimental pulse emitter |
| BPCB11 | Super heavy pulse defense | BPF3H07CB01A | Charge system |
| BPCB12 | Air command | BPF3H10CB01 | Captain Scarlett's Team |
| BPCB12A | Smoke signal | BPF3H10CB01A | Scarlett's Tigers |
| BPCB13 | Electric arc cannon | BPF3H10SB01 | Camp alpha |
| BPCB14 | Rampart missile silo | BPSB01 | Ammo depot |
| BPCB15 | Mirador | BPSB02 | Division relay |
| BPCB16 | Decimation position | BPSB02A | Relay antenna |
| BPCB17 | Puma position | BPSB04 | Zone command |
| BPCB18 | Claymore defense | BPSB06 | Platform |
| BPCB19 | Light mortar position | BPSB07 | Mission control |
| BPCB20 | Medium mortar position | BPSB07A | Control extension |
| BPCB21 | Salamander position | BPSC01 | Cuze Fortress |
| BPDBBAN01 | Sanctioned Attenuator | BPSC02 | Ursa Calculator |
| BPDBBOOST01 | Certified Amplifier | BPSC03 | Sirio Artillery |
| BPF101 | Imperial barracks | BPSC04 | Dual Asrospire |
| BPF102 | Frontline trench | BPSC05 | Esno Durendal |
| BPF106 | Officers Quarters | BPSC06 | Liego Dominator |
| BPF1H07CB01 | Agraft's Puma position |  |  |

- An `R` on the end is the "Advanced" version. These exist: `BPCB01R`, `BPCB03R`, `BPCB07R`, `BPCB15R`, `BPCB17R`, `BPCB18R`, `BPF101R`.
- No English name was found for `BPF1H09CB01`, `BPF2H06F201`, or `BPSB06A` to `BPSB06G`.

## Looking things up

**Names.** Open the generated `Assembly-CSharp.dll` in ILSpy or dnSpy, or search it from PowerShell 7:

```powershell
$game = "C:\Path\To\Tower Dominion"
Add-Type -Path "$game\MelonLoader\net6\Mono.Cecil.dll"
$dll = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$game\MelonLoader\Il2CppAssemblies\Assembly-CSharp.dll")
$dll.MainModule.GetTypes() | ForEach-Object Methods | Where-Object Name -match 'reroll' | ForEach-Object FullName
```

The method bodies there are only wrappers that call the native code.

**What a method does.** MelonLoader downloads Cpp2IL, which can write out a readable disassembly:

```powershell
& "$game\MelonLoader\Dependencies\Il2CppAssemblyGenerator\Cpp2IL\Cpp2IL.exe" --game-path $game --exe-name tower-dominion --output-as isil --output-to "$env:TEMP\td-isil"
```

Coroutines are in separate files with `_NestedType_` in the name, under `MoveNext`. Don't commit the output or the generated assemblies. They come from the game.

**Codes.** Data paths such as `data/blueprints/bpsb06` are plain text in `tower-dominion_Data\globalgamemanagers`.

**English names.** They are in two Unity bundles in `tower-dominion_Data\StreamingAssets\aa\StandaloneWindows64`. `localization-assets-shared_assets_all.bundle` links a key such as `SB06_Name` to an ID, and `localization-string-tables-english(en)_assets_all.bundle` links that ID to the text. Both need unpacking first, for example with the `AssetsTools.NET.dll` in `MelonLoader\net6`.

## Loader differences

`src/Common/Loader.cs` hides these from the mods:

- MelonLoader applies a mod's Harmony patches by itself and BepInEx doesn't. The shared code applies them for both, so the MelonLoader build has `HarmonyDontPatchAll` to avoid patching twice.
- BepInEx has no per-frame method on a plugin. Each mod adds a small `Driver` component for that. It's declared in each mod, because injected type names must be unique.
- `BasePlugin` has its own `Log`, which hides the shared one. Inside the entry class, write `TowerDominionToolkit.Log`.
- MelonLoader ignores a DLL without a `MelonInfo` attribute. If a mod doesn't show up in the log, check that first.

## After a game update

1. Start the game once with each loader so it generates new assemblies.
2. Build both versions. A renamed class or method that the code uses directly shows up as a build error.
3. Start the game and read the log. A failed Harmony patch shows up there, not in the build.
4. Run the checks below. Behaviour can change without any error.
5. Update the version numbers in this file and the README.

## What has been tested

From the logs of 1.2.0 on BepInEx and 1.2.1 on MelonLoader. The code of those two is the same apart from the version number. What's new in 1.3.0 was only played on MelonLoader. On BepInEx it has been built, but not run.

| Feature | BepInEx | MelonLoader |
|---|---|---|
| F8 open card screen | Yes | Yes |
| F9 reroll cards | Yes | Yes |
| F10 switched on | Yes | Yes |
| F1 to F3 currencies | Yes | Yes |
| Insert, platform cards | Yes | Yes |
| Home, ammo depot cards | No | Yes |
| Quick place, card stays selected | No | Yes |
| Quick place, dragging on flat ground | No | Yes |
| Quick place, levelling uneven ground | No | Yes |
| Remove neutral structure | Yes | Yes |
| Empty card replaced with 200 supply | No | No, even after opening the card screen 64 times in one session |

To test the last one, start a run you don't mind losing and keep using F8 until the log says `replaced with 200 supply`.

## Publishing

- The file IDs for the Nexus upload are the 7-digit numbers under "Advanced", not the short codes beside them. The short codes return 404.
- `NEXUS_MOD_ID` is the long API ID, not the number in the page address.
- The IDs and the API key were checked against Nexus and work. The upload itself had not run yet as of 28 December 2026.
- The game has no Steam Workshop and no Thunderstore community, so releases go to GitHub and Nexus.
