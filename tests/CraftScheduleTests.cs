using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AutoCrafterLimits;
using SpaceCraft;
using UnityEngine;

namespace Tests
{
    /// <summary>Plays two minutes of 40 Auto-Crafters at 60 frames per second, with a one second freeze like a game save.</summary>
    internal static class CraftScheduleTests
    {
        private const int Machines = 40;
        private static readonly List<int>[] Turns = new List<int>[Machines];
        private static bool _turnsSeen;

        internal static void Run()
        {
            Play();
            int biggestGroup = Turns.SelectMany(frames => frames).GroupBy(frame => frame).Max(group => group.Count());
            Program.Check("after a freeze, one machine per frame (biggest group: " + biggestGroup + ")", biggestGroup == 1);
            int fewestTurns = Turns.Min(frames => frames.Count);
            Program.Check("every machine keeps its pace (fewest turns: " + fewestTurns + " of 24)", fewestTurns >= 23);

            ModRuntime.Paused = true;
            Play();
            ModRuntime.Paused = false;
            Program.Check("a paused machine does not run the game's scan", Turns.All(frames => frames.Count == 0));

            Program.Check("the window does not count as a turn", !CraftSchedule.InTurn && _turnsSeen);
            Searches();
        }

        private static void Play()
        {
            IEnumerator[] machines = new IEnumerator[Machines];
            float[] wakeUp = new float[Machines];
            for (int i = 0; i < Machines; i++)
            {
                Turns[i] = new List<int>();
                machines[i] = CraftSchedule.OnePerFrame(new MachineAutoCrafter(), GameLoop(i));
            }

            float now = 0f;
            for (Time.frameCount = 1; now < 120f; Time.frameCount++)
            {
                now += Time.frameCount == 1800 ? 1f : 1f / 60f;
                for (int i = 0; i < Machines; i++)
                {
                    if (now >= wakeUp[i] && machines[i].MoveNext())
                    {
                        wakeUp[i] = now + ((machines[i].Current as WaitForSeconds)?.Seconds ?? 0f);
                    }
                }
            }
        }

        /// <summary>Every machine searched when the save was loaded. From second 90, they all lack an ingredient.</summary>
        private static void Searches()
        {
            float[] lastSearch = Enumerable.Repeat(1f, Machines).ToArray();
            List<int> seconds = new List<int>();
            float shortestWait = float.MaxValue;
            for (int second = 1; second <= 300; second++)
            {
                for (int i = 0; i < Machines; i++)
                {
                    Time.time = second + i / 1000f;
                    if (second % 5 == i % 5 && CraftSchedule.MustSearch(lastSearch[i], second > 90))
                    {
                        shortestWait = Math.Min(shortestWait, Time.time - lastSearch[i]);
                        lastSearch[i] = Time.time;
                        seconds.Add(second);
                    }
                }
            }

            Program.Check("a machine searches at most once a minute (shortest wait: " + shortestWait + " s)", shortestWait >= 60f);
            Program.Check("a machine that lacks nothing never searches again", seconds.All(second => second > 90));
            Program.Check("a machine that lacks an ingredient searches again (" + seconds.Count + " searches)", lastSearch.All(time => time > 90f) && seconds.Count >= 3 * Machines);
            Program.Check("machines search one at a time", seconds.Distinct().Count() == seconds.Count);
        }

        /// <summary>The game's MachineAutoCrafter.TryToCraft: a start delay per machine, then a turn every 5 seconds.</summary>
        private static IEnumerator GameLoop(int machine)
        {
            yield return new WaitForSeconds((machine + 1) / 10f);
            while (true)
            {
                Turns[machine].Add(Time.frameCount);
                _turnsSeen = CraftSchedule.InTurn;
                yield return new WaitForSeconds(5f);
            }
        }
    }
}
