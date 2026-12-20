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

namespace SpaceCraft
{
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
    }
}
