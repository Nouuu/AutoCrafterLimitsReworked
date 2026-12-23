using System;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace AutoCrafterLimits
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "rodikh.planetcrafter.autocrafterlimits";
        public const string PluginName = "AutoCrafter Limits Reworked";
        public const string PluginVersion = "1.1.1";

        internal static ConfigEntry<int> Range;

        private Harmony _harmony;
        private ConfigEntry<int> _defaultOutputLimitWhenEnabled;
        private ConfigEntry<int> _defaultInputThresholdWhenEnabled;

        private void Awake()
        {
            Range = Config.Bind(
                "General",
                "Range",
                20,
                new ConfigDescription("Auto-Crafter range in meters. The game uses 20. Each Auto-Crafter can override it in its limits window.", new AcceptableValueRange<int>(1, ModRuntime.MaxRange)));

            Range.SettingChanged += (_, _) => ModRuntime.Searches.Clear();

            _defaultOutputLimitWhenEnabled = Config.Bind(
                "Defaults",
                "DefaultOutputLimitWhenEnabled",
                30,
                "Default output limit (0 = unlimited).");

            _defaultInputThresholdWhenEnabled = Config.Bind(
                "Defaults",
                "DefaultInputThresholdWhenEnabled",
                30,
                "Default per-ingredient limit (0 = no threshold).");

            _harmony = new Harmony(PluginGuid);
            try
            {
                ModRuntime.Initialize(Logger, _defaultOutputLimitWhenEnabled, _defaultInputThresholdWhenEnabled);
                _harmony.PatchAll();
            }
            catch (Exception ex)
            {
                _harmony.UnpatchSelf();
                Logger.LogError("The mod is off: it does not support this version of the game. " + ex);
                return;
            }

            GameObject uiObject = new GameObject("AutoCrafterLimitsUi");
            DontDestroyOnLoad(uiObject);
            ModRuntime.Ui = uiObject.AddComponent<LimitsWindow>();
            uiObject.AddComponent<GameSaveListener>();

            Logger.LogInfo("AutoCrafterLimits initialized.");
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }
    }
}
