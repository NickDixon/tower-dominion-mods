using System;
using HarmonyLib;
using TowerDominionToolkit;
using UnityEngine;
#if MELONLOADER
using Il2CppCopper.ViewManager;
using Il2CppCopper.ViewManager.Code;
using Il2CppNvizzio.Core.Utils;
using Il2CppNvizzio.Game.GamePlay.Contexts;
using Il2CppNvizzio.Game.GamePlay.DataStructure.Bundles;
using Il2CppNvizzio.Game.GamePlay.DataStructure.Currencies;
using Il2CppNvizzio.Game.GamePlay.GameEntities;
using Il2CppNvizzio.Game.Services;
using Il2CppNvizzio.Game.UI.Bundles;
using Il2CppNvizzio.Game.UI.Buttons;
using Il2CppNvizzio.Game.UI.Views;
#else
using Copper.ViewManager;
using Copper.ViewManager.Code;
using Nvizzio.Core.Utils;
using Nvizzio.Game.GamePlay.Contexts;
using Nvizzio.Game.GamePlay.DataStructure.Bundles;
using Nvizzio.Game.GamePlay.DataStructure.Currencies;
using Nvizzio.Game.GamePlay.GameEntities;
using Nvizzio.Game.Services;
using Nvizzio.Game.UI.Bundles;
using Nvizzio.Game.UI.Buttons;
using Nvizzio.Game.UI.Views;
#endif

#if MELONLOADER
[assembly: MelonLoader.MelonInfo(typeof(CardScreenAndRerolls.Mod), "Card Screen And Rerolls", PackVersion.Value, "NickDixon")]
[assembly: MelonLoader.MelonGame("Parallel45", "tower-dominion")]
[assembly: MelonLoader.HarmonyDontPatchAll]
#endif

namespace CardScreenAndRerolls;

#if MELONLOADER
public class Mod : MelonEntry<CardScreenMod> { }
#else
[BepInEx.BepInPlugin("community.towerdominion.cardscreenandrerolls", "Card Screen And Rerolls", PackVersion.Value)]
public class Plugin : BepInExEntry<CardScreenMod, Driver> { }

public class Driver : MonoBehaviour
{
    public Driver(IntPtr ptr) : base(ptr) { }
    private void Update() => Plugin.Tool?.Tick();
}
#endif

public class CardScreenMod : Tool
{
    private const int ReplacementSupply = 200;

    internal static bool FreeTileRerolls;
    // Set once a card is clicked, so a reroll can't replace cards that are already paying out.
    internal static bool CardPicked;
    // True while cards are being dealt, and stays true if the game crashes partway through.
    internal static bool DealUnfinished;

    // Keeps the running screen's context referenced from managed code while the game uses it.
    private WaveEndContext _openContext;

    private Hotkey _openCards, _rerollCards, _freeTileRerolls;

    public override string Id => "community.towerdominion.cardscreenandrerolls";

    public override void Init()
    {
        _openCards = new Hotkey("OpenCardScreen", "F8", "Opens the card screen between waves.");
        _rerollCards = new Hotkey("RerollCards", "F9", "Deals new cards on the open card screen.");
        _freeTileRerolls = new Hotkey("FreeTileRerolls", "F10", "Turns free map tile rerolls on or off.");
        Log.Info($"{_openCards}: open card screen (between waves) | {_rerollCards}: reroll the cards shown | {_freeTileRerolls}: free map tile rerolls on/off");
    }

    public override void Tick()
    {
        if (_openCards.Pressed) Run("open the card screen", OpenCardScreen);
        if (_rerollCards.Pressed) Run("reroll cards", RerollCards);
        if (_freeTileRerolls.Pressed) Run("toggle free tile rerolls", ToggleFreeTileRerolls);
    }

    private void OpenCardScreen()
    {
        string blocked = WhyCardScreenIsBlocked();
        if (blocked != null)
        {
            Log.Warning($"Card screen not opened: {blocked}");
            return;
        }

        // The same context the game runs after each wave: shows the cards, then pays out the one picked.
        _openContext = new WaveEndContext();
        CoroutineRunner.RunCoroutine(_openContext.Start());
        Log.Info("Card screen opened.");
    }

    private static string WhyCardScreenIsBlocked()
    {
        var round = Services.GameRoundService;
        var contexts = Services.GamePlayContextService;
        var views = ViewManager.Instance;
        if (round == null || contexts == null || views == null || round.HQ == null) return "no run in progress.";
        if (round.IsHQDead) return "the HQ is destroyed.";
        if (round.IsWaveInProgress()) return "a wave is in progress.";
        // This button is only up in the build phase, which rules out tile placement, loading and the game's own card screen.
        if (!views.IsViewActive(View.SendWaveView)) return "wait for the build phase, when you can start the next wave.";
        if (contexts.IsPlaceBuildingActive || contexts.IsPlaceBuildingPending) return "finish or cancel placing the building first.";
        if (views.IsViewActive(View.PauseMenuView)) return "close the pause menu first.";
        if (views.IsViewActive(View.WaveEndView) || views.IsViewActive(View.SpecialRewardView)) return "a card screen is already open.";
        return null;
    }

    private void RerollCards()
    {
        var waveEnd = UnityEngine.Object.FindObjectOfType<WaveEndView>();
        if (waveEnd != null)
        {
            if (!CanReroll(waveEnd.cardsUI, waveEnd.bundleContainer, waveEnd.foregroundRaycastBlocker)) return;
            DiscardCards(waveEnd.cardsUI);
            waveEnd.foregroundRaycastBlocker.SetActive(true);
            waveEnd.CreateContent();
            Log.Info("Cards rerolled.");
            return;
        }

        var special = UnityEngine.Object.FindObjectOfType<SpecialRewardView>();
        if (special != null)
        {
            if (!CanReroll(special.cardsUI, special.bundleContainer, special.foregroundRaycastBlocker)) return;
            DiscardCards(special.cardsUI);
            special.foregroundRaycastBlocker.SetActive(true);
            special.CreateContent();
            Log.Info("Bonus cards rerolled.");
            return;
        }

        Log.Warning("Nothing to reroll: no card screen is open.");
    }

    private bool CanReroll(Il2CppSystem.Collections.Generic.List<BundleCardUI> cards, Transform container, GameObject clickBlocker)
    {
        string blocked = null;
        // Dealing crashed, so no animation is running and the screen can't be used: always allow a fresh deal.
        if (DealUnfinished && cards != null && clickBlocker != null) return true;

        if (CardPicked) blocked = "a card has already been picked.";
        else if (cards == null || cards.Count == 0) blocked = "there are no cards yet.";
        else if (container == null || !container.gameObject.activeInHierarchy) blocked = "the cards are hidden.";
        // The game blocks clicks until its deal-in animation finishes, and that animation walks this same card list.
        else if (clickBlocker == null || clickBlocker.activeSelf) blocked = "wait for the cards to finish appearing.";

        if (blocked != null) Log.Warning($"Not rerolled: {blocked}");
        return blocked == null;
    }

    // Same clean-up the game does for the cards you don't pick.
    private static void DiscardCards(Il2CppSystem.Collections.Generic.List<BundleCardUI> cards)
    {
        for (int i = cards.Count - 1; i >= 0; i--)
        {
            var card = cards[i];
            var items = card.CardData?.Items;
            for (int j = 0; items != null && j < items.Count; j++)
            {
                var item = items[j];
                if (item.RewardType is BundleRewardType.Doctrine or BundleRewardType.NegativeSkill or BundleRewardType.HelpSkill)
                    Services.SkillService.RemoveProposedDoctrine(item.SkillData);
            }
            card.transform.SetParent(null);
            UnityEngine.Object.Destroy(card.gameObject);
        }
        cards.Clear();
    }

    // Once a run has used up every doctrine, the game deals items with nothing in them and then crashes showing them.
    internal static void ReplaceEmptyItems(BundleKit kit)
    {
        var cards = kit?.Cards;
        for (int i = 0; cards != null && i < cards.Count; i++)
        {
            var items = cards[i]?.Items;
            for (int j = 0; items != null && j < items.Count; j++)
            {
                var item = items[j];
                bool empty = item.RewardType switch
                {
                    BundleRewardType.Blueprint => item.BlueprintData == null,
                    BundleRewardType.Doctrine or BundleRewardType.NegativeSkill or BundleRewardType.HelpSkill => item.SkillData == null,
                    _ => false
                };
                if (!empty) continue;

                Log.Info($"No {item.RewardType} left to offer, replaced with {ReplacementSupply} supply.");
                item.rewardType = BundleRewardType.Supply;
                item.quantity = ReplacementSupply;
            }
        }
    }

    private void ToggleFreeTileRerolls()
    {
        FreeTileRerolls = !FreeTileRerolls;

        // A reroll button already on screen has cached its price.
        foreach (var button in UnityEngine.Object.FindObjectsOfType<ZoneRerollButton>())
        {
            button.cost = PlayerEntity.GetInstance().ZoneRerollCost;
            button.UpdateButtonState();
        }

        Log.Info($"Free map tile rerolls: {(FreeTileRerolls ? "ON" : "OFF")}");
    }
}

[HarmonyPatch(typeof(PlayerEntity), nameof(PlayerEntity.ZoneRerollCost), MethodType.Getter)]
internal static class FreeTileRerollCost
{
    // The game builds a new CurrencyData per call, so changing this one doesn't alter the real price.
    private static void Postfix(CurrencyData __result)
    {
        if (CardScreenMod.FreeTileRerolls && __result != null) __result.quantity = 0f;
    }
}

[HarmonyPatch(typeof(ZoneRerollButton), nameof(ZoneRerollButton.OnButtonClick))]
internal static class KeepTileRerollClickable
{
    // The game disables the button on click and re-enables it when the currency changes, which a free reroll may not trigger.
    private static void Postfix(ZoneRerollButton __instance)
    {
        if (CardScreenMod.FreeTileRerolls && __instance != null) __instance.UpdateButtonState();
    }
}

[HarmonyPatch(typeof(WaveEndView), nameof(WaveEndView.OnCardPick))]
internal static class WaveEndCardPicked { private static void Prefix() => CardScreenMod.CardPicked = true; }

[HarmonyPatch(typeof(WaveEndView), nameof(WaveEndView.CreateContent))]
internal static class WaveEndCardsDealt
{
    private static void Prefix() { CardScreenMod.CardPicked = false; CardScreenMod.DealUnfinished = true; }
    private static void Postfix() => CardScreenMod.DealUnfinished = false;
}

[HarmonyPatch(typeof(SpecialRewardView), nameof(SpecialRewardView.OnCardPick))]
internal static class SpecialCardPicked { private static void Prefix() => CardScreenMod.CardPicked = true; }

[HarmonyPatch(typeof(SpecialRewardView), nameof(SpecialRewardView.CreateContent))]
internal static class SpecialCardsDealt
{
    private static void Prefix() { CardScreenMod.CardPicked = false; CardScreenMod.DealUnfinished = true; }
    private static void Postfix() => CardScreenMod.DealUnfinished = false;
}

[HarmonyPatch(typeof(BundleDataRoot), nameof(BundleDataRoot.GetAKit))]
internal static class NoEmptyCards { private static void Postfix(BundleKit __result) => CardScreenMod.ReplaceEmptyItems(__result); }
