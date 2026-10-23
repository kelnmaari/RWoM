#if RW17
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TorannMagic.Reforge
{
    // Trusted effect primitive only: no cast registration, resource accounting, or trial credit.
    internal static class FirebreakProtection
    {
        private const string Node = "TM_ReforgeFirebreak";
        private const int MaxCells = 65536;
        private sealed class State
        {
            internal bool Invalid;
            internal bool Applying;
            internal int RecordedTick;
            internal readonly Dictionary<IntVec3, int> Cells = new Dictionary<IntVec3, int>();
        }
        private static readonly ConditionalWeakTable<Map, State> States = new ConditionalWeakTable<Map, State>();
        internal static int Now => Find.TickManager == null ? -1 : Find.TickManager.TicksGame;
        internal static bool IsProtected(Map map, IntVec3 cell, int tick)
        {
            if(CrownCast.IsProtected(map,cell,tick))return true;
            if (map == null || tick < 0 || !cell.InBounds(map) || !States.TryGetValue(map, out var state) || state.Invalid) return false;
            if (tick < state.RecordedTick) { state.Invalid = true; state.Cells.Clear(); return false; }
            if (!state.Cells.TryGetValue(cell, out int expiry)) return false;
            if (tick < expiry) return true;
            state.Cells.Remove(cell);
            return false;
        }
        private static void Prune(State state, int tick)
        {
            foreach (var cell in state.Cells.Where(p => p.Value <= tick).Select(p => p.Key).ToArray()) state.Cells.Remove(cell);
        }
        internal sealed class PreparedFirebreak
        {
            internal readonly Pawn Caster;
            internal readonly Map Map;
            internal readonly IntVec3 Position;
            private readonly IntVec3[] cells;
            internal IntVec3[] CopyCells() => (IntVec3[])cells.Clone();
            internal readonly int Tick, Duration;
            private bool used;
            internal bool TryConsume() { if (used) return false; used = true; return true; }
            private PreparedFirebreak(Pawn caster, IntVec3[] cells, int tick, int duration)
            { Caster = caster; Map = caster.Map; Position = caster.Position; this.cells = cells; Tick = tick; Duration = duration; }
            internal static bool Prepare(Pawn caster, int rank, int doctrine, IntVec3[] cells, int tick, out PreparedFirebreak plan)
            {
                plan = null;
                if (!Validate(caster, rank, doctrine, cells, tick, out int duration)) return false;
                plan = new PreparedFirebreak(caster, (IntVec3[])cells.Clone(), tick, duration);
                return true;
            }
        }
        internal static bool TryPrepare(Pawn caster, int rank, int doctrine, IntVec3[] cells, int tick, out PreparedFirebreak plan)
            => PreparedFirebreak.Prepare(caster, rank, doctrine, cells, tick, out plan);
        internal static bool TryApply(Pawn caster, int rank, int doctrine, IntVec3[] cells, int tick)
            => TryPrepare(caster, rank, doctrine, cells, tick, out var plan) && ApplyPrepared(plan);
        private static bool Validate(Pawn caster, int rank, int doctrine, IntVec3[] cells, int tick, out int duration)
        {
            duration = 180 + rank * 180 + doctrine * 120;
            if (caster == null || caster.Dead || caster.Downed || !caster.Spawned || caster.Map == null || rank < 1 || rank > 3 || doctrine < 0 || doctrine > 3
                || tick < 0 || tick != Now || cells == null || cells.Length == 0 || cells.Length > rank * 2 + 1) return false;
            if (tick > int.MaxValue - duration) return false;
            Map map = caster.Map;
            if (States.TryGetValue(map, out var state) && (state.Invalid || state.Applying)) return false;
            if (state != null && tick < state.RecordedTick) return false;
            var unique = new HashSet<IntVec3>();
            foreach (var cell in cells)
                if (cell.y != 0 || !cell.InBounds(map) || !unique.Add(cell) || caster.Position.DistanceToSquared(cell) > 24 * 24
                    || !GenSight.LineOfSight(caster.Position, cell, map, true)) return false;
            var visited = new HashSet<IntVec3> { cells[0] };
            var pending = new Queue<IntVec3>(); pending.Enqueue(cells[0]);
            while (pending.Count > 0)
            {
                var cell = pending.Dequeue();
                foreach (var direction in GenAdj.CardinalDirections)
                {
                    var next = cell + direction;
                    if (unique.Contains(next) && visited.Add(next)) pending.Enqueue(next);
                }
            }
            if (visited.Count != cells.Length) return false;
            return state == null || state.Cells.Count(p => p.Value > tick && !unique.Contains(p.Key)) + unique.Count <= MaxCells;
        }
        internal static bool ApplyPrepared(PreparedFirebreak plan)
        {
            if (plan == null || !plan.TryConsume()) return false; // Before native callbacks/re-entry.
            Pawn caster = plan.Caster; Map map = plan.Map; int tick = plan.Tick, duration = plan.Duration;
            if (tick != Now || caster.Dead || caster.Downed || !caster.Spawned || caster.Map != map || caster.Position != plan.Position) return false;
            if (States.TryGetValue(map, out var state) && (state.Invalid || state.Applying || tick < state.RecordedTick)) return false;
            var cells = plan.CopyCells();
            var unique = new HashSet<IntVec3>(cells);
            if (state != null && state.Cells.Count(p => p.Value > tick && !unique.Contains(p.Key)) + unique.Count > MaxCells) return false;
            state = state ?? new State();
            // CompAttachBase moves fire positions only on CompTick. Inspect attachments as
            // well as the grid, and use the current parent's position for attached fires.
            // Snapshot before
            // Destroy, which deregisters the fire and detaches it through AttachableThing.
            // Native/mod Destroy callbacks may throw after earlier fires were removed; this is
            // not a world transaction. No new zone is committed if any teardown throws.
            var fires = SnapshotFires(map,cells);
            // Own this map dispatch before native callbacks. A callback cannot install an
            // orphan replacement state or exceed capacity with another synchronous cast.
            if (!States.TryGetValue(map, out _)) States.Add(map, state);
            state.Applying = true;
            try
            {
                foreach (var fire in fires.OrderBy(f => f.thingIDNumber)) fire.Destroy(DestroyMode.Vanish);
                if (state.Invalid || tick != Now || tick < state.RecordedTick) return false;
                Prune(state, tick);
                foreach (var cell in cells)
                {
                    state.Cells.TryGetValue(cell, out int old);
                    state.Cells[cell] = Math.Max(old, tick + duration);
                }
                state.RecordedTick = tick;
                return true;
            }
            finally { state.Applying = false; }
        }
        static HashSet<Fire> SnapshotFires(Map map,IntVec3[] cells)
        {
            var unique=new HashSet<IntVec3>(cells);var fires=new HashSet<Fire>();
            foreach(var cell in cells)
                foreach(var thing in cell.GetThingList(map))
                {
                    if(thing is Fire fire && (fire.parent==null || fire.parent.Spawned && fire.parent.Map==map && unique.Contains(fire.parent.Position)))fires.Add(fire);
                    var attachments=thing.TryGetComp<CompAttachBase>()?.attachments;
                    if(thing.Spawned && thing.Map==map && unique.Contains(thing.Position) && attachments!=null)
                        foreach(var attachment in attachments)if(attachment is Fire attached && !attached.Destroyed)fires.Add(attached);
                }
            return fires;
        }
        internal static void ClearFires(Map map,IntVec3[] cells)
            =>ClearFires(map,cells,null);
        internal static void ClearFires(Map map,IntVec3[] cells,Func<bool> authorized)
        {foreach(var fire in SnapshotFires(map,cells).OrderBy(f=>f.thingIDNumber)){if(authorized!=null && !authorized())break;fire.Destroy(DestroyMode.Vanish);}}
        internal static string Diagnostic(Map map) => map != null && States.TryGetValue(map, out var state) && state.Invalid ? "InvalidFirebreakState" : null;

        // Postfix: Map.ExposeData has loaded mapInfo (including Size) before cell validation.
        // Parse this bounded, reference-free envelope before Scribe conversion so malformed
        // values cannot silently acquire defaults or emit one diagnostic per ignition attempt.
        internal static void Expose(Map map)
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                States.Remove(map);
                var nodes = Scribe.loader.curXmlParent.SelectNodes(Node);
                if (nodes.Count == 0) return;
                var state = new State(); States.Add(map, state);
                try
                {
                    if (nodes.Count != 1) throw new FormatException();
                    XmlNode node = nodes[0];
                    if (node.Attributes?["IsNull"] != null || Read(node, "schema") != 1 || Read(node, "invalid") != 0) throw new FormatException();
                    int savedTick = Read(node, "savedTick");
                    if (savedTick < 0 || node.SelectNodes("entries").Count != 1 || node["entries"].Attributes?["IsNull"] != null) throw new FormatException();
                    state.RecordedTick = savedTick;
                    var entries = node["entries"].ChildNodes;
                    if (entries.Count > MaxCells) throw new FormatException();
                    foreach (XmlNode entry in entries)
                    {
                        if (entry.Name != "li" || entry.Attributes?["IsNull"] != null) throw new FormatException();
                        var cell = new IntVec3(Read(entry, "x"), 0, Read(entry, "z"));
                        int expiry = Read(entry, "expiry");
                        if (!cell.InBounds(map) || expiry <= savedTick || (long)expiry > (long)savedTick + 1080 || state.Cells.ContainsKey(cell)) throw new FormatException();
                        state.Cells.Add(cell, expiry);
                    }
                }
                catch (FormatException) { state.Cells.Clear(); state.Invalid = true; }
            }
            else if (Scribe.mode == LoadSaveMode.Saving && States.TryGetValue(map, out var state))
            {
                int tick = Now;
                if (tick < 0 || tick < state.RecordedTick) { state.Cells.Clear(); state.Invalid = true; }
                Prune(state, tick);
                if (!state.Invalid && state.Cells.Count == 0) return;
                Scribe.EnterNode(Node);
                try
                {
                    int schema = 1, invalid = state.Invalid ? 1 : 0;
                    Scribe_Values.Look(ref schema, "schema", 0, true); Scribe_Values.Look(ref invalid, "invalid", 0, true); Scribe_Values.Look(ref tick, "savedTick", 0, true);
                    Scribe.EnterNode("entries");
                    try
                    {
                        foreach (var pair in state.Cells.OrderBy(p => p.Key.x).ThenBy(p => p.Key.z))
                        {
                            Scribe.EnterNode("li");
                            try { int x = pair.Key.x, z = pair.Key.z, expiry = pair.Value; Scribe_Values.Look(ref x, "x", 0, true); Scribe_Values.Look(ref z, "z", 0, true); Scribe_Values.Look(ref expiry, "expiry", 0, true); }
                            finally { Scribe.ExitNode(); }
                        }
                    }
                    finally { Scribe.ExitNode(); }
                }
                finally { Scribe.ExitNode(); }
            }
        }
        private static int Read(XmlNode node, string name)
        {
            var fields = node.SelectNodes(name);
            if (fields.Count != 1 || fields[0].Attributes?["IsNull"] != null || fields[0].ChildNodes.Count != 1 || fields[0].FirstChild.NodeType != XmlNodeType.Text
                || !int.TryParse(fields[0].InnerText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) throw new FormatException();
            return value;
        }
    }
    [HarmonyPatch(typeof(Map), nameof(Map.ExposeData))]
    internal static class FirebreakMapSavePatch { private static void Postfix(Map __instance) => FirebreakProtection.Expose(__instance); }
    [HarmonyPatch(typeof(FireUtility), nameof(FireUtility.TryStartFireIn), new[] { typeof(IntVec3), typeof(Map), typeof(float), typeof(Thing), typeof(SimpleCurve) })]
    internal static class FirebreakStartFirePatch
    {
        private static bool Prefix(IntVec3 c, Map map, ref bool __result)
        {
            if (!FirebreakProtection.IsProtected(map, c, FirebreakProtection.Now)) return true;
            __result = false; return false;
        }
    }
    [HarmonyPatch(typeof(FireUtility), nameof(FireUtility.TryAttachFire), new[] { typeof(Thing), typeof(float), typeof(Thing) })]
    internal static class FirebreakAttachFirePatch
    {
        private static bool Prefix(Thing t) => t == null || !t.Spawned || !FirebreakProtection.IsProtected(t.Map, t.Position, FirebreakProtection.Now);
    }
}
#endif
