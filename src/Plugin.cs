using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using BepInEx.NET.Common;
using HarmonyLib;
using SaS1Explorer.UI;

namespace SaS1Explorer;

[BepInPlugin(PluginInfo.PluginGuid, PluginInfo.PluginName, PluginInfo.PluginVersion)]
// ReSharper disable once ClassNeverInstantiated.Global
public class SaS1ExplorerPlugin : BasePlugin
{
    internal static SaS1ExplorerPlugin Instance;

    private Harmony _harmony;

    public override void Load()
    {
        Instance = this;

        _harmony = new Harmony(PluginInfo.PluginGuid);

        try
        {
            ExplorerCore.Init(new ExplorerLoader(this));
        }
        catch (Exception ex)
        {
            Log.LogError($"SaS1Explorer failed to initialize: {ex}");
            return;
        }

        _harmony.PatchAll();
        Log.LogInfo($"{PluginInfo.PluginName} v{PluginInfo.PluginVersion} loaded.");
    }

    public override bool Unload()
    {
        ExplorerCore.OnUnload();
        _harmony?.UnpatchSelf();
        Instance = null;
        return base.Unload();
    }
}

/// <summary>
/// Adapter between the BepInEx plugin and ExplorerCore. Mirrors the original
/// UnityExplorer IExplorerLoader responsibilities (folders, logging) without
/// the UniverseLib dependency.
/// </summary>
public class ExplorerLoader
{
    private readonly SaS1ExplorerPlugin _plugin;

    public ExplorerLoader(SaS1ExplorerPlugin plugin)
    {
        _plugin = plugin;
    }

    public string ExplorerFolderDestination =>
        Path.GetDirectoryName(_plugin.Config.ConfigFilePath) ?? "BepInEx/config";

    public string ExplorerFolderName => "SaS1Explorer";

    public void OnLogMessage(string message) => _plugin.Log.LogInfo(message);

    public void OnLogWarning(string message) => _plugin.Log.LogWarning(message);

    public void OnLogError(string message) => _plugin.Log.LogError(message);
}
