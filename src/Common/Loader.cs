// One source, two loaders: everything specific to MelonLoader or BepInEx lives in this file.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace TowerDominionToolkit;

public abstract class Tool
{
    /// <summary>Harmony id and settings name.</summary>
    public abstract string Id { get; }
    /// <summary>Reads settings. Called once, before the first Tick.</summary>
    public abstract void Init();
    /// <summary>Runs every frame.</summary>
    public abstract void Tick();
    /// <summary>Runs every frame, after the game's own Update and coroutines.</summary>
    public virtual void LateTick() { }

    internal void Start()
    {
        Init();
        new HarmonyLib.Harmony(Id).PatchAll(GetType().Assembly);
    }

    protected static void Run(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { Log.Error($"Failed to {what}: {ex}"); }
    }
}

/// <summary>One or more keys read from the settings file, such as "F8" or "F11, Delete". "None" turns it off.</summary>
internal sealed class Hotkey
{
    private readonly List<KeyCode> _keys = new();

    internal Hotkey(string name, string defaultKeys, string description)
    {
        string text = Settings.Read("Keys", name, defaultKeys, description + " Separate several keys with commas, or use None to turn it off.");
        if (!TryParse(text))
        {
            Log.Warning($"Setting {name} has an unknown key in \"{text}\", using {defaultKeys} instead.");
            TryParse(defaultKeys);
        }
    }

    internal bool Pressed
    {
        get
        {
            foreach (var key in _keys)
                if (Input.GetKeyDown(key)) return true;
            return false;
        }
    }

    public override string ToString() => _keys.Count == 0 ? "(off)" : string.Join(" or ", _keys);

    private bool TryParse(string text)
    {
        _keys.Clear();
        foreach (var part in (text ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Enum.TryParse(part, true, out KeyCode key) || !Enum.IsDefined(typeof(KeyCode), key)) return false;
            if (key != KeyCode.None) _keys.Add(key);
        }
        return true;
    }
}

#if MELONLOADER
internal static class Log
{
    internal static MelonLoader.MelonLogger.Instance Target;
    internal static void Info(string message) => Target.Msg(message);
    internal static void Warning(string message) => Target.Warning(message);
    internal static void Error(string message) => Target.Error(message);
}

internal static class Settings
{
    internal static MelonLoader.MelonPreferences_Category Category;
    internal static T Read<T>(string section, string key, T defaultValue, string description) =>
        Category.CreateEntry($"{section}_{key}", defaultValue, $"{section} / {key}", description).Value;
}

public abstract class MelonEntry<TTool> : MelonLoader.MelonMod where TTool : Tool, new()
{
    private TTool _tool;

    public override void OnInitializeMelon()
    {
        var tool = new TTool();
        Log.Target = LoggerInstance;
        Settings.Category = MelonLoader.MelonPreferences.CreateCategory(tool.Id.Replace('.', '_'), Info.Name);
        tool.Start();
        _tool = tool;
    }

    public override void OnUpdate() => _tool?.Tick();
    public override void OnLateUpdate() => _tool?.LateTick();
}
#elif BEPINEX
internal static class Log
{
    internal static BepInEx.Logging.ManualLogSource Target;
    internal static void Info(string message) => Target.LogInfo(message);
    internal static void Warning(string message) => Target.LogWarning(message);
    internal static void Error(string message) => Target.LogError(message);
}

internal static class Settings
{
    internal static BepInEx.Configuration.ConfigFile File;
    internal static T Read<T>(string section, string key, T defaultValue, string description) =>
        File.Bind(section, key, defaultValue, description).Value;
}

/// <summary>TDriver is a small component each mod declares itself, because injected type names must be unique across mods.</summary>
public abstract class BepInExEntry<TTool, TDriver> : BepInEx.Unity.IL2CPP.BasePlugin
    where TTool : Tool, new()
    where TDriver : MonoBehaviour
{
    internal static TTool Tool;

    public override void Load()
    {
        var tool = new TTool();
        // BasePlugin has its own Log, which hides ours here.
        TowerDominionToolkit.Log.Target = Log;
        Settings.File = Config;
        tool.Start();
        Tool = tool;
        AddComponent<TDriver>();
    }
}
#endif
