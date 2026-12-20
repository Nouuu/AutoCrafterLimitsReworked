using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SpaceCraft;
using Unity.Netcode;

namespace AutoCrafterLimits
{
    [HarmonyPatch(typeof(MachineAutoCrafter), "CraftIfPossible")]
    internal static class MachineAutoCrafter_CraftIfPossible_Patch
    {
        private static bool Prefix(MachineAutoCrafter __instance, Group linkedGroup)
        {
            if (__instance == null || linkedGroup == null)
            {
                return true;
            }

            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
            {
                return true;
            }

            return ModRuntime.ShouldCraft(__instance, linkedGroup, out string _, craftTick: true);
        }
    }

    [HarmonyPatch]
    internal static class MachineAutoCrafter_Range_Patch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(MachineAutoCrafter), "SetItemsInRange");
            yield return AccessTools.Method(typeof(MachineAutoCrafter), "GetRange");
        }

        private static void Prefix(MachineAutoCrafter __instance)
        {
            ModRuntime.ApplyRange(__instance);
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

    [HarmonyPatch(typeof(WorldObjectsHandler), "DestroyWorldObject", new Type[] { typeof(WorldObject), typeof(bool) })]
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
