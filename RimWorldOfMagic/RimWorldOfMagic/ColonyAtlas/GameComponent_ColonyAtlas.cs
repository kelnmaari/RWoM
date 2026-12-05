using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.ColonyAtlas
{
    public sealed class GameComponent_ColonyAtlas : GameComponent
    {
        private const string DevelopmentNotesDefName = "TM_DevelopmentNotes";

        private HashSet<string> unlockedNodes = new HashSet<string>(StringComparer.Ordinal);
        private int totalNotesSpent;
        private readonly float[] cachedTotals = new float[(int)AtlasStatType.Count];
        private bool cacheDirty = true;

        public GameComponent_ColonyAtlas(Game game)
        {
            unlockedNodes.Add(ColonyAtlasGraph.OriginId);
        }

        public static GameComponent_ColonyAtlas Current => Verse.Current.Game?.GetComponent<GameComponent_ColonyAtlas>();

        public int UnlockedCount => Math.Max(0, unlockedNodes.Count - 1); // exclude Origin
        public int TotalUnlockableNodes => ColonyAtlasGraph.AllNodes.Count - 1;
        public int TotalNotesSpent => totalNotesSpent;

        public bool IsUnlocked(string nodeId)
            => !string.IsNullOrEmpty(nodeId) && (nodeId == ColonyAtlasGraph.OriginId || unlockedNodes.Contains(nodeId));

        public bool IsAvailable(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || IsUnlocked(nodeId)) return false;
            var node = ColonyAtlasGraph.Get(nodeId);
            if (node == null) return false;
            for (int i = 0; i < node.Neighbors.Count; i++)
                if (IsUnlocked(node.Neighbors[i]))
                    return true;
            return false;
        }

        public float GetBonus(AtlasStatType stat)
        {
            if (cacheDirty) RebuildCache();
            int idx = (int)stat;
            return idx >= 0 && idx < cachedTotals.Length ? cachedTotals[idx] : 0f;
        }

        public void RebuildCache()
        {
            Array.Clear(cachedTotals, 0, cachedTotals.Length);
            foreach (string id in unlockedNodes)
            {
                var node = ColonyAtlasGraph.Get(id);
                if (node == null) continue;
                for (int i = 0; i < node.Modifiers.Count; i++)
                {
                    var mod = node.Modifiers[i];
                    int idx = (int)mod.Stat;
                    if (idx >= 0 && idx < cachedTotals.Length)
                        cachedTotals[idx] += mod.Value;
                }
            }
            cacheDirty = false;
        }

        public int CountAvailableNotes()
        {
            var noteDef = DefDatabase<ThingDef>.GetNamedSilentFail(DevelopmentNotesDefName);
            if (noteDef == null || Find.Maps == null) return 0;
            int total = 0;
            var maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                var map = maps[m];
                if (map == null || !map.IsPlayerHome) continue;
                var things = map.listerThings.ThingsOfDef(noteDef);
                for (int i = 0; i < things.Count; i++)
                {
                    var t = things[i];
                    if (t != null && !t.Destroyed && t.Spawned && !t.IsForbidden(Faction.OfPlayer))
                        total += t.stackCount;
                }
            }
            return total;
        }

        private bool TryConsumeNotes(int amount)
        {
            if (amount <= 0) return true;
            if (CountAvailableNotes() < amount) return false;

            var noteDef = DefDatabase<ThingDef>.GetNamedSilentFail(DevelopmentNotesDefName);
            if (noteDef == null) return false;

            int remaining = amount;
            var maps = Find.Maps;
            for (int m = 0; m < maps.Count && remaining > 0; m++)
            {
                var map = maps[m];
                if (map == null || !map.IsPlayerHome) continue;
                var things = new List<Thing>(map.listerThings.ThingsOfDef(noteDef));
                for (int i = 0; i < things.Count && remaining > 0; i++)
                {
                    var t = things[i];
                    if (t == null || t.Destroyed || !t.Spawned || t.IsForbidden(Faction.OfPlayer)) continue;
                    int take = Math.Min(t.stackCount, remaining);
                    if (take >= t.stackCount)
                        t.Destroy(DestroyMode.Vanish);
                    else
                        t.SplitOff(take).Destroy(DestroyMode.Vanish);
                    remaining -= take;
                }
            }
            return remaining == 0;
        }

        public bool TryUnlock(string nodeId, bool freeGodMode = false)
        {
            var node = ColonyAtlasGraph.Get(nodeId);
            if (node == null || IsUnlocked(nodeId) || !IsAvailable(nodeId)) return false;

            if (!freeGodMode)
            {
                if (!TryConsumeNotes(node.Cost)) return false;
                totalNotesSpent += node.Cost;
            }

            unlockedNodes.Add(nodeId);
            cacheDirty = true;
            return true;
        }

        public bool CanRefundNode(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || nodeId == ColonyAtlasGraph.OriginId || !unlockedNodes.Contains(nodeId))
                return false;

            // BFS from Origin without nodeId to ensure remaining unlocked nodes stay connected
            var visited = new HashSet<string>(StringComparer.Ordinal) { ColonyAtlasGraph.OriginId };
            var queue = new Queue<string>();
            queue.Enqueue(ColonyAtlasGraph.OriginId);
            while (queue.Count > 0)
            {
                var cur = ColonyAtlasGraph.Get(queue.Dequeue());
                if (cur == null) continue;
                for (int i = 0; i < cur.Neighbors.Count; i++)
                {
                    string nId = cur.Neighbors[i];
                    if (nId == nodeId || visited.Contains(nId) || !unlockedNodes.Contains(nId)) continue;
                    visited.Add(nId);
                    queue.Enqueue(nId);
                }
            }
            return visited.Count == unlockedNodes.Count - 1;
        }

        public bool TryRefundNode(string nodeId)
        {
            if (!CanRefundNode(nodeId)) return false;
            var node = ColonyAtlasGraph.Get(nodeId);
            if (node == null) return false;

            unlockedNodes.Remove(nodeId);
            int refund = Math.Min(node.Cost, totalNotesSpent);
            totalNotesSpent = Math.Max(0, totalNotesSpent - refund);
            SpawnRefundNotes(refund);
            cacheDirty = true;
            return true;
        }

        public int ResetAll()
        {
            int refund = totalNotesSpent;
            unlockedNodes.Clear();
            unlockedNodes.Add(ColonyAtlasGraph.OriginId);
            totalNotesSpent = 0;
            if (refund > 0) SpawnRefundNotes(refund);
            cacheDirty = true;
            return refund;
        }

        private void SpawnRefundNotes(int count)
        {
            if (count <= 0) return;
            var noteDef = DefDatabase<ThingDef>.GetNamedSilentFail(DevelopmentNotesDefName);
            if (noteDef == null) return;
            Map map = Find.CurrentMap;
            if (map == null || !map.IsPlayerHome)
                map = Find.Maps?.Find(m => m != null && m.IsPlayerHome);
            if (map == null) return;

            IntVec3 spot = DropCellFinder.TradeDropSpot(map);
            int remaining = count;
            while (remaining > 0)
            {
                int stack = Math.Min(remaining, noteDef.stackLimit);
                Thing note = ThingMaker.MakeThing(noteDef);
                note.stackCount = stack;
                GenPlace.TryPlaceThing(note, spot, map, ThingPlaceMode.Near);
                remaining -= stack;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref unlockedNodes, "TM_atlasUnlockedNodes", LookMode.Value);
            Scribe_Values.Look(ref totalNotesSpent, "TM_atlasTotalNotesSpent", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (unlockedNodes == null)
                    unlockedNodes = new HashSet<string>(StringComparer.Ordinal);
                unlockedNodes.Add(ColonyAtlasGraph.OriginId);
                cacheDirty = true;
            }
        }
    }
}
