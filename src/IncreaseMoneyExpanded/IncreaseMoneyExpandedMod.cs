// Expanded from the Increase Money mod by another author, with permission.
using System;
using TowerDominionToolkit;
using UnityEngine;
#if MELONLOADER
using Il2CppNvizzio.Game.GamePlay.Building;
using Il2CppNvizzio.Game.GamePlay.GameEntities;
using Il2CppNvizzio.Game.Services;
using Il2CppNvizzio.Game.Services.Currencies;
#else
using Nvizzio.Game.GamePlay.Building;
using Nvizzio.Game.GamePlay.GameEntities;
using Nvizzio.Game.Services;
using Nvizzio.Game.Services.Currencies;
#endif

#if MELONLOADER
[assembly: MelonLoader.MelonInfo(typeof(IncreaseMoneyExpanded.Mod), "Increase Money Expanded", PackVersion.Value, "NickDixon")]
[assembly: MelonLoader.MelonGame("Parallel45", "tower-dominion")]
[assembly: MelonLoader.HarmonyDontPatchAll]
#endif

namespace IncreaseMoneyExpanded;

#if MELONLOADER
public class Mod : MelonEntry<IncreaseMoneyExpandedMod> { }
#else
[BepInEx.BepInPlugin("community.towerdominion.increasemoneyexpanded", "Increase Money Expanded", PackVersion.Value)]
public class Plugin : BepInExEntry<IncreaseMoneyExpandedMod, Driver> { }

public class Driver : MonoBehaviour
{
    public Driver(IntPtr ptr) : base(ptr) { }
    private void Update() => Plugin.Tool?.Tick();
    private void LateUpdate() => Plugin.Tool?.LateTick();
}
#endif

public class IncreaseMoneyExpandedMod : Tool
{
    // The game names its data by code: buildings SB06 and SB01 are "Platform" and "Ammo depot" in the English text,
    // and BPSB06 and BPSB01 are their blueprints.
    private const string PlatformBlueprint = "BPSB06";
    private const string AmmoDepotBlueprint = "BPSB01";
    private const int CardsPerPress = 5;

    private Hotkey _supply, _recon, _tech, _balances, _addPlatforms, _addAmmoDepots, _removeNeutral;

    public override string Id => "community.towerdominion.increasemoneyexpanded";

    public override void Init()
    {
        _supply = new Hotkey("AddSupply", "F1", "Adds 1000 supply, or 10000 with Left Ctrl held.");
        _recon = new Hotkey("AddRecon", "F2", "Adds 100 recon, or 1000 with Left Ctrl held.");
        _tech = new Hotkey("AddTech", "F3", "Adds 1 tech, or 10 with Left Ctrl held.");
        _balances = new Hotkey("LogBalances", "F4", "Writes your balances to the log.");
        _addPlatforms = new Hotkey("AddPlatformCards", "Insert", $"Adds {CardsPerPress} platform cards.");
        _addAmmoDepots = new Hotkey("AddAmmoDepotCards", "Home", $"Adds {CardsPerPress} ammo depot cards.");
        _removeNeutral = new Hotkey("RemoveNeutralStructure", "F11, Delete", "Removes the neutral structure you selected or are pointing at.");
        Log.Info($"{_supply}: supply | {_recon}: recon | {_tech}: tech (hold Left Ctrl for x10) | {_balances}: log balances");
        Log.Info($"{_addPlatforms}: {CardsPerPress} platform cards | {_addAmmoDepots}: {CardsPerPress} ammo depot cards | {_removeNeutral}: remove the neutral structure you selected or are pointing at");
        QuickPlace.Init();
    }

    public override void Tick()
    {
        if (_supply.Pressed) Run("add supply", () => AddCurrency(CurrencyType.Supply, 1000f));
        if (_recon.Pressed) Run("add recon", () => AddCurrency(CurrencyType.Reconnaissance, 100f));
        if (_tech.Pressed) Run("add tech", () => AddCurrency(CurrencyType.Tech, 1f));
        if (_balances.Pressed) Run("log balances", LogBalances);
        if (_addPlatforms.Pressed) Run("add platform cards", () => AddCards(PlatformBlueprint, "platform"));
        if (_addAmmoDepots.Pressed) Run("add ammo depot cards", () => AddCards(AmmoDepotBlueprint, "ammo depot"));
        if (_removeNeutral.Pressed) Run("remove the neutral structure", RemoveNeutralStructure);
        QuickPlace.Tick();
    }

    public override void LateTick() => QuickPlace.LateTick();

    private static bool RunInProgress()
    {
        var round = Services.GameRoundService;
        if (round != null && round.HQ != null) return true;
        Log.Warning("No run in progress.");
        return false;
    }

    private static void AddCurrency(CurrencyType type, float amount)
    {
        if (!RunInProgress()) return;
        if (Input.GetKey(KeyCode.LeftControl)) amount *= 10f;
        var currencies = Services.CurrenciesService;
        currencies.Add(CurrencySpace.Live, type, amount);
        currencies.Add(CurrencySpace.Display, type, amount);
        Log.Info($"{type} +{amount} (now: {currencies.Get(CurrencySpace.Live, type)})");
    }

    private static void LogBalances()
    {
        if (!RunInProgress()) return;
        var currencies = Services.CurrenciesService;
        foreach (var type in new[] { CurrencyType.Supply, CurrencyType.Reconnaissance, CurrencyType.Tech })
            Log.Info($"{type}={currencies.Get(CurrencySpace.Live, type)}");
    }

    private static void AddCards(string blueprint, string name)
    {
        if (!RunInProgress()) return;
        for (int i = 0; i < CardsPerPress; i++)
            Services.BlueprintsService.AddBlueprint(blueprint);
        Log.Info($"Added {CardsPerPress} {name} cards.");
    }

    private static void RemoveNeutralStructure()
    {
        if (!RunInProgress()) return;

        BuildingEntity selected = null;
        foreach (var building in UnityEngine.Object.FindObjectsOfType<BuildingEntity>())
        {
            if (building != null && building.isSelected)
            {
                selected = building;
                break;
            }
        }

        // The info box the game shows over a neutral structure knows which one the mouse is on.
        var infoBox = UnityEngine.Object.FindObjectOfType<NeutralBuildingHelper>();
        BuildingEntity hovered = infoBox != null && infoBox.isVisible ? infoBox.currentBuilding : null;

        BuildingEntity target = null;
        if (selected != null && selected.IsNeutralTower) target = selected;
        else if (hovered != null && hovered.IsNeutralTower) target = hovered;

        if (target == null)
        {
            Log.Warning(selected != null
                ? $"Not removed: the selected building ({selected.BuildingType}) isn't a neutral structure."
                : "Not removed: click a neutral structure or point at it first.");
            return;
        }

        string buildingType = target.BuildingType;

        // Deselect through the game's own context first so its building panel does not keep a destroyed object.
        try
        {
            var context = Services.GamePlayContextService?.selectBuildingContext;
            if (context != null && context.selectedBuilding == target)
                context.OnClickEmptiness();
        }
        catch (Exception ex)
        {
            Log.Warning($"Could not deselect before removal: {ex.Message}");
        }

        target.RemoveAndDestroyEntityNow();
        Log.Info($"Removed neutral structure: {buildingType}");
    }
}
