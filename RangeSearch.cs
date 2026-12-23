using System;
using System.Collections.Generic;
using HarmonyLib;
using SpaceCraft;
using UnityEngine;

namespace AutoCrafterLimits
{
    /// <summary>
    /// What the game's search found around an Auto-Crafter. In a large range that search is slow, because it goes through every collider.
    /// The next turns replay this list through the game's own GetInRange, and new objects are added when the game creates them.
    /// </summary>
    internal sealed class RangeSearch
    {
        private readonly struct Found
        {
            internal readonly GameObject Object;
            internal readonly Group Group;
            internal readonly WorldObject WorldObject;
            private readonly Vector3 _position;

            internal Found(GameObject gameObject, Group group, WorldObject worldObject)
            {
                Object = gameObject;
                Group = group;
                WorldObject = worldObject;
                _position = gameObject.transform.position;
            }

            /// <summary>The planet is 0 for what went into an inventory, like a parked drone whose game object stays. An item can also roll away.</summary>
            internal bool IsUsable(RangeSearch search)
            {
                Vector3 position = Object.transform.position;
                return WorldObject.GetPlanetHash() == search._planet && (position == _position || Vector3.Distance(position, search._center) < search._range);
            }
        }

        private static readonly HashSet<WorldObject> GameItems = (HashSet<WorldObject>)AccessTools.Field(typeof(MachineAutoCrafter), "_worldObjectsInRange").GetValue(null);
        private static readonly List<ValueTuple<GameObject, Group>> GameListing = (List<ValueTuple<GameObject, Group>>)AccessTools.Field(typeof(MachineAutoCrafter), "_gosInRangeForListing").GetValue(null);
        private static readonly Action<MachineAutoCrafter, GameObject, Group> GetInRange = AccessTools.MethodDelegate<Action<MachineAutoCrafter, GameObject, Group>>(AccessTools.Method(typeof(MachineAutoCrafter), "GetInRange"));

        private static RangeSearch _running;

        private readonly List<Found> _found = new List<Found>();
        private readonly Vector3 _center;
        private readonly float _range;
        private readonly int _planet;

        internal readonly float StartTime = Time.time;
        internal bool LacksIngredient;
        internal float CountTime;
        internal Dictionary<string, int> Counts;

        private RangeSearch(MachineAutoCrafter crafter, WorldObject machine)
        {
            _center = (crafter.objectRangeReferencePosition != null ? crafter.objectRangeReferencePosition : crafter.gameObject).transform.position;
            _range = crafter.range;
            _planet = machine.GetPlanetHash();
        }

        internal static void Begin(MachineAutoCrafter crafter, WorldObject machine)
        {
            _running = new RangeSearch(crafter, machine);
        }

        internal static RangeSearch End()
        {
            RangeSearch search = _running;
            _running = null;
            return search;
        }

        internal static void AddFromGame(GameObject gameObject, Group group)
        {
            if (_running == null || !CanHoldItems(group))
            {
                return;
            }

            WorldObject worldObject = gameObject.GetComponentInChildren<WorldObjectAssociated>(true)?.GetWorldObject();
            if (worldObject != null)
            {
                _running._found.Add(new Found(gameObject, group, worldObject));
            }
        }

        /// <summary>Adds what the game has just created. False when only the game's search can tell: the center of a building is out of range, not all of it.</summary>
        internal bool TryAdd(GameObject gameObject, WorldObject worldObject)
        {
            Group group = worldObject.GetGroup();
            if (!CanHoldItems(group))
            {
                return true;
            }

            if (Vector3.Distance(worldObject.GetPosition(), _center) < _range)
            {
                Add(new Found(gameObject, group, worldObject));
                return true;
            }

            return group is GroupItem || !gameObject.activeInHierarchy
                || !Array.Exists(gameObject.GetComponentsInChildren<Collider>(), part => part.bounds.SqrDistance(_center) < _range * _range);
        }

        /// <summary>Fills the game's lists as its search does.</summary>
        internal void Replay(MachineAutoCrafter crafter)
        {
            GameItems.Clear();
            GameListing.Clear();
            RemoveDestroyed();
            foreach (Found found in _found)
            {
                if (found.IsUsable(this))
                {
                    GetInRange(crafter, found.Object, found.Group);
                }
            }
        }

        internal IEnumerable<WorldObject> GetContainers()
        {
            RemoveDestroyed();
            foreach (Found found in _found)
            {
                if (!(found.Group is GroupItem) && found.IsUsable(this))
                {
                    yield return found.WorldObject;
                }
            }
        }

        private void Add(Found found)
        {
            if (_found.Count == _found.Capacity)
            {
                RemoveDestroyed(); // a machine without power never replays its list, which would grow with every harvest
            }

            _found.Add(found);
        }

        private void RemoveDestroyed()
        {
            _found.RemoveAll(found => found.Object == null);
        }

        private static bool CanHoldItems(Group group)
        {
            return group is GroupItem || group.GetLogisticInterplanetaryType() != DataConfig.LogisticInterplanetaryType.Disabled;
        }
    }
}
