#if RW17
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Verse;

namespace TorannMagic.Reforge
{
    /// <summary>Immutable input/view. One integer unit is the adapter's smallest fixed-point quantum;
    /// maximum and total must use that same precision. Percentages round upward to a whole quantum.</summary>
    public sealed class ResourcePoolSnapshot
    {
        public string Id { get; }
        public long Maximum { get; }
        public long Total { get; }
        public long Held { get; }
        public long Available => Total - Held;
        public ResourcePoolSnapshot(string id, long maximum, long total) : this(id, maximum, total, 0) { }
        internal ResourcePoolSnapshot(string id, long maximum, long total, long held)
        { Id = id; Maximum = maximum; Total = total; Held = held; }
    }

    /// <summary>
    /// Lineage-owned domain resource account, confined to the authoritative simulation thread.
    /// This does not read or replace native needs. Native adapters must establish one coherent owner
    /// for ALL spending/gain paths, and must not mirror independently mutable mana alongside this bank.
    /// In particular, native overcharge above maximum is unsupported and rejected, never truncated.
    /// No eligibility, capacity changes, discrete items, effects, or crash-safe world-effect dispatch here.
    /// </summary>
    public sealed class UltimateReservationAccount : IExposable
    {
        int schema = 1;
        bool invalid = true;
        string lineage;
        List<PoolBalance> pools;
        // 0 fresh, 1 preparing, 2 committed, 3 cancelled. Settled identities/costs remain recorded.
        int state;
        long sequence, lastTick, startTick, readyTick, cooldownUntil;
        string family, ability;
        public bool IsValid => !invalid && Valid();
        public string LineageId => lineage;
        public string FamilyId => family;
        public string AbilityId => ability;
        public long LastAcceptedSequence => sequence;
        public long CooldownUntil => cooldownUntil;
        public bool IsPreparing => IsValid && state == 1;
        public ReadOnlyCollection<ResourcePoolSnapshot> Pools => Array.AsReadOnly(
            pools == null ? new ResourcePoolSnapshot[0] : pools.Where(p => p != null)
                .Select(p => new ResourcePoolSnapshot(p.id, p.maximum, p.total, p.held)).ToArray());

        /// <summary>Scribe only. Remains unusable unless a complete valid save is loaded.</summary>
        public UltimateReservationAccount() { }
        public UltimateReservationAccount(string lineageId, IEnumerable<ResourcePoolSnapshot> snapshots)
        {
            lineage = lineageId;
            var inputs = snapshots?.ToArray();
            if (inputs == null || inputs.Any(p => p == null)) throw new ArgumentException("Explicit pool snapshots required.");
            pools = inputs.Select(p => new PoolBalance { id=p.Id, maximum=p.Maximum, total=p.Total }).ToList();
            invalid = false;
            if (!IsValid) throw new ArgumentException("Unique explicit pools (one or two), lineage, and bounded nonnegative balances required.");
        }
        static bool Identity(string value) => !string.IsNullOrWhiteSpace(value);
        // Quotient/remainder form avoids multiplying a full long balance.
        static long Percent(long value, int percent) => value / 100 * percent + (value % 100 * percent + 99) / 100;
        static long Fee(long value) => value / 10 + (value % 10 == 0 ? 0 : 1);
        bool Time(string owner, long tick) => IsValid && owner == lineage && tick >= 0 && tick >= lastTick;

        public bool Begin(string owner, long attemptSequence, string familyId, string abilityId, long tick)
        {
            if (!Time(owner,tick) || state == 1 || sequence == long.MaxValue || attemptSequence != sequence + 1
                || !Identity(familyId) || !Identity(abilityId) || tick < cooldownUntil || tick > long.MaxValue - 120300) return false;
            int percent = pools.Count == 1 ? 60 : 40;
            if (pools.Any(p => p.total < Percent(p.maximum,percent))) return false;
            foreach (var p in pools) p.held = p.cost = Percent(p.maximum,percent);
            sequence = attemptSequence; family = familyId; ability = abilityId;
            state = 1; lastTick = startTick = tick; readyTick = tick + 300;
            return true;
        }
        /// <summary>True signals this transition's success to a future effect adapter, only once.
        /// Persistence of this bank alone cannot guarantee exactly-once external effects across crashes.</summary>
        public bool Commit(string owner, long attemptSequence, long tick)
        {
            if (!Time(owner,tick) || state != 1 || attemptSequence != sequence || tick < readyTick || tick > long.MaxValue - 120000) return false;
            foreach (var p in pools) { p.total -= p.cost; p.held = 0; }
            state = 2; lastTick = tick; cooldownUntil = tick + 120000;
            return true;
        }
        /// <summary>True means cancellation accepted, never an effect signal.</summary>
        public bool Cancel(string owner, long attemptSequence, long tick)
        {
            if (!Time(owner,tick) || state != 1 || attemptSequence != sequence || tick > long.MaxValue - 6000) return false;
            foreach (var p in pools) { p.total -= Fee(p.cost); p.held = 0; }
            state = 3; lastTick = tick; cooldownUntil = tick + 6000;
            return true;
        }
        public bool Spend(string owner, string poolId, long units, long tick)
        {
            if (!Time(owner,tick) || units < 0 || (state == 1 && tick > long.MaxValue - 6000)) return false;
            var p = pools.Find(v => v.id == poolId);
            if (p == null || units > p.total - p.held) return false;
            p.total -= units; lastTick = tick; return true;
        }
        /// <summary>Returns accepted gain, capped against total (which includes held resources).</summary>
        public long Gain(string owner, string poolId, long units, long tick)
        {
            if (!Time(owner,tick) || units < 0 || (state == 1 && tick > long.MaxValue - 6000)) return 0;
            var p = pools.Find(v => v.id == poolId);
            if (p == null) return 0;
            long accepted = Math.Min(units,p.maximum - p.total);
            p.total += accepted; lastTick = tick; return accepted;
        }
        bool Valid()
        {
            if (schema != 1 || !Identity(lineage) || pools == null || pools.Count < 1 || pools.Count > 2
                || pools.Any(p => p == null || p.invalid || !Identity(p.id) || p.maximum <= 0 || p.total < 0 || p.total > p.maximum || p.held < 0 || p.held > p.total)
                || pools.Select(p => p.id).Distinct(StringComparer.Ordinal).Count() != pools.Count
                || state < 0 || state > 3 || sequence < 0 || lastTick < 0 || startTick < 0 || readyTick < 0 || cooldownUntil < 0) return false;
            if (state == 0) return sequence == 0 && family == null && ability == null && startTick == 0 && readyTick == 0 && cooldownUntil == 0 && pools.All(p => p.held == 0 && p.cost == 0);
            if (sequence == 0 || !Identity(family) || !Identity(ability) || startTick > long.MaxValue - 120300 || readyTick != startTick + 300 || lastTick < startTick
                || pools.Any(p => p.cost != Percent(p.maximum,pools.Count == 1 ? 60 : 40))) return false;
            if (state == 1) return lastTick <= long.MaxValue - 6000 && cooldownUntil <= startTick && pools.All(p => p.held == p.cost);
            if (pools.Any(p => p.held != 0)) return false;
            long duration = state == 2 ? 120000 : 6000;
            // lastTick may advance through later ordinary resource transactions.
            if (cooldownUntil < duration) return false;
            long settlement = cooldownUntil - duration;
            return settlement >= startTick && settlement <= lastTick && (state != 2 || settlement >= readyTick);
        }
        internal static bool Required(params string[] names)
        {
            var xml = Scribe.loader.curXmlParent;
            return xml != null && names.All(n => xml.SelectNodes(n).Count == 1);
        }
        // Scribe otherwise normalizes null/malformed scalar nodes to default(T). Validate first
        // and preserve an invalid sentinel instead of parsing, refunding or repairing corrupted data.
        internal static bool Scalars(string integerNames, string longNames, string boolNames)
        {
            var xml = Scribe.loader.curXmlParent;
            foreach (var group in new[] { integerNames, longNames, boolNames })
            foreach (string name in group.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var node = xml?.SelectSingleNode(name);
                if (node == null || node.Attributes?["IsNull"] != null
                    || node.ChildNodes.Cast<System.Xml.XmlNode>().Any(c => c.NodeType == System.Xml.XmlNodeType.Element)) return false;
                if (group == integerNames)
                {
                    if (!int.TryParse(node.InnerText, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _)) return false;
                }
                else if (group == longNames)
                {
                    if (!long.TryParse(node.InnerText, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _)) return false;
                }
                else if (!bool.TryParse(node.InnerText, out _)) return false;
            }
            return true;
        }
        public void ExposeData()
        {
            bool malformed = Scribe.mode == LoadSaveMode.LoadingVars && !Required("schema","invalid","lineage","pools","state","sequence","lastTick","startTick","readyTick","cooldownUntil","family","ability");
            if (Scribe.mode == LoadSaveMode.LoadingVars && (malformed || !Scalars("schema state", "sequence lastTick startTick readyTick cooldownUntil", "invalid")))
            { invalid = true; return; }
            Scribe_Values.Look(ref schema,"schema",1,true);
            Scribe_Values.Look(ref invalid,"invalid",true,true);
            Scribe_Values.Look(ref lineage,"lineage",null,true);
            Scribe_Collections.Look(ref pools,"pools",LookMode.Deep);
            Scribe_Values.Look(ref state,"state",0,true);
            Scribe_Values.Look(ref sequence,"sequence",0L,true);
            Scribe_Values.Look(ref lastTick,"lastTick",0L,true);
            Scribe_Values.Look(ref startTick,"startTick",0L,true);
            Scribe_Values.Look(ref readyTick,"readyTick",0L,true);
            Scribe_Values.Look(ref cooldownUntil,"cooldownUntil",0L,true);
            Scribe_Values.Look(ref family,"family",null,true);
            Scribe_Values.Look(ref ability,"ability",null,true);
            if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit) invalid = invalid || malformed || !Valid();
        }
        // Never exposed as a mutable view; Scribe owns these records only within this account.
        public sealed class PoolBalance : IExposable
        {
            internal string id;
            internal long maximum, total, held, cost;
            internal bool invalid;
            public void ExposeData()
            {
                bool malformed = Scribe.mode == LoadSaveMode.LoadingVars && !Required("id","maximum","total","held","cost","invalid");
                if (Scribe.mode == LoadSaveMode.LoadingVars && (malformed || !Scalars("", "maximum total held cost", "invalid")))
                { invalid = true; return; }
                Scribe_Values.Look(ref id,"id",null,true);
                Scribe_Values.Look(ref maximum,"maximum",0L,true);
                Scribe_Values.Look(ref total,"total",0L,true);
                Scribe_Values.Look(ref held,"held",0L,true);
                Scribe_Values.Look(ref cost,"cost",0L,true);
                Scribe_Values.Look(ref invalid,"invalid",false,true);
                invalid = invalid || malformed;
            }
        }
    }
}
#endif


