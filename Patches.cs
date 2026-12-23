using System.Collections;
using HarmonyLib;
using SpaceCraft;
using Unity.Netcode;
using UnityEngine;

namespace AutoCrafterLimits
{
    [HarmonyPatch(typeof(MachineAutoCrafter), "CraftIfPossible")]
    internal static class MachineAutoCrafter_CraftIfPossible_Patch
    {
        private static bool Prefix(MachineAutoCrafter __instance, Group linkedGroup, out bool __state)
        {
            __state = NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer || ModRuntime.GetPause(__instance, linkedGroup, out string _) == Pause.None;
            return __state;
        }

        private static void Postfix(MachineAutoCrafter __instance, bool __state)
        {
            if (__state)
            {
                ModRuntime.OnCraftTried(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(MachineAutoCrafter), "TryToCraft")]
    internal static class MachineAutoCrafter_TryToCraft_Patch
    {
        private static void Postfix(MachineAutoCrafter __instance, ref IEnumerator __result)
        {
            __result = CraftSchedule.OnePerFrame(__instance, __result);
        }
    }

    [HarmonyPatch(typeof(MachineAutoCrafter), "GetRange")]
    internal static class MachineAutoCrafter_GetRange_Patch
    {
        private static void Prefix(MachineAutoCrafter __instance)
        {
            ModRuntime.ApplyRange(__instance);
        }
    }

    [HarmonyPatch(typeof(MachineAutoCrafter), "SetItemsInRange")]
    internal static class MachineAutoCrafter_SetItemsInRange_Patch
    {
        private static bool Prefix(MachineAutoCrafter __instance, out bool __state)
        {
            ModRuntime.ApplyRange(__instance);
            __state = !ModRuntime.TryReplaySearch(__instance);
            if (__state)
            {
                ModRuntime.BeginSearch(__instance);
            }

            return __state;
        }

        private static void Postfix(MachineAutoCrafter __instance, bool __state)
        {
            if (__state)
            {
                ModRuntime.EndSearch(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(MachineAutoCrafter), "GetInRange")]
    internal static class MachineAutoCrafter_GetInRange_Patch
    {
        private static void Prefix(GameObject go, Group group)
        {
            RangeSearch.AddFromGame(go, group);
        }
    }

    [HarmonyPatch(typeof(WorldObjectsHandler), "InstantiateWorldObject")]
    internal static class WorldObjectsHandler_InstantiateWorldObject_Patch
    {
        private static void Postfix(GameObject __result, WorldObject worldObject)
        {
            if (__result != null)
            {
                ModRuntime.OnObjectCreated(__result, worldObject);
            }
        }
    }

    // The game searches by colliders on the planet of the player, and by position on the others.
    [HarmonyPatch(typeof(WorldObjectsHandler), "UpdateAllWorldObjectsActivation")]
    internal static class WorldObjectsHandler_UpdateAllWorldObjectsActivation_Patch
    {
        private static void Postfix()
        {
            ModRuntime.Searches.Clear();
        }
    }

    // The game's Start runs right after the first opening and hides the recipe image, which holds the Limits button.
    [HarmonyPatch(typeof(UiWindowGroupSelector), "Start")]
    internal static class UiWindowGroupSelector_Start_Patch
    {
        private static void Prefix(UiWindowGroupSelector __instance, out bool __state)
        {
            __state = __instance.loadingAutoCrafterImage.gameObject.activeSelf;
        }

        private static void Postfix(UiWindowGroupSelector __instance, bool __state)
        {
            __instance.loadingAutoCrafterImage.gameObject.SetActive(__state);
        }
    }

    [HarmonyPatch(typeof(UiWindowGroupSelector), "OnOpenGroupSelectorUi")]
    internal static class UiWindowGroupSelector_OnOpenAutoCrafter_Patch
    {
        private static void Postfix(UiWindowGroupSelector __instance, MachineAutoCrafter autoCrafter)
        {
            ModRuntime.Ui.OnScreenOpened(__instance, autoCrafter);
        }
    }

    [HarmonyPatch(typeof(UiWindowGroupSelector), "OnClose")]
    internal static class UiWindowGroupSelector_OnClose_Patch
    {
        private static void Prefix()
        {
            ModRuntime.Ui.OnScreenClosed();
        }
    }

    [HarmonyPatch(typeof(JSONExport), "LoadFromJson")]
    internal static class JSONExport_LoadFromJson_Patch
    {
        private static void Postfix(bool __result, string _saveFileName)
        {
            if (!__result || string.IsNullOrEmpty(_saveFileName))
            {
                return;
            }

            SavedDataHandler handler = Managers.GetManager<SavedDataHandler>();
            if (handler == null)
            {
                return;
            }

            string current = handler.GetCurrentSaveFileName();
            if (string.IsNullOrEmpty(current) || current != _saveFileName)
            {
                return;
            }

            ModRuntime.ReloadForSave(_saveFileName);
        }
    }

    [HarmonyPatch(typeof(JSONExport), "CreateNewSaveFile")]
    internal static class JSONExport_CreateNewSaveFile_Patch
    {
        private static void Postfix(string saveFileName)
        {
            if (!string.IsNullOrEmpty(saveFileName))
            {
                ModRuntime.ReloadForSave(saveFileName);
            }
        }
    }

    [HarmonyPatch(typeof(WorldObjectsHandler), "DestroyWorldObject", typeof(WorldObject), typeof(bool))]
    internal static class WorldObjectsHandler_DestroyWorldObject_Patch
    {
        private static void Prefix(WorldObject worldObject)
        {
            if (worldObject == null)
            {
                return;
            }

            ModRuntime.RemoveCrafterState(worldObject.GetId());
        }
    }
}
