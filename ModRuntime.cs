using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using SpaceCraft;
using Unity.Netcode;
using UnityEngine;

namespace AutoCrafterLimits
{
    internal static class ModRuntime
    {
        internal const float ScanRefreshSeconds = 2f;
        internal const int MaxRange = 500;

        internal static AutoCrafterConfigStore Store;
        internal static LimitsWindow Ui;

        private static ConfigEntry<int> _defaultOutputLimitEntry;
        private static ConfigEntry<int> _defaultInputThresholdEntry;
        internal static int DefaultOutputLimitWhenEnabled => Mathf.Max(0, _defaultOutputLimitEntry?.Value ?? 0);
        internal static int DefaultInputThresholdWhenEnabled => Mathf.Max(0, _defaultInputThresholdEntry?.Value ?? 0);

        internal static readonly Dictionary<int, CachedScan> CachedScans = new Dictionary<int, CachedScan>();
        internal static readonly Dictionary<int, CachedScan> CachedPlanetWideScans = new Dictionary<int, CachedScan>();
        internal static readonly HashSet<int> KnownInventoryIdsBuffer = new HashSet<int>();
        private static readonly Dictionary<Group, int> GroupCounts = new Dictionary<Group, int>();

        /// <summary>The game fills this list for an Auto-Crafter just before calling its CraftIfPossible.</summary>
        private static readonly List<ValueTuple<GameObject, Group>> GameRangeListing =
            (List<ValueTuple<GameObject, Group>>)AccessTools.Field(typeof(MachineAutoCrafter), "_gosInRangeForListing").GetValue(null);


        internal static void Initialize(ManualLogSource logger, ConfigEntry<int> defaultOutputLimit, ConfigEntry<int> defaultInputThreshold)
        {
            Store = AutoCrafterConfigStore.Create(logger);
            _defaultOutputLimitEntry = defaultOutputLimit;
            _defaultInputThresholdEntry = defaultInputThreshold;
        }

        /// <summary>
        /// Reload config for the current save file. Call when a save is loaded or a new game is created.
        /// </summary>
        internal static void ReloadForSave(string saveFileName)
        {
            if (Store == null || string.IsNullOrEmpty(saveFileName))
            {
                return;
            }

            CachedScans.Clear();
            CachedPlanetWideScans.Clear();
            Store.ReloadForSave(saveFileName);
        }

        internal static void ApplyRange(MachineAutoCrafter crafter)
        {
            int custom = TryGetAutoCrafterData(crafter, out int id, out Group _) ? Store.GetOrCreate(id).Range : 0;
            crafter.range = custom > 0 ? custom : Plugin.Range.Value;
        }

        internal static bool TryGetAutoCrafterData(MachineAutoCrafter crafter, out int worldObjectId, out Group selectedOutputGroup)
        {
            worldObjectId = -1;
            selectedOutputGroup = null;
            if (crafter == null)
            {
                return false;
            }

            WorldObjectAssociated associated = crafter.GetComponent<WorldObjectAssociated>();
            if (associated == null)
            {
                return false;
            }

            WorldObject wo = associated.GetWorldObject();
            if (wo == null)
            {
                return false;
            }

            worldObjectId = wo.GetId();
            List<Group> linkedGroups = wo.GetLinkedGroups();
            if (linkedGroups != null && linkedGroups.Count > 0)
            {
                selectedOutputGroup = linkedGroups[0];
            }

            return true;
        }

        internal static bool ShouldCraft(MachineAutoCrafter crafter, Group outputGroup, out string reason, bool craftTick = false)
        {
            reason = string.Empty;
            if (crafter == null || outputGroup == null)
            {
                return true;
            }

            if (!TryGetAutoCrafterData(crafter, out int worldObjectId, out Group _))
            {
                return true;
            }

            AutoCrafterLimitConfig config = Store.GetOrCreate(worldObjectId);
            config.ResetIfRecipeChanged(outputGroup.GetId());

            List<Group> recipeIngredients = outputGroup.GetRecipe().GetIngredientsGroupInRecipe();
            config.AdaptToRecipe(recipeIngredients);
            if (!config.EnableOutputLimit && !config.EnableInputThreshold)
            {
                return true;
            }

            Dictionary<string, int> inRangeCounts = GetOrRefreshCounts(crafter, worldObjectId, craftTick);

            if (config.EnableOutputLimit && config.TargetOutputAmount > 0)
            {
                Dictionary<string, int> outputCounts = config.OutputLimitCountsPlanetWide ? GetCountsPlanetWide(crafter) : inRangeCounts;
                int outputCount = GetCount(outputCounts, outputGroup.GetId());
                if (outputCount >= config.TargetOutputAmount)
                {
                    reason = "Paused: stock reached (" + outputCount + "/" + config.TargetOutputAmount + ")";
                    return false;
                }
            }

            if (config.EnableInputThreshold)
            {
                Dictionary<string, int> inputCounts = config.InputThresholdCountsPlanetWide ? GetCountsPlanetWide(crafter) : inRangeCounts;
                foreach (Group ingredient in recipeIngredients.Distinct())
                {
                    int threshold = config.GetThreshold(ingredient.GetId());
                    int available = GetCount(inputCounts, ingredient.GetId());
                    if (available < threshold)
                    {
                        reason += "\n" + Readable.GetGroupName(ingredient) + "  " + available + "/" + threshold;
                    }
                }

                if (reason != string.Empty)
                {
                    reason = "Paused: ingredients below reserve" + reason;
                    return false;
                }
            }

            return true;
        }

        internal static string GetBlockReason(MachineAutoCrafter crafter)
        {
            TryGetAutoCrafterData(crafter, out int _, out Group outputGroup);
            ShouldCraft(crafter, outputGroup, out string reason);
            return reason;
        }

        internal static Dictionary<string, int> GetCurrentCounts(MachineAutoCrafter crafter)
        {
            if (!TryGetAutoCrafterData(crafter, out int worldObjectId, out Group _))
            {
                return null;
            }

            return GetOrRefreshCounts(crafter, worldObjectId);
        }

        private static Dictionary<string, int> GetOrRefreshCounts(MachineAutoCrafter crafter, int worldObjectId, bool craftTick = false)
        {
            if (CachedScans.TryGetValue(worldObjectId, out CachedScan cached))
            {
                if (Time.time - cached.LastScanTime <= ScanRefreshSeconds)
                {
                    return cached.Counts;
                }
            }

            Dictionary<string, int> fresh = ScanAndCount(crafter, craftTick);
            CachedScans[worldObjectId] = new CachedScan
            {
                LastScanTime = Time.time,
                Counts = fresh
            };
            return fresh;
        }

        internal static Dictionary<string, int> GetCountsPlanetWide(MachineAutoCrafter crafter)
        {
            int planet = crafter.GetComponent<WorldObjectAssociated>().GetWorldObject().GetPlanetHash();
            if (CachedPlanetWideScans.TryGetValue(planet, out CachedScan cached)
                && Time.time - cached.LastScanTime <= ScanRefreshSeconds)
            {
                return cached.Counts;
            }

            KnownInventoryIdsBuffer.Clear();
            foreach (WorldObject container in WorldObjectsHandler.Instance.GetConstructedWorldObjects())
            {
                if (container.GetPlanetHash() == planet)
                {
                    AddInventoryIds(container, true);
                }
            }

            Dictionary<string, int> fresh = CountKnownInventories();
            CachedPlanetWideScans[planet] = new CachedScan
            {
                LastScanTime = Time.time,
                Counts = fresh
            };
            return fresh;
        }

        private static Dictionary<string, int> ScanAndCount(MachineAutoCrafter crafter, bool craftTick)
        {
            KnownInventoryIdsBuffer.Clear();
            AddInventoryIds(crafter.GetComponent<WorldObjectAssociated>().GetWorldObject(), false);

            if (!craftTick)
            {
                crafter.GetGroupsInRangeForListing();
            }

            foreach ((GameObject container, Group group) in GameRangeListing)
            {
                if (!(group is GroupItem))
                {
                    AddInventoryIds(container.GetComponentInChildren<WorldObjectAssociated>(true)?.GetWorldObject(), true);
                }
            }

            return CountKnownInventories();
        }

        /// <summary>The container's inventories, read from its world object: much faster than searching its child components.</summary>
        private static void AddInventoryIds(WorldObject container, bool withSecondary)
        {
            if (container == null)
            {
                return;
            }

            if (container.HasLinkedInventory())
            {
                KnownInventoryIdsBuffer.Add(container.GetLinkedInventoryId());
            }

            List<int> secondary = withSecondary ? container.GetSecondaryInventoriesId() : null;
            for (int i = 0; secondary != null && i < secondary.Count; i++)
            {
                KnownInventoryIdsBuffer.Add(secondary[i]);
            }
        }

        /// <summary>Counts by Group reference: a big base holds 20,000 items, too many to hash their names one by one.</summary>
        private static void CountItems(Inventory inventory)
        {
            if (inventory == null)
            {
                return;
            }

            ReadOnlyCollection<WorldObject> items = inventory.GetInsideWorldObjects();
            for (int i = 0; i < items.Count; i++)
            {
                Group group = items[i]?.GetGroup();
                if (group == null)
                {
                    continue;
                }

                GroupCounts.TryGetValue(group, out int current);
                GroupCounts[group] = current + 1;
            }
        }

        private static Dictionary<string, int> CountKnownInventories()
        {
            GroupCounts.Clear();
            foreach (int inventoryId in KnownInventoryIdsBuffer)
            {
                CountItems(InventoriesHandler.Instance.GetInventoryById(inventoryId));
            }

            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<Group, int> entry in GroupCounts)
            {
                string itemId = entry.Key.GetId();
                if (!string.IsNullOrEmpty(itemId))
                {
                    counts.TryGetValue(itemId, out int current);
                    counts[itemId] = current + entry.Value;
                }
            }

            return counts;
        }

        internal static int GetCount(Dictionary<string, int> counts, string itemId)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                return 0;
            }

            int value;
            return counts.TryGetValue(itemId, out value) ? value : 0;
        }

        internal static void RemoveCrafterState(int worldObjectId)
        {
            if (!Store.Remove(worldObjectId))
            {
                return;
            }

            CachedScans.Remove(worldObjectId);
        }

        internal sealed class CachedScan
        {
            public float LastScanTime;
            public Dictionary<string, int> Counts;
        }
    }
}
