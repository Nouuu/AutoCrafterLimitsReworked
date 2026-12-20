using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;

namespace AutoCrafterLimits
{
    internal sealed class AutoCrafterConfigStore
    {
        /// <summary>Set once the file is read in full, so that a save never replaces limits that were not loaded.</summary>
        private string _path;
        private readonly ManualLogSource _logger;
        private readonly Dictionary<int, AutoCrafterLimitConfig> _configs = new Dictionary<int, AutoCrafterLimitConfig>();

        private AutoCrafterConfigStore(ManualLogSource logger)
        {
            _logger = logger;
        }

        public static AutoCrafterConfigStore Create(ManualLogSource logger)
        {
            return new AutoCrafterConfigStore(logger);
        }

        /// <summary>
        /// Switch to a save file's config: clear current state, load from path if it exists.
        /// Path: BepInEx/config/AutoCrafterLimits/{saveFileName}.json (avoids polluting the game's save folder)
        /// </summary>
        public void ReloadForSave(string saveFileName)
        {
            string folder = Path.Combine(Paths.ConfigPath, "AutoCrafterLimits");
            string path = Path.Combine(folder, saveFileName + ".json");
            _path = null;
            _configs.Clear();

            try
            {
                Directory.CreateDirectory(folder);
                PersistedStore persisted = JsonHelper.Deserialize(File.Exists(path) ? File.ReadAllText(path) : "");
                for (int i = 0; i < persisted.AutoCrafters.Length; i++)
                {
                    PersistedCrafterConfig entry = persisted.AutoCrafters[i];
                    if (entry == null)
                    {
                        continue;
                    }

                    AutoCrafterLimitConfig runtime = new AutoCrafterLimitConfig(entry.Id)
                    {
                        LastOutputGroupId = entry.LastOutputGroupId,
                        EnableOutputLimit = entry.EnableOutputLimit,
                        OutputLimitCountsPlanetWide = entry.OutputLimitCountsPlanetWide,
                        TargetOutputAmount = Math.Max(0, entry.TargetOutputAmount),
                        EnableInputThreshold = entry.EnableInputThreshold,
                        InputThresholdCountsPlanetWide = entry.InputThresholdCountsPlanetWide,
                        Range = entry.Range
                    };

                    if (entry.InputThresholds != null)
                    {
                        for (int t = 0; t < entry.InputThresholds.Length; t++)
                        {
                            PersistedThreshold threshold = entry.InputThresholds[t];
                            if (threshold == null || string.IsNullOrEmpty(threshold.ItemId))
                            {
                                continue;
                            }

                            runtime.SetThreshold(threshold.ItemId, Math.Max(0, threshold.Amount));
                        }
                    }

                    _configs[entry.Id] = runtime;
                }

                _path = path;
            }
            catch (Exception ex)
            {
                _logger.LogError("Could not read " + path + ". The file is kept as it is, and limits set now will not be saved. " + ex);
            }
        }

        public AutoCrafterLimitConfig GetOrCreate(int crafterId)
        {
            if (_configs.TryGetValue(crafterId, out AutoCrafterLimitConfig config))
            {
                return config;
            }

            config = new AutoCrafterLimitConfig(crafterId);
            _configs[crafterId] = config;
            return config;
        }

        public bool Remove(int crafterId)
        {
            return _configs.Remove(crafterId);
        }

        public void Save()
        {
            if (_path == null)
            {
                return;
            }

            try
            {
                File.WriteAllText(_path, Serialize());
            }
            catch (Exception ex)
            {
                _logger.LogError("Failed to save AutoCrafterLimits.json: " + ex);
            }
        }

        /// <summary>Written by hand, because Unity's JsonUtility fails on arrays. Only keeps crafters that have settings.</summary>
        private string Serialize()
        {
            List<string> crafterJsons = new List<string>();
            foreach (KeyValuePair<int, AutoCrafterLimitConfig> kvp in _configs)
            {
                if (!HasSettings(kvp.Value))
                {
                    continue;
                }
                List<string> thresholdJsons = new List<string>();
                foreach (KeyValuePair<string, int> t in kvp.Value.InputThresholds)
                {
                    thresholdJsons.Add("{\"ItemId\":\"" + EscapeJsonString(t.Key) + "\",\"Amount\":" + Math.Max(0, t.Value) + "}");
                }
                string thresholdsArray = "[" + string.Join(",", thresholdJsons) + "]";
                string lastOutput = kvp.Value.LastOutputGroupId != null ? "\"" + EscapeJsonString(kvp.Value.LastOutputGroupId) + "\"" : "null";
                string crafterJson = "{\"Id\":" + kvp.Key
                    + ",\"LastOutputGroupId\":" + lastOutput
                    + ",\"EnableOutputLimit\":" + (kvp.Value.EnableOutputLimit ? "true" : "false")
                    + ",\"OutputLimitCountsPlanetWide\":" + (kvp.Value.OutputLimitCountsPlanetWide ? "true" : "false")
                    + ",\"TargetOutputAmount\":" + Math.Max(0, kvp.Value.TargetOutputAmount)
                    + ",\"EnableInputThreshold\":" + (kvp.Value.EnableInputThreshold ? "true" : "false")
                    + ",\"InputThresholdCountsPlanetWide\":" + (kvp.Value.InputThresholdCountsPlanetWide ? "true" : "false")
                    + (kvp.Value.Range > 0 ? ",\"Range\":" + kvp.Value.Range : "")
                    + ",\"InputThresholds\":" + thresholdsArray + "}";
                crafterJsons.Add(crafterJson);
            }
            return "{\"AutoCrafters\":[" + string.Join(",", crafterJsons) + "]}";
        }

        private static string EscapeJsonString(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static bool HasSettings(AutoCrafterLimitConfig config)
        {
            return config.TargetOutputAmount > 0 || config.Range > 0 || config.InputThresholds.Values.Any(amount => amount > 0);
        }
    }
}
