using System.Collections;
using SpaceCraft;
using UnityEngine;

namespace AutoCrafterLimits
{
    internal static class CraftSchedule
    {
        private const float SearchAgainSeconds = 60f;
        private static float _lastSearch;
        private static int _lastFrame;

        /// <summary>True while a machine takes its turn, false when the window asks for the same list.</summary>
        internal static bool InTurn { get; private set; }

        /// <summary>
        /// The mod knows what was built around a machine. Only a machine that lacks an ingredient runs the game's slow search again,
        /// for what came in another way, at most once a minute, and one machine per second.
        /// </summary>
        internal static bool MustSearch(float lastSearch, bool lacksIngredient)
        {
            if (!lacksIngredient || Time.time - lastSearch < SearchAgainSeconds || Time.time - _lastSearch < 1f)
            {
                return false;
            }

            _lastSearch = Time.time;
            return true;
        }

        /// <summary>
        /// Each machine waits a fixed time after its own turn. Two that meet in a frame would then stay together for good,
        /// and every freeze gathers more of them, so only one machine takes its turn in a frame.
        /// </summary>
        internal static IEnumerator OnePerFrame(MachineAutoCrafter crafter, IEnumerator machine)
        {
            machine.MoveNext(); // the game's start delay, different for each machine
            yield return machine.Current;

            while (true)
            {
                while (_lastFrame == Time.frameCount)
                {
                    yield return null;
                }

                _lastFrame = Time.frameCount;
                if (!ModRuntime.IsPaused(crafter) && !TakeTurn(machine))
                {
                    yield break;
                }

                yield return machine.Current;
            }
        }

        private static bool TakeTurn(IEnumerator machine)
        {
            InTurn = true;
            try
            {
                return machine.MoveNext();
            }
            finally
            {
                InTurn = false;
            }
        }
    }
}
