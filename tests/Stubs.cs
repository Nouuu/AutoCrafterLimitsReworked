// Stand-ins for the few game and BepInEx members used by the linked files, which need a running game.
using System.IO;

namespace BepInEx
{
    internal static class Paths
    {
        internal static readonly string ConfigPath = Path.Combine(Path.GetTempPath(), "AutoCrafterLimitsTests");
    }
}

namespace BepInEx.Logging
{
    internal sealed class ManualLogSource
    {
        internal void LogError(object message)
        {
        }
    }
}

namespace UnityEngine
{
    internal static class Time
    {
        internal static int frameCount;
        internal static float time;
    }

    internal sealed class WaitForSeconds
    {
        internal readonly float Seconds;

        internal WaitForSeconds(float seconds)
        {
            Seconds = seconds;
        }
    }
}

namespace SpaceCraft
{
    internal sealed class MachineAutoCrafter
    {
    }

    internal sealed class Group
    {
        internal string GetId()
        {
            return "";
        }
    }
}

namespace AutoCrafterLimits
{
    internal static class ModRuntime
    {
        internal const int DefaultOutputLimitWhenEnabled = 30;
        internal const int DefaultInputThresholdWhenEnabled = 30;
        internal static bool Paused;

        internal static bool IsPaused(SpaceCraft.MachineAutoCrafter crafter)
        {
            return Paused;
        }
    }
}
