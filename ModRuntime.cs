using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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

        internal static AutoCrafterConfigStore Store;
        internal static AutoCrafterLimitsUi Ui;

        private static ConfigEntry<int> _defaultOutputLimitEntry;
        private static ConfigEntry<int> _defaultInputThresholdEntry;
        internal static int DefaultOutputLimitWhenEnabled => Mathf.Max(0, _defaultOutputLimitEntry?.Value ?? 0);
        internal static int DefaultInputThresholdWhenEnabled => Mathf.Max(0, _defaultInputThresholdEntry?.Value ?? 0);

        internal static readonly Dictionary<int, CachedScan> CachedScans = new Dictionary<int, CachedScan>();
        internal static readonly Dictionary<string, CachedScan> CachedPlanetWideScansByOutput = new Dictionary<string, CachedScan>(StringComparer.OrdinalIgnoreCase);
        internal static readonly Dictionary<int, string> BlockReasons = new Dictionary<int, string>();
        internal static readonly HashSet<int> KnownInventoryIdsBuffer = new HashSet<int>();
        private static readonly Dictionary<Group, int> GroupCounts = new Dictionary<Group, int>();

        /// <summary>The game fills this list for an Auto-Crafter just before calling its CraftIfPossible. Null if a game update renames it.</summary>
        private static readonly List<ValueTuple<GameObject, Group>> GameRangeListing =
            AccessTools.Field(typeof(MachineAutoCrafter), "_gosInRangeForListing")?.GetValue(null) as List<ValueTuple<GameObject, Group>>;

        private static readonly List<ValueTuple<GameObject, Group>> RangeListingBuffer = new List<ValueTuple<GameObject, Group>>();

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
            CachedPlanetWideScansByOutput.Clear();
            BlockReasons.Clear();
            Store.ReloadForSave(saveFileName);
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
                BlockReasons.Remove(worldObjectId);
                return true;
            }

            Dictionary<string, int> inRangeCounts = GetOrRefreshCounts(crafter, worldObjectId, craftTick);

            if (config.EnableOutputLimit && config.TargetOutputAmount > 0)
            {
                Dictionary<string, int> outputCounts = config.OutputLimitCountsPlanetWide ? GetOrRefreshCountsPlanetWide(outputGroup) : inRangeCounts;
                int outputCount = GetCount(outputCounts, outputGroup.GetId());
                if (outputCount >= config.TargetOutputAmount)
                {
                    reason = "Blocked: output limit reached (" + outputCount + "/" + config.TargetOutputAmount + ")";
                    BlockReasons[worldObjectId] = reason;
                    return false;
                }
            }

            if (config.EnableInputThreshold)
            {
                Dictionary<string, int> inputCounts = config.InputThresholdCountsPlanetWide ? GetOrRefreshCountsPlanetWide(outputGroup) : inRangeCounts;
                for (int i = 0; i < recipeIngredients.Count; i++)
                {
                    Group ingredient = recipeIngredients[i];
                    int threshold = config.GetThreshold(ingredient.GetId());
                    if (threshold <= 0)
                    {
                        continue;
                    }

                    int available = GetCount(inputCounts, ingredient.GetId());
                    if (available < threshold)
                    {
                        reason = "Blocked: input threshold " + ingredient.GetId() + " (" + available + "/" + threshold + ")";
                        BlockReasons[worldObjectId] = reason;
                        return false;
                    }
                }
            }

            BlockReasons.Remove(worldObjectId);
            return true;
        }

        internal static string GetBlockReason(MachineAutoCrafter crafter)
        {
            if (!TryGetAutoCrafterData(crafter, out int worldObjectId, out Group outputGroup))
            {
                return string.Empty;
            }

            if (outputGroup != null)
            {
                ShouldCraft(crafter, outputGroup, out string _);
            }

            if (BlockReasons.TryGetValue(worldObjectId, out string reason))
            {
                return reason;
            }

            return string.Empty;
        }

        internal static Dictionary<string, int> GetCurrentCounts(MachineAutoCrafter crafter)
        {
            if (!TryGetAutoCrafterData(crafter, out int worldObjectId, out Group _))
            {
                return null;
            }

            return GetOrRefreshCounts(crafter, worldObjectId);
        }

        internal static Dictionary<string, int> GetCountsPlanetWide(Group outputGroup)
        {
            return GetOrRefreshCountsPlanetWide(outputGroup);
        }

        internal static int GetCountFromSnapshot(Dictionary<string, int> counts, string itemId)
        {
            if (counts == null)
            {
                return 0;
            }

            return GetCount(counts, itemId);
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

        private static Dictionary<string, int> GetOrRefreshCountsPlanetWide(Group outputGroup)
        {
            if (outputGroup == null)
            {
                return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            }

            string outputKey = outputGroup.GetId();
            if (string.IsNullOrEmpty(outputKey))
            {
                return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            }

            if (CachedPlanetWideScansByOutput.TryGetValue(outputKey, out CachedScan cached)
                && Time.time - cached.LastScanTime <= ScanRefreshSeconds)
            {
                return cached.Counts;
            }

            Dictionary<string, int> fresh = ScanAndCountPlanetWide(outputGroup);
            CachedPlanetWideScansByOutput[outputKey] = new CachedScan
            {
                LastScanTime = Time.time,
                Counts = fresh
            };
            return fresh;
        }

        private static bool IsPlayerBuiltInventory(Inventory inventory)
        {
            if (inventory == null || WorldObjectsHandler.Instance == null)
            {
                return false;
            }

            WorldObject wo = WorldObjectsHandler.Instance.GetWorldObjectForInventory(inventory);
            return wo != null;
        }

        private static Dictionary<string, int> ScanAndCountPlanetWide(Group outputGroup)
        {
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            if (InventoriesHandler.Instance == null || outputGroup == null)
            {
                return counts;
            }

            Dictionary<int, Inventory> allInventories = InventoriesHandler.Instance.GetAllInventories();
            if (allInventories == null)
            {
                return counts;
            }

            GroupCounts.Clear();
            foreach (Inventory inventory in allInventories.Values)
            {
                if (inventory == null)
                {
                    continue;
                }

                if (!IsPlayerBuiltInventory(inventory))
                {
                    continue;
                }

                CountItems(inventory);
            }

            return CountsById();
        }

        private static Dictionary<string, int> ScanAndCount(MachineAutoCrafter crafter, bool craftTick)
        {
            KnownInventoryIdsBuffer.Clear();
            AddInventoryIds(crafter.gameObject, false);

            List<ValueTuple<GameObject, Group>> inRange = craftTick && GameRangeListing != null ? GameRangeListing : ScanRange(crafter);
            for (int i = 0; i < inRange.Count; i++)
            {
                GameObject go = inRange[i].Item1;
                Group group = inRange[i].Item2;
                if (group == null || group is GroupItem || go == null)
                {
                    continue;
                }

                AddInventoryIds(go, true);
            }

            GroupCounts.Clear();
            foreach (int inventoryId in KnownInventoryIdsBuffer)
            {
                CountItems(InventoriesHandler.Instance.GetInventoryById(inventoryId));
            }

            return CountsById();
        }

        private static List<ValueTuple<GameObject, Group>> ScanRange(MachineAutoCrafter crafter)
        {
            RangeListingBuffer.Clear();
            MachineGetInRange machineGetInRange = crafter.GetComponent<MachineGetInRange>();
            if (machineGetInRange != null)
            {
                machineGetInRange.GetGroupsInRange(crafter.GetRange(), (go, group) => AddAutoCrafterRangeListingEntry(RangeListingBuffer, go, group), crafter.objectRangeReferencePosition);
            }

            return RangeListingBuffer;
        }

        /// <summary>The container's inventories, read from its world object: much faster than searching its child components.</summary>
        private static void AddInventoryIds(GameObject container, bool withSecondary)
        {
            WorldObjectAssociated associated = container.GetComponentInChildren<WorldObjectAssociated>(true);
            WorldObject worldObject = associated != null ? associated.GetWorldObject() : null;
            if (worldObject == null)
            {
                return;
            }

            if (worldObject.HasLinkedInventory())
            {
                KnownInventoryIdsBuffer.Add(worldObject.GetLinkedInventoryId());
            }

            List<int> secondary = withSecondary ? worldObject.GetSecondaryInventoriesId() : null;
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

        private static Dictionary<string, int> CountsById()
        {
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

        /// <summary>
        /// Matches which entries MachineAutoCrafter puts in its range listing, without touching static fields
        /// shared with CraftIfPossible (calling GetGroupsInRangeForListing corrupts those).
        /// </summary>
        internal static void AddAutoCrafterRangeListingEntry(List<ValueTuple<GameObject, Group>> buffer, GameObject go, Group group)
        {
            if (go == null || group == null || buffer == null)
            {
                return;
            }

            if (group is GroupItem)
            {
                if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                {
                    WorldObjectAssociated componentInChildren = go.GetComponentInChildren<WorldObjectAssociated>(true);
                    if (componentInChildren == null || (componentInChildren.GetWorldObject().GetGrowth() > 0f && componentInChildren.GetWorldObject().GetGrowth() < 100f))
                    {
                        return;
                    }
                }

                buffer.Add(new ValueTuple<GameObject, Group>(go, group));
                return;
            }

            if (group.GetLogisticInterplanetaryType() != DataConfig.LogisticInterplanetaryType.Disabled
                && (go.GetComponentInChildren<InventoryAssociated>(true) != null || go.GetComponentInChildren<InventoryAssociatedProxy>(true) != null))
            {
                buffer.Add(new ValueTuple<GameObject, Group>(go, group));
            }
        }

        private static int GetCount(Dictionary<string, int> counts, string itemId)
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
            BlockReasons.Remove(worldObjectId);
        }

        internal sealed class CachedScan
        {
            public float LastScanTime;
            public Dictionary<string, int> Counts;
        }
    }
}
