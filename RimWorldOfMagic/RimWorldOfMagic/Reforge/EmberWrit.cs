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
    // Effect primitive, not an active cast. Only a future authoritative native Reforge
    // projectile adapter may call OnNativeFireHit with its actual TakeDamage result.
    // Classic projectiles and generic Flame/Burn damage are deliberately not hooked.
    internal static class EmberWrit
    {
        private const string Node = "TM_ReforgeEmberWrit";
        private const int MaxMarks = 128;
        private static readonly ConditionalWeakTable<Pawn, State> States = new ConditionalWeakTable<Pawn, State>();
        // Unity damage dispatch is synchronous. Suppress every nested bonus event,
        // including another caster's mark, while our own synthetic damage is running.
        [ThreadStatic] private static int bonusDepth;
        private static int Now => Find.TickManager == null ? -1 : Find.TickManager.TicksGame;
        private static bool Living(Pawn pawn) => pawn != null && !pawn.Dead && !pawn.Destroyed && pawn.Spawned && pawn.Map != null;
        private static bool Target(Pawn caster, Pawn target) => Living(caster) && Living(target)
            && caster != target && caster.Map == target.Map && target.HostileTo(caster);

        internal static bool TryMark(Pawn caster, int rank, int doctrine, Pawn[] targets, int tick)
            => TryPrepare(caster, rank, doctrine, targets, tick, out var plan) && ApplyPrepared(plan);

        internal static bool TryPrepare(Pawn caster, int rank, int doctrine, Pawn[] targets, int tick, out Prepared plan)
        {
            plan = null;
            int duration = 600 + doctrine * 120;
            if (!Living(caster) || rank < 1 || rank > 3 || doctrine < 0 || doctrine > 3 || tick < 0 || tick != Now
                || tick > int.MaxValue - duration || targets == null || targets.Length == 0 || targets.Length > rank) return false;
            var unique = new HashSet<Pawn>();
            foreach (var target in targets)
            {
                if (!Target(caster, target) || target.Downed || !unique.Add(target) || caster.Position.DistanceToSquared(target.Position) > 26 * 26
                    || !GenSight.LineOfSight(caster.Position, target.Position, caster.Map, true)) return false;
                if (States.TryGetValue(target, out var state) && (state.Invalid || !state.Ready || tick < state.RecordedTick
                    || state.Marks.Count(m => m.Expiry > tick && m.Caster != null && !m.Caster.Dead && m.Caster != caster) >= MaxMarks)) return false;
            }
            plan = new Prepared(caster, rank, doctrine, targets, tick);
            return true;
        }

        internal static bool ApplyPrepared(Prepared plan) => plan != null && plan.Apply();

        // Retain exact references and state values. Preparation neither prunes nor allocates
        // target state; any intervening mark write invalidates the complete selection.
        internal sealed class Prepared
        {
            readonly Pawn caster;
            readonly Map map;
            readonly IntVec3 position;
            readonly Pawn[] targets;
            readonly IntVec3[] positions;
            readonly Snapshot[] snapshots;
            readonly int rank, doctrine, tick;
            readonly bool casterDowned;
            bool used;
            internal Prepared(Pawn caster, int rank, int doctrine, Pawn[] targets, int tick)
            {
                this.caster = caster; this.rank = rank; this.doctrine = doctrine; this.tick = tick;
                casterDowned = caster.Downed;
                map = caster.Map; position = caster.Position; this.targets = (Pawn[])targets.Clone();
                positions = this.targets.Select(t => t.Position).ToArray();
                snapshots = this.targets.Select(t => new Snapshot(t)).ToArray();
            }
            internal bool Apply()
            {
                if (used) return false;
                used = true; // Consume before revalidation or any dispatch; failures never replay.
                if (caster.Map != map || caster.Position != position || caster.Downed != casterDowned || tick != Now) return false;
                for (int i = 0; i < targets.Length; i++)
                    if (targets[i].Position != positions[i] || !snapshots[i].Matches(targets[i])) return false;
                if (!TryPrepare(caster, rank, doctrine, targets, tick, out _)) return false;
                foreach (var target in targets)
                {
                    var state = States.GetValue(target, _ => new State());
                    state.Marks.RemoveAll(m => m.Expiry <= tick || m.Caster == null || m.Caster.Dead || m.Caster == caster);
                    state.Marks.Add(new Mark { Caster = caster, Expiry = tick + 600 + doctrine * 120, Rank = rank });
                    state.RecordedTick = tick;
                }
                return true;
            }
        }
        private sealed class Snapshot
        {
            readonly State state;
            readonly int recorded;
            readonly Mark[] marks;
            readonly Pawn[] casters;
            readonly int[] ranks, expiries;
            internal Snapshot(Pawn target)
            {
                States.TryGetValue(target, out state);
                recorded = state?.RecordedTick ?? 0;
                marks = state?.Marks.ToArray() ?? new Mark[0];
                casters = marks.Select(m => m.Caster).ToArray(); ranks = marks.Select(m => m.Rank).ToArray(); expiries = marks.Select(m => m.Expiry).ToArray();
            }
            internal bool Matches(Pawn target)
            {
                States.TryGetValue(target, out var current);
                if (current != state) return false;
                if (state == null) return true;
                if (state.Invalid || !state.Ready || state.RecordedTick != recorded || state.Marks.Count != marks.Length) return false;
                for (int i = 0; i < marks.Length; i++)
                    if (state.Marks[i] != marks[i] || marks[i].Caster != casters[i] || marks[i].Rank != ranks[i] || marks[i].Expiry != expiries[i]) return false;
                return true;
            }
        }

        // Read-only: movement does not revoke a mark, but life, map, hostility,
        // absolute expiry and reference readiness do. Synthetic bonus recursion
        // cannot gain Controlled Burn on another owned native callback.
        internal static bool HasOwnActiveMark(Pawn caster, Pawn target, int tick)
        {
            return bonusDepth == 0 && tick >= 0 && tick == Now && Target(caster, target)
                && FireMageGameplay.EffectOwnerCurrent(caster, PawnCareerRepository.TryGet(caster))
                && States.TryGetValue(target, out var state) && !state.Invalid && state.Ready && tick >= state.RecordedTick
                && state.Marks.Exists(m => m.Caster == caster && m.Expiry > tick);
        }

        internal static bool OnNativeFireHit(Pawn caster, Pawn target, DamageWorker.DamageResult actualResult, int tick)
            => OnNativeFireHitWithOrigin(caster,target,actualResult,tick,null);
        internal static bool OnNativeFireHitWithOrigin(Pawn caster, Pawn target, DamageWorker.DamageResult actualResult, int tick,string originatingPacketId)
        {
            if (bonusDepth != 0 || actualResult == null || !(actualResult.totalDamageDealt > 0) || float.IsInfinity(actualResult.totalDamageDealt)
                || !HasOwnActiveMark(caster, target, tick)) return false;
            var state = States.GetValue(target, _ => new State());
            // No range/LoS recheck: a valid projectile impact may follow movement after marking.
            state.Marks.RemoveAll(m => m.Expiry <= tick || m.Caster == null || m.Caster.Dead);
            var mark = state.Marks.Find(m => m.Caster == caster);
            if (mark == null) return false;
            var damage = DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeEmberWritBurn");
            if (damage == null || damage.workerClass != typeof(DamageWorker_AddInjury)) return false;
            state.Marks.Remove(mark); // Never retry if another mod throws after damage starts.
            state.RecordedTick = tick;
            bonusDepth++;
            try
            {
                using(var combat=FireMageCombat.Capture(caster,target,"Writ",originatingPacketId,0))
                {
                    var result=target.TakeDamage(new DamageInfo(damage, 4 + 4 * mark.Rank, 0, -1, caster));
                    combat?.Complete(result);
                }
            }
            finally { bonusDepth--; }
            return true;
        }

        internal static string Diagnostic(Pawn target) => target != null && States.TryGetValue(target, out var state) && state.Invalid ? "InvalidEmberWritState" : null;
        internal static void Expose(Pawn target)
        {
            State state = null;
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                States.Remove(target);
                var nodes = Scribe.loader.curXmlParent.SelectNodes(Node);
                if (nodes.Count == 0) return;
                // Do not feed malformed scalars to Scribe (which defaults/logs). Invalid
                // envelopes remain disabled across saves; references are not read here.
                try
                {
                    if (nodes.Count != 1) throw new FormatException();
                    Validate(nodes[0]);
                    Scribe_Deep.Look(ref state, Node);
                }
                catch (FormatException) { state = new State { Invalid = true }; }
                States.Add(target, state);
            }
            else if (Scribe.mode == LoadSaveMode.Saving && States.TryGetValue(target, out state))
            {
                int tick = Now;
                if (!state.Ready || tick < 0 || tick < state.RecordedTick) state.Invalid = true;
                state.Marks.RemoveAll(m => m.Caster == null || m.Caster.Dead || m.Expiry <= tick);
                if (state.Invalid) state.Marks.Clear();
                if (!state.Invalid && state.Marks.Count == 0) return;
                state.RecordedTick = Math.Max(0, tick);
                Scribe_Deep.Look(ref state, Node);
            }
            // Deep IExposable objects are called independently during crossref and
            // PostLoadInit. Calling them again here would consume references twice.
        }
        private static int Read(XmlNode node, string name)
        {
            var fields = node.SelectNodes(name);
            if (fields.Count != 1 || fields[0].Attributes?["IsNull"] != null || fields[0].ChildNodes.Count != 1
                || fields[0].FirstChild.NodeType != XmlNodeType.Text || !int.TryParse(fields[0].InnerText, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out int value)) throw new FormatException();
            return value;
        }
        private static void Validate(XmlNode node)
        {
            if (node.Attributes?["IsNull"] != null || Read(node, "schema") != 1 || Read(node, "invalid") != 0) throw new FormatException();
            int tick = Read(node, "savedTick");
            if (tick < 0 || node.SelectNodes("marks").Count != 1 || node["marks"].Attributes?["IsNull"] != null
                || node["marks"].ChildNodes.Count > MaxMarks) throw new FormatException();
            var sources = new HashSet<string>(StringComparer.Ordinal);
            foreach (XmlNode item in node["marks"].ChildNodes)
            {
                if (item.Name != "li" || item.Attributes?["IsNull"] != null) throw new FormatException();
                int rank = Read(item, "rank"), expiry = Read(item, "expiry");
                var refs = item.SelectNodes("caster");
                if (rank < 1 || rank > 3 || expiry <= tick || (long)expiry > (long)tick + 960 || refs.Count != 1
                    || refs[0].Attributes?["IsNull"] != null || refs[0].ChildNodes.Count != 1 || refs[0].FirstChild.NodeType != XmlNodeType.Text
                    || string.IsNullOrWhiteSpace(refs[0].InnerText) || refs[0].InnerText == "null" || !sources.Add(refs[0].InnerText)) throw new FormatException();
            }
        }
        private sealed class State : IExposable
        {
            internal bool Invalid;
            internal bool Ready = true;
            internal int RecordedTick;
            internal List<Mark> Marks = new List<Mark>();
            public void ExposeData()
            {
                int schema = 1, invalid = Invalid ? 1 : 0;
                Scribe_Values.Look(ref schema, "schema", 0, true);
                Scribe_Values.Look(ref invalid, "invalid", 0, true);
                Scribe_Values.Look(ref RecordedTick, "savedTick", 0, true);
                Scribe_Collections.Look(ref Marks, "marks", LookMode.Deep);
                if (Scribe.mode == LoadSaveMode.LoadingVars) Ready = false;
                if (Scribe.mode == LoadSaveMode.PostLoadInit)
                {
                    Ready = true;
                    // References are now resolved; null here is unresolved provenance,
                    // not the expected temporary null during LoadingVars.
                    Invalid = invalid != 0 || Now < RecordedTick || Marks == null || Marks.Any(m => m == null || m.Caster == null)
                        || Marks.Select(m => m.Caster).Distinct().Count() != Marks.Count;
                    if (Invalid) Marks = new List<Mark>();
                }
            }
        }
        private sealed class Mark : IExposable
        {
            internal Pawn Caster;
            internal int Expiry;
            internal int Rank;
            public void ExposeData()
            {
                Scribe_References.Look(ref Caster, "caster");
                Scribe_Values.Look(ref Expiry, "expiry", 0, true);
                Scribe_Values.Look(ref Rank, "rank", 0, true);
            }
        }
    }
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExposeData))]
    internal static class EmberWritPawnSavePatch
    {
        private static void Postfix(Pawn __instance) => EmberWrit.Expose(__instance);
    }
}
#endif
