using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCraft;
using UnityEngine;

namespace AutoCrafterLimits
{
    internal sealed class AutoCrafterLimitConfig
    {
        public readonly int OwnerId;
        public string LastOutputGroupId;
        public bool EnableOutputLimit;
        public bool OutputLimitCountsPlanetWide;
        public int TargetOutputAmount;
        public bool EnableInputThreshold;
        public bool InputThresholdCountsPlanetWide;
        /// <summary>In meters. 0 = follow the mod's Range setting.</summary>
        public int Range;
        public readonly Dictionary<string, int> InputThresholds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public AutoCrafterLimitConfig(int ownerId)
        {
            OwnerId = ownerId;
            EnableOutputLimit = false;
            TargetOutputAmount = 0;
            EnableInputThreshold = false;
        }

        public int GetThreshold(string itemId)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                return 0;
            }

            return InputThresholds.TryGetValue(itemId, out int value) ? value : 0;
        }

        public void SetThreshold(string itemId, int value)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                return;
            }

            InputThresholds[itemId] = Mathf.Max(0, value);
        }

        /// <summary>Sets all thresholds that are currently 0 to <paramref name="defaultValue"/>. Used when enabling input thresholds so already-known ingredients receive the configured default.</summary>
        private void ApplyDefaultThreshold(int defaultValue)
        {
            if (defaultValue <= 0)
            {
                return;
            }

            List<string> keys = new List<string>(InputThresholds.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                if (InputThresholds[keys[i]] == 0)
                {
                    InputThresholds[keys[i]] = defaultValue;
                }
            }
        }

        public void SetOutputLimitEnabled(bool enabled)
        {
            EnableOutputLimit = enabled;
            if (enabled && TargetOutputAmount == 0)
            {
                TargetOutputAmount = ModRuntime.DefaultOutputLimitWhenEnabled;
            }
        }

        public void SetInputThresholdEnabled(bool enabled)
        {
            EnableInputThreshold = enabled;
            if (enabled && InputThresholds.Values.All(amount => amount == 0))
            {
                ApplyDefaultThreshold(ModRuntime.DefaultInputThresholdWhenEnabled);
            }
        }

        public void AdaptToRecipe(List<Group> ingredients)
        {
            HashSet<string> ingredientIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Group ingredient in ingredients)
            {
                ingredientIds.Add(ingredient.GetId());
                InputThresholds.TryAdd(ingredient.GetId(), 0);
            }

            foreach (string removed in InputThresholds.Keys.Where(id => !ingredientIds.Contains(id)).ToList())
            {
                InputThresholds.Remove(removed);
            }
        }

        /// <summary>If the output recipe changed, resets all limits to defaults.</summary>
        public void ResetIfRecipeChanged(string outputGroupId)
        {
            if (string.IsNullOrEmpty(outputGroupId) || LastOutputGroupId == outputGroupId)
            {
                return;
            }

            bool hadPreviousRecipe = !string.IsNullOrEmpty(LastOutputGroupId);
            LastOutputGroupId = outputGroupId;

            if (hadPreviousRecipe)
            {
                ResetToDefaults();
            }
        }

        private void ResetToDefaults()
        {
            EnableOutputLimit = false;
            OutputLimitCountsPlanetWide = false;
            TargetOutputAmount = 0;
            EnableInputThreshold = false;
            InputThresholdCountsPlanetWide = false;
            InputThresholds.Clear();
        }
    }
}
