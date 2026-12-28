// Quick place: the card stays selected after placing, and dragging with the left button places on each tile passed over.
// Platforms level the ground: the first tile gets one, then every tile is filled up to the highest one in the drag.
using System;
using System.Collections.Generic;
using HarmonyLib;
using TowerDominionToolkit;
using UnityEngine;
using UnityEngine.EventSystems;
#if MELONLOADER
using Il2CppNvizzio.Game.GamePlay.Blueprints;
using Il2CppNvizzio.Game.GamePlay.Building;
using Il2CppNvizzio.Game.GamePlay.Contexts;
using Il2CppNvizzio.Game.GamePlay.GameEntities;
using Il2CppNvizzio.Game.GamePlay.Zones;
using Il2CppNvizzio.Game.GamePlay.Zones.Coordinates;
using Il2CppNvizzio.Game.Input;
using Il2CppNvizzio.Game.Services;
using Il2CppNvizzio.Game.UI;
#else
using Nvizzio.Game.GamePlay.Blueprints;
using Nvizzio.Game.GamePlay.Building;
using Nvizzio.Game.GamePlay.Contexts;
using Nvizzio.Game.GamePlay.GameEntities;
using Nvizzio.Game.GamePlay.Zones;
using Nvizzio.Game.GamePlay.Zones.Coordinates;
using Nvizzio.Game.Input;
using Nvizzio.Game.Services;
using Nvizzio.Game.UI;
#endif

namespace IncreaseMoneyExpanded;

internal static class QuickPlace
{
    // The game clicks on release, a frame after it; this is how long that late click is still expected.
    private const float LateClickSeconds = 0.5f;
    // A bigger jump than this is not a drag from one tile to the next, so no line is filled in.
    private const int MaxLineGap = 8;
    // After a slow frame, wait as long as it lost, up to this, so the game gets some normal frames in between.
    private const float MaxPauseSeconds = 0.1f;
    // Shorter drags aren't worth a line in the log.
    private const int MinLogged = 5;

    private sealed class Stroke
    {
        // Tiles this drag has already queued, so each is done once: platforms stack, so a tile stays free.
        internal readonly HashSet<(int, int)> Tiles = new();
        // Tiles that reached the level. They need more if a higher tile turns up later.
        internal readonly List<(int X, int Y)> Done = new();
        // The highest tile so far that platforms can reach.
        internal int Top;
        // The height to fill up to, known once the first tile is done.
        internal int? Level;
        internal int Placed;
    }

    private static readonly HashSet<string> _codes = new(StringComparer.OrdinalIgnoreCase);

    private static BlueprintHand _hand;
    private static BlueprintUI _card;
    private static MouseCollisionManager _mouse;

    // A new drag can start while the last one is still being placed, so each tile remembers its own.
    private static readonly Queue<(int X, int Y, Stroke Stroke)> _queue = new();
    private static readonly Queue<(int X, int Y, Stroke Stroke)> _new = new();
    private static Stroke _stroke = new();
    private static (int X, int Y)? _last;
    private static bool _stroking, _placed, _refreshHover, _clicking, _skipAnimation;
    private static float _releasedAt;

    // Pacing, and the count for the log.
    private static float _normalFrame, _resumeAt, _startedAt;
    private static int _count;

    internal static void Init()
    {
        string text = Settings.Read("QuickPlace", "Cards", "BPSB06",
            "Cards that stay selected after placing, so you can drag to place several. Card codes separated by commas: BPSB06 is Platform, BPSB01 is Ammo depot. Use None to turn it off.");
        foreach (var code in (text ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            if (!code.Equals("None", StringComparison.OrdinalIgnoreCase)) _codes.Add(code);

        Log.Info(_codes.Count == 0
            ? "Quick place is off."
            : $"Quick place for {string.Join(", ", _codes)}: the card stays selected, hold the left mouse button and drag to place several, Esc stops.");
    }

    internal static void Tick() => Guard(Step);

    // Selecting the card creates a new preview, which crashes if it is hovered before Unity has run its Start.
    // Done here, after the game has read the mouse, Start has run by the time anything can hover it.
    internal static void LateTick()
    {
        if (_placed) Guard(Reselect);
    }

    private static void Guard(Action action)
    {
        // A plain reference check, so this costs nothing until a quick place card is selected.
        if (ReferenceEquals(_card, null)) return;
        try { action(); }
        catch (Exception ex)
        {
            Log.Error($"Quick place stopped: {ex}");
            Reset();
        }
    }

    private static void Reselect()
    {
        _placed = false;
        // The toggle isn't interactable when the card can't be afforded.
        if (_card == null || _hand == null || _card.Count <= 0 || _hand.InputFrozen || !_card.toggle.interactable) { Reset(); return; }
        _card.SetToggleSelected(true);
        _refreshHover = true;
    }

    private static void Step()
    {
        if (_card == null || _hand == null) { Reset(); return; }

        // The player cancelled.
        if (!_placed && _hand.selectedBlueprint != _card) { Reset(); return; }

        TrackMouse();
        TrackFrameTime();
        if (_placed) return;

        var context = Services.GamePlayContextService?.placeTheNewBuildingContext;
        if (context == null || context.inputListeningCoroutine == null || context.isBuildingPlaced || context.isPlacementPending) return;

        PlaceQueued(context);
        if (_queue.Count == 0 && !_stroking && !context.isBuildingPlaced) LogCount();
    }

    // On a map with hundreds of buildings the game stalls for about a quarter of a second after each placement,
    // so a fast drag could swamp it.
    private static void TrackFrameTime()
    {
        float frame = Time.unscaledDeltaTime;
        bool busy = _queue.Count > 0 || _new.Count > 0 || _count > 0;
        if (_normalFrame <= 0f) _normalFrame = frame;
        // Still follows slowly while busy, so a wave that slows the game down can't stop the drag.
        _normalFrame = Mathf.Lerp(_normalFrame, frame, busy ? 0.02f : 0.1f);
        if (!busy) return;

        float lost = frame - _normalFrame * 1.2f;
        if (lost > 0f) _resumeAt = Time.unscaledTime + Math.Min(lost, MaxPauseSeconds);
    }

    private static void LogCount()
    {
        if (_count >= MinLogged) Log.Info($"Quick place: {_count} placed in {Time.unscaledTime - _startedAt:0.0} s.");
        _count = 0;
    }

    private static void TrackMouse()
    {
        bool overUI = EventSystem.current?.IsPointerOverGameObject() ?? false;

        if (Input.GetMouseButtonDown(0) && !overUI)
        {
            _stroke = new Stroke();
            _last = null;
            _stroking = true;
        }

        if (!_stroking) return;
        if (!Input.GetMouseButton(0))
        {
            _stroking = false;
            _releasedAt = Time.unscaledTime;
            return;
        }
        if (overUI) return;

        var hover = Hovered();
        // Off the map: forget where we were, so no line is drawn across empty space.
        if (hover == null) { _last = null; return; }
        var tile = TileOf(hover);
        if (tile == null) return;

        var pos = tile.GlobalizedTilePos;
        QueueLineTo(pos.X, pos.Y);
    }

    // A fast mouse skips tiles between frames, so the ones on the straight line from the last tile are queued too.
    private static void QueueLineTo(int x, int y)
    {
        if (_last is { } from)
        {
            int dx = x - from.X, dy = y - from.Y;
            int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
            if (steps <= MaxLineGap)
                for (int i = 1; i < steps; i++)
                    Enqueue(from.X + Mathf.RoundToInt(dx * (float)i / steps), from.Y + Mathf.RoundToInt(dy * (float)i / steps));
        }
        Enqueue(x, y);
        _last = (x, y);
    }

    private static void Enqueue(int x, int y)
    {
        if (_stroke.Tiles.Add((x, y))) _new.Enqueue((x, y, _stroke));
    }

    private static ClickableCollider Hovered()
    {
        if (_mouse == null) _mouse = UnityEngine.Object.FindObjectOfType<MouseCollisionManager>();
        return _mouse == null ? null : _mouse.currentHover;
    }

    // Null when the collider isn't a tile's, such as over a building.
    private static TileBasement TileOf(ClickableCollider collider)
    {
        var tileCollider = collider.GetComponent<TileBasementCollider>();
        return tileCollider == null ? null : tileCollider.TileBasement;
    }

    // By position: the same tile can come back as different managed objects.
    private static bool SameTile(TileBasement a, TileBasement b)
    {
        var p = a.GlobalizedTilePos;
        var q = b.GlobalizedTilePos;
        return p.X == q.X && p.Y == q.Y;
    }

    private static TileBasement TileAt(ZoneManager zones, int x, int y) =>
        zones.GetTileBasementByGlobalizedTilePos(new GlobalizedTilePos(x, y));

    private static bool IsOpen(TileBasement tile) =>
        tile != null && tile.Collider != null && tile.Collider.isActive && tile.IsFree;

    // Moves the tiles the mouse has reached into the queue, and raises the level if one of them is higher.
    private static void AddNewTiles(ZoneManager zones, BuildingEntity preview)
    {
        while (_new.Count > 0)
        {
            var (x, y, stroke) = _new.Dequeue();
            var tile = TileAt(zones, x, y);
            if (!IsOpen(tile)) continue;
            _queue.Enqueue((x, y, stroke));

            // The last platform can go on a tile of the maximum height, so one above it is still in reach.
            // Anything higher is a cliff, and shouldn't raise the rest.
            int height = tile.TileHeight;
            if (height < preview.minimumHeightAllowed || height > preview.maximumHeightAllowed + 1f) continue;
            stroke.Top = Math.Max(stroke.Top, height);
            if (stroke.Level is not { } level || stroke.Top <= level) continue;
            stroke.Level = stroke.Top;
            foreach (var (doneX, doneY) in stroke.Done) _queue.Enqueue((doneX, doneY, stroke));
            stroke.Done.Clear();
        }
    }

    private static void PlaceQueued(PlaceTheNewBuildingContext context)
    {
        var zones = ZoneManager.Instance;
        var preview = context.TypedDataIn.BuildingPreview;
        bool levels = preview.TryCast<PlatformEntity>() != null;

        AddNewTiles(zones, preview);
        if (_queue.Count > 0 && Time.unscaledTime < _resumeAt) return;

        while (_queue.Count > 0)
        {
            var (x, y, stroke) = _queue.Peek();
            var tile = TileAt(zones, x, y);
            if (!IsOpen(tile)) { _queue.Dequeue(); continue; }
            if (levels && tile.TileHeight >= stroke.Level) { Finish(); continue; }

            int before = tile.TileHeight;
            Click(zones, preview, tile, stroke);
            bool placed = context.isBuildingPlaced;
            int height = tile.TileHeight;
            // A first tile that is too high for another platform still sets the level. One that is too low doesn't.
            if (placed || height > preview.maximumHeightAllowed) stroke.Level ??= Math.Max(height, stroke.Top);

            // A tile below the level stays queued for another one, unless this one didn't raise it.
            if (!levels || !placed || height <= before) _queue.Dequeue();
            else if (height >= stroke.Level) Finish();

            // The next one waits for the next placement.
            if (placed)
            {
                stroke.Placed++;
                if (_count++ == 0) _startedAt = Time.unscaledTime;
                return;
            }
            _refreshHover = true;

            void Finish()
            {
                _queue.Dequeue();
                stroke.Done.Add((x, y));
            }
        }

        if (_refreshHover)
        {
            _refreshHover = false;
            RefreshHover(zones, preview.RootTileBasement);
        }
    }

    private static void Click(ZoneManager zones, BuildingEntity preview, TileBasement tile, Stroke stroke)
    {
        _clicking = true;
        // Dozens of construction effects at once are slow. The first one keeps it, so a single click looks normal.
        _skipAnimation = stroke.Placed > 0;
        try
        {
            var root = preview.RootTileBasement;
            if (root != null && !SameTile(root, tile)) zones.OnTileBasementHoverOut(root);
            if (tile.EntityPreview != preview) zones.OnTileBasementHoverIn(tile);
            zones.OnTileBasementLeftClick(tile);
        }
        finally { _clicking = _skipAnimation = false; }
    }

    // Puts the preview back under the mouse: the game only shows it when the mouse enters a tile.
    private static void RefreshHover(ZoneManager zones, TileBasement shownOn)
    {
        var hover = Hovered();
        var tile = hover == null ? null : TileOf(hover);
        if (shownOn != null && (tile == null || !SameTile(shownOn, tile))) zones.OnTileBasementHoverOut(shownOn);
        if (tile == null) return;
        hover.isHover = false;
        hover.lastTimeStamp = 0f;
    }

    private static void Reset()
    {
        _hand = null;
        _card = null;
        _mouse = null;
        LogCount();
        _stroke = new Stroke();
        _queue.Clear();
        _new.Clear();
        _last = null;
        _stroking = _placed = _refreshHover = _clicking = _skipAnimation = false;
        _releasedAt = _resumeAt = _normalFrame = 0f;
    }

    internal static void OnSelected(BlueprintHand hand, BlueprintUI card)
    {
        // Our own reselect: keep the drag going.
        if (!ReferenceEquals(_card, null) && _card == card) return;
        Reset();
        if (card == null || card.Data == null || !_codes.Contains(card.Data.name)) return;
        _hand = hand;
        _card = card;
    }

    internal static void OnPlacementComplete()
    {
        if (!ReferenceEquals(_card, null)) _placed = true;
    }

    internal static bool SkipAnimation => _skipAnimation;

    // True for the game's own click on a tile this drag has already covered, which would stack a second platform.
    internal static bool IsLateClick(TileBasement tile)
    {
        if (_clicking || ReferenceEquals(_card, null) || tile == null) return false;
        var pos = tile.GlobalizedTilePos;
        return _stroke.Tiles.Contains((pos.X, pos.Y))
            && (Input.GetMouseButton(0) || Time.unscaledTime - _releasedAt < LateClickSeconds);
    }
}

[HarmonyPatch(typeof(BlueprintHand), nameof(BlueprintHand.OnToggleValueChange))]
internal static class QuickPlaceCardSelected
{
    private static void Postfix(BlueprintHand __instance, BlueprintUI blueprint, bool isSelected)
    {
        if (isSelected) QuickPlace.OnSelected(__instance, blueprint);
    }
}

[HarmonyPatch(typeof(BlueprintHand), nameof(BlueprintHand.BuildingPlacementComplete))]
internal static class QuickPlaceCardPlaced { private static void Postfix() => QuickPlace.OnPlacementComplete(); }

// The game places buildings without the animation itself when it loads a save.
[HarmonyPatch(typeof(BuildingEntity), nameof(BuildingEntity.PlaceIt))]
internal static class QuickPlaceAnimation
{
    private static void Prefix(ref bool playAnimation)
    {
        if (QuickPlace.SkipAnimation) playAnimation = false;
    }
}

[HarmonyPatch(typeof(PlaceTheNewBuildingContext), nameof(PlaceTheNewBuildingContext.OnTileBasementLeftClick))]
internal static class QuickPlaceTileClicked
{
    private static bool Prefix(TileBasement tileBasement)
    {
        try { return !QuickPlace.IsLateClick(tileBasement); }
        catch (Exception ex)
        {
            Log.Error($"Quick place click check failed: {ex}");
            return true;
        }
    }
}
