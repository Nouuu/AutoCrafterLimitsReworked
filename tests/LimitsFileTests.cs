using System.IO;
using AutoCrafterLimits;
using BepInEx;
using BepInEx.Logging;

namespace Tests
{
    /// <summary>The player's limits must survive, whatever happens when they are loaded.</summary>
    internal static class LimitsFileTests
    {
        private static readonly string Folder = Path.Combine(Paths.ConfigPath, "AutoCrafterLimits");
        private static readonly string LimitsFile = Path.Combine(Folder, "Standard-1.json");

        internal static void Run(string fixture)
        {
            string limits = File.ReadAllText(fixture);

            AutoCrafterConfigStore store = Start(limits);
            store.ReloadForSave("Standard-1");
            SaveAndCheckUnchanged(store, "loaded then saved", limits);

            store = Start(limits);
            SaveAndCheckUnchanged(store, "saved without being loaded", limits);

            foreach (int length in new[] { 5, limits.Length / 2, limits.Length - 2 })
            {
                string cut = limits.Substring(0, length);
                store = Start(cut);
                store.ReloadForSave("Standard-1");
                SaveAndCheckUnchanged(store, "file cut after " + length + " characters", cut);
            }

            store = Start(limits);
            using (new FileStream(LimitsFile, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                store.ReloadForSave("Standard-1");
            }

            SaveAndCheckUnchanged(store, "file locked by another program", limits);

            store = Start(limits);
            store.ReloadForSave("Standard-2");
            store.GetOrCreate(1).TargetOutputAmount = 7;
            SaveAndCheckUnchanged(store, "new game", limits);
            Program.Check("new game: its limits are saved in its own file", File.ReadAllText(Path.Combine(Folder, "Standard-2.json")).Contains("\"TargetOutputAmount\":7"));

            Directory.Delete(Paths.ConfigPath, true);
        }

        private static AutoCrafterConfigStore Start(string content)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(LimitsFile, content);
            return AutoCrafterConfigStore.Create(new ManualLogSource());
        }

        private static void SaveAndCheckUnchanged(AutoCrafterConfigStore store, string situation, string expected)
        {
            store.Save();
            Program.Check(situation + ": the limits file is unchanged", File.ReadAllText(LimitsFile) == expected);
        }
    }
}
