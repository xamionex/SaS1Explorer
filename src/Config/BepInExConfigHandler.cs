using System;
using System.IO;
using System.Timers;
using BepInEx.Configuration;

namespace SaS1Explorer.Config;

/// <summary>
/// BepInEx-backed config handler for Salt and Sanctuary (BepInEx 6,
/// BasePlugin, ConfigFile API).
/// </summary>
public class BepInExConfigHandler : ConfigHandler
{
    private static BepInExConfigHandler _active;
    private FileSystemWatcher _configWatcher;
    private Timer _debounceTimer;

    private ConfigFile Config => SaS1ExplorerPlugin.Instance?.Config;

    private const string CTG_NAME = "SaS1Explorer";

    public override void Init()
    {
        _active = this;
        StartConfigWatcher();
    }

    public override void RegisterConfigElement<T>(ConfigElement<T> config)
    {
        if (Config == null) return;
        ConfigEntry<T> entry = Config.Bind(CTG_NAME, config.Name, config.Value, config.Description);

        entry.SettingChanged += (object o, EventArgs e) =>
        {
            config.Value = entry.Value;
        };
    }

    public override T GetConfigValue<T>(ConfigElement<T> element)
    {
        if (Config == null) return element.Value;
        if (Config.TryGetEntry(CTG_NAME, element.Name, out ConfigEntry<T> configEntry))
            return configEntry.Value;
        return element.Value;
    }

    public override void SetConfigValue<T>(ConfigElement<T> element, T value)
    {
        if (Config == null) return;
        if (Config.TryGetEntry(CTG_NAME, element.Name, out ConfigEntry<T> configEntry))
            configEntry.Value = value;
        else
            ExplorerCore.Log("Could not get config entry '" + element.Name + "'");
    }

    public override void LoadConfig()
    {
        if (Config == null) return;
        foreach (KeyValuePair<string, IConfigElement> entry in ConfigManager.ConfigElements)
        {
            string key = entry.Key;
            ConfigDefinition def = new(CTG_NAME, key);
            if (Config.ContainsKey(def) && Config[def] is ConfigEntryBase configEntry)
            {
                IConfigElement config = entry.Value;
                config.BoxedValue = configEntry.BoxedValue;
            }
        }
    }

    public override void SaveConfig()
    {
        Config?.Save();
    }

    private void StartConfigWatcher()
    {
        if (Config == null)
            return;

        var configDirectory = Path.GetDirectoryName(Config.ConfigFilePath);
        var configFileName = Path.GetFileName(Config.ConfigFilePath);
        if (string.IsNullOrEmpty(configDirectory) || string.IsNullOrEmpty(configFileName))
            return;

        _configWatcher = new FileSystemWatcher(configDirectory, configFileName)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
            EnableRaisingEvents = true
        };
        _configWatcher.Changed += OnConfigFileChanged;

        _debounceTimer = new Timer(1000.0) { AutoReset = false };
        _debounceTimer.Elapsed += OnConfigReload;
    }

    private void OnConfigFileChanged(object sender, FileSystemEventArgs e)
    {
        if (_debounceTimer == null)
            return;

        _debounceTimer.Stop();
        _debounceTimer.Start();
    }

    private void OnConfigReload(object sender, ElapsedEventArgs e)
    {
        try
        {
            Config?.Reload();
            LoadConfig();
            ExplorerCore.Log("Configuration reloaded.");
        }
        catch (Exception ex)
        {
            ExplorerCore.LogError("Configuration reload failed: " + ex);
        }
    }

    public static void StopConfigWatcher()
    {
        var active = _active;
        _active = null;
        if (active == null)
            return;

        if (active._configWatcher != null)
        {
            active._configWatcher.Dispose();
            active._configWatcher = null;
        }

        if (active._debounceTimer != null)
        {
            active._debounceTimer.Dispose();
            active._debounceTimer = null;
        }
    }
}
