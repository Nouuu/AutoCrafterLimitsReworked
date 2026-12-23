using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using SpaceCraft;
using Unity.Netcode;
using UnityEngine;

namespace AutoCrafterLimits
{
    internal enum Pause
    {
        None,
        StockReached,
        BelowReserve
    }

    internal static class ModRuntime
    {
        private const float ScanRefreshSeconds = 2f;
        internal const int MaxRange = 500;

        internal static AutoCrafterConfigStore Store;
        internal static LimitsWindow Ui;

        private static ConfigEntry<int> _defaultOutputLimitEntry;
        private static ConfigEntry<int> _defaultInputThresholdEntry;
        internal static int DefaultOutputLimitWhenEnabled => Mathf.Max(0, _defaultOutputLimitEntry?.Value ?? 0);
        internal static int DefaultInputThresholdWhenEnabled => Mathf.Max(0, _defaultInputThresholdEntry?.Value ?? 0);

        internal static readonly Dictionary<int, RangeSearch> Searches = new Dictionary<int, RangeSearch>();
        private static readonly Dictionary<int, CachedScan> CachedPlanetWideScans = new Dictionary<int, CachedScan>();
        private static readonly HashSet<int> KnownInventoryIdsBuffer = new HashSet<int>();
        private static readonly Dictionary<Group, int> GroupCounts = new Dictionary<Group, int>();

        /// <summary>The ingredients that the game did not find for the last craft.</summary>
        private static readonly List<Group> MissingIngredients = (List<Group>)AccessTools.Field(typeof(MachineAutoCrafter), "_recipeCopy").GetValue(null);

        private static bool IsServer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        internal static void Initialize(ManualLogSource logger, ConfigEntry<int> defaultOutputLimit, ConfigEntry<int> defaultInputThreshold)
        {
            RuntimeHelpers.RunClassConstructor(typeof(RangeSearch).TypeHandle); // a missing game member must fail here, where the mod turns itself off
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

            Searches.Clear();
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

        internal static Pause GetPause(MachineAutoCrafter crafter, Group outputGroup, out string reason)
        {
            reason = string.Empty;
            if (crafter == null || outputGroup == null)
            {
                return Pause.None;
            }

            if (!TryGetAutoCrafterData(crafter, out int worldObjectId, out Group _))
            {
                return Pause.None;
            }

            AutoCrafterLimitConfig config = Store.GetOrCreate(worldObjectId);
            config.ResetIfRecipeChanged(outputGroup.GetId());

            List<Group> recipeIngredients = outputGroup.GetRecipe().GetIngredientsGroupInRecipe();
            config.AdaptToRecipe(recipeIngredients);
            if (!config.EnableOutputLimit && !config.EnableInputThreshold)
            {
                return Pause.None;
            }

            Dictionary<string, int> inRangeCounts = GetOrRefreshCounts(crafter, worldObjectId);

            if (config.EnableOutputLimit && config.TargetOutputAmount > 0)
            {
                Dictionary<string, int> outputCounts = config.OutputLimitCountsPlanetWide ? GetCountsPlanetWide(crafter) : inRangeCounts;
                int outputCount = GetCount(outputCounts, outputGroup.GetId());
                if (outputCount >= config.TargetOutputAmount)
                {
                    reason = "Paused: stock reached (" + outputCount + "/" + config.TargetOutputAmount + ")";
                    return Pause.StockReached;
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
                    return Pause.BelowReserve;
                }
            }

            return Pause.None;
        }

        /// <summary>A machine that no search has seen yet is not paused: the game's next turn makes that search.</summary>
        internal static bool IsPaused(MachineAutoCrafter crafter)
        {
            if (!IsServer || !TryGetAutoCrafterData(crafter, out int worldObjectId, out Group outputGroup) || !Searches.TryGetValue(worldObjectId, out RangeSearch search))
            {
                return false;
            }

            Pause pause = GetPause(crafter, outputGroup, out string _);
            if (pause == Pause.BelowReserve && CraftSchedule.MustSearch(search.StartTime, true))
            {
                Searches.Remove(worldObjectId);
                return false;
            }

            return pause != Pause.None;
        }

        /// <summary>True when the game's lists were filled without its search.</summary>
        internal static bool TryReplaySearch(MachineAutoCrafter crafter)
        {
            if (!CraftSchedule.InTurn || !IsServer || !TryGetAutoCrafterData(crafter, out int worldObjectId, out Group _)
                || !Searches.TryGetValue(worldObjectId, out RangeSearch search)
                || CraftSchedule.MustSearch(search.StartTime, search.LacksIngredient))
            {
                return false;
            }

            search.Replay(crafter);
            return true;
        }

        internal static void BeginSearch(MachineAutoCrafter crafter)
        {
            WorldObject machine = crafter.GetComponent<WorldObjectAssociated>()?.GetWorldObject();
            if (machine != null)
            {
                RangeSearch.Begin(crafter, machine);
            }
        }

        internal static void EndSearch(MachineAutoCrafter crafter)
        {
            RangeSearch search = RangeSearch.End();
            if (search != null && TryGetAutoCrafterData(crafter, out int worldObjectId, out Group _))
            {
                Searches[worldObjectId] = search;
            }
        }

        internal static void OnCraftTried(MachineAutoCrafter crafter)
        {
            if (TryGetAutoCrafterData(crafter, out int worldObjectId, out Group _) && Searches.TryGetValue(worldObjectId, out RangeSearch search))
            {
                search.LacksIngredient = MissingIngredients.Count > 0;
                search.Counts = null;
            }
        }

        internal static void OnObjectCreated(GameObject gameObject, WorldObject worldObject)
        {
            foreach (KeyValuePair<int, RangeSearch> search in Searches.ToList())
            {
                if (!search.Value.TryAdd(gameObject, worldObject))
                {
                    Searches.Remove(search.Key);
                }
            }
        }

        internal static string GetBlockReason(MachineAutoCrafter crafter)
        {
            TryGetAutoCrafterData(crafter, out int _, out Group outputGroup);
            GetPause(crafter, outputGroup, out string reason);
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

        private static Dictionary<string, int> GetOrRefreshCounts(MachineAutoCrafter crafter, int worldObjectId)
        {
            bool known = Searches.TryGetValue(worldObjectId, out RangeSearch search);
            if (known && search.Counts != null && Time.time - search.CountTime <= ScanRefreshSeconds)
            {
                return search.Counts;
            }

            if (!known || !IsServer)
            {
                crafter.GetGroupsInRangeForListing(); // only the host is told of new objects
                search = Searches[worldObjectId];
            }

            KnownInventoryIdsBuffer.Clear();
            AddInventoryIds(crafter.GetComponent<WorldObjectAssociated>().GetWorldObject(), false);
            foreach (WorldObject container in search.GetContainers())
            {
                AddInventoryIds(container, true);
            }

            search.Counts = CountInventories(KnownInventoryIdsBuffer);
            search.CountTime = Time.time;
            return search.Counts;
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

            Dictionary<string, int> fresh = CountInventories(KnownInventoryIdsBuffer);
            CachedPlanetWideScans[planet] = new CachedScan
            {
                LastScanTime = Time.time,
                Counts = fresh
            };
            return fresh;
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

        private static Dictionary<string, int> CountInventories(HashSet<int> inventoryIds)
        {
            GroupCounts.Clear();
            foreach (int inventoryId in inventoryIds)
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

            return counts.TryGetValue(itemId, out int value) ? value : 0;
        }

        internal static void RemoveCrafterState(int worldObjectId)
        {
            if (!Store.Remove(worldObjectId))
            {
                return;
            }

            Searches.Remove(worldObjectId);
        }

        private sealed class CachedScan
        {
            public float LastScanTime;
            public Dictionary<string, int> Counts;
        }
    }
}
