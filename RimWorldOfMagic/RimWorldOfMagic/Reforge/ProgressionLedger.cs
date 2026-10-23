#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Xml;
using Verse;
namespace TorannMagic.Reforge
{
    // Reforge-only scalar readers: Verse defaults malformed/IsNull value types to zero.
    // Validate shape and type before invoking any engine value parser.
    internal static class ReforgeScalar
    {
        static bool Node(string label, bool optional, bool nullable, out XmlNode node)
        {
            var nodes = Scribe.loader.curXmlParent.SelectNodes(label);
            node = nodes.Count == 1 ? nodes[0] : null;
            if (nodes.Count == 0) return optional;
            if (node == null || node.ChildNodes.Cast<XmlNode>().Any(n => n.NodeType == XmlNodeType.Element)) return false;
            var nil = node.Attributes?["IsNull"];
            return nil == null || (nullable && nil.Value == "True" && node.InnerText.Length == 0);
        }
        internal static void Look(ref long value, string label, long fallback, ref bool invalid)
        {
            if (Scribe.mode != LoadSaveMode.LoadingVars) { Scribe_Values.Look(ref value, label, fallback, true); return; }
            XmlNode node;
            long parsed;
            if (!Node(label, false, false, out node) || !long.TryParse(node.InnerText, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            { value = fallback; invalid = true; } else value = parsed;
        }
        internal static void Look(ref int value, string label, int fallback, ref bool invalid)
        {
            if (Scribe.mode != LoadSaveMode.LoadingVars) { Scribe_Values.Look(ref value, label, fallback, true); return; }
            XmlNode node;
            int parsed;
            if (!Node(label, false, false, out node) || !int.TryParse(node.InnerText, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            { value = fallback; invalid = true; } else value = parsed;
        }
        internal static void Text(ref string value, string label, bool nullable, ref bool invalid)
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                XmlNode node;
                if (!Node(label, false, nullable, out node)) { value = null; invalid = true; return; }
            }
            Scribe_Values.Look(ref value, label, null, true);
        }
        internal static void Flag(ref bool invalid, string label)
        {
            if (Scribe.mode != LoadSaveMode.LoadingVars) { Scribe_Values.Look(ref invalid, label, false); return; }
            XmlNode node;
            bool parsed;
            if (!Node(label, true, false, out node)) invalid = true;
            else if (node != null) invalid = !bool.TryParse(node.InnerText, out parsed) || parsed || invalid;
        }
        internal static void Collection<T>(ref List<T> values, string label, LookMode mode, ref bool invalid)
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                var nodes = Scribe.loader.curXmlParent.SelectNodes(label);
                // Scribe selects the first named container. Refuse ambiguous or malformed envelopes
                // before it can discard identity/cap history or default a malformed collection.
                if (nodes.Count != 1 || nodes[0].Attributes?["IsNull"] != null
                    || nodes[0].ChildNodes.Cast<XmlNode>().Any(n => n.NodeType != XmlNodeType.Element || n.Name != "li"))
                {
                    invalid = true;
                    values = new List<T>();
                    return;
                }
            }
            Scribe_Collections.Look(ref values, label, mode);
        }
    }

    /// <summary>
    /// Trusted adapter input, NOT proof of useful work or combat eligibility. Adapter must supply stable
    /// event/project identities, authoritative original timestamps, actual useful amounts and deduplicated
    /// eligible participation. Units are thousandths of XP. Encounter identity spans maps, waves and days.
    /// </summary>
    public sealed class ContributionReceipt
    {
        public readonly string EventId, FamilyId, Source, ProjectId;
        public readonly long EventTick, Units, EligibleTicks;
        public ContributionReceipt(string eventId, long eventTick, string familyId, string source, long units, string projectId, long eligibleTicks)
        {
            EventId = eventId;
            EventTick = eventTick;
            FamilyId = familyId;
            Source = source;
            Units = units;
            ProjectId = projectId;
            EligibleTicks = eligibleTicks;
        }
    }

    public sealed class ProgressionCounter : IExposable
    {
        internal string id;
        internal long units;
        internal bool invalid;
        public ProgressionCounter()
        {
        }
        internal ProgressionCounter(string key)
        {
            id = key;
        }
        public void ExposeData()
        {
            ReforgeScalar.Text(ref id, "id", false, ref invalid);
            ReforgeScalar.Flag(ref invalid, "invalid");
            ReforgeScalar.Look(ref units, "units", -1L, ref invalid);
        }
    }

    public sealed class FamilyProgression : IExposable
    {
        internal string id;
        internal ReforgeTree build;
        bool invalidBuild, invalid;
        public ReforgeTree Build => build;
        public bool HasCoreAccess(string line) => build != null && ReforgeTree.HasCoreAccess(line, Level);
        internal long lifetime, marks, qualifiedDays, day = -1, contribution, participation, dayMarks;
        internal List<ProgressionCounter> projects = new List<ProgressionCounter>();
        internal List<ProgressionCounter> encounters = new List<ProgressionCounter>();
        public FamilyProgression()
        {
        }
        internal FamilyProgression(string familyId)
        {
            id = familyId;
            var profile = ReforgeProfile.ForFamily(familyId);
            if (profile != null) build = new ReforgeTree(profile);
        }
        public string FamilyId => id;
        public long LifetimeUnits => lifetime;
        public int Level => CareerCurve.LevelForUnits(lifetime);
        public long RemainderUnits => lifetime - CareerCurve.CumulativeUnits(Level);
        public long AwardedPoints => CareerCurve.AwardedPoints(Level);
        public long ServiceMarks => marks;
        public long QualifiedDays => qualifiedDays;
        internal void StartDay(long next)
        {
            day = next;
            contribution = participation = dayMarks = 0;
            projects.Clear();
            encounters.Clear();
        }
        internal void Service(long units, ContributionReceipt receipt)
        {
            contribution += units;
            participation = Math.Min(2500, participation + Math.Min(2500, receipt.EligibleTicks));
            ProgressionLedger.Counter(projects, receipt.ProjectId).units += units;
            if (receipt.Source == "Encounter")
                ProgressionLedger.Counter(encounters, receipt.ProjectId).units += units;
            bool first = contribution >= 100000 && (participation >= 2500 || encounters.Any(e => e.units >= 300000));
            long target = first ? (contribution >= 1000000 && projects.Count >= 2 ? 2 : 1) : 0;
            if (target > dayMarks)
            {
                if (dayMarks == 0)
                    qualifiedDays = ProgressionLedger.Add(qualifiedDays, 1);
                marks = ProgressionLedger.Add(marks, target - dayMarks);
                dayMarks = target;
            }
        }
        public void ExposeData()
        {
            ReforgeScalar.Text(ref id, "id", false, ref invalid);
            // Keep a malformed duplicate/null build read-only even after an archive is re-saved.
            ReforgeScalar.Flag(ref invalid, "invalid");
            ReforgeScalar.Flag(ref invalidBuild, "invalidBuild");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
                invalidBuild = invalidBuild || Scribe.loader.curXmlParent.SelectNodes("build").Count > 1;
            Scribe_Deep.Look(ref build, "build");
            if (Scribe.mode == LoadSaveMode.LoadingVars && build == null && ReforgeProfile.ForFamily(id) != null)
            {
                invalidBuild = invalidBuild || Scribe.loader.curXmlParent.SelectSingleNode("build") != null;
                if (!invalidBuild) build = new ReforgeTree(ReforgeProfile.ForFamily(id));
            }
            ReforgeScalar.Look(ref lifetime, "lifetime", -1L, ref invalid);
            ReforgeScalar.Look(ref marks, "marks", -1L, ref invalid);
            ReforgeScalar.Look(ref qualifiedDays, "qualifiedDays", -1L, ref invalid);
            ReforgeScalar.Look(ref day, "day", -2L, ref invalid);
            ReforgeScalar.Look(ref contribution, "contribution", -1L, ref invalid);
            ReforgeScalar.Look(ref participation, "participation", -1L, ref invalid);
            ReforgeScalar.Look(ref dayMarks, "dayMarks", -1L, ref invalid);
            ReforgeScalar.Collection(ref projects, "projects", LookMode.Deep, ref invalid);
            ReforgeScalar.Collection(ref encounters, "encounters", LookMode.Deep, ref invalid);
        }
        internal bool Valid(long ledgerDay)
        {
            if (invalid || !ProgressionLedger.Key(id) || lifetime < 0 || marks < 0 || qualifiedDays < 0 || qualifiedDays > marks || marks - qualifiedDays > qualifiedDays || day < -1 || day > ledgerDay || contribution < 0 || contribution > 1200000 || participation < 0 || participation > 2500 || dayMarks < 0 || dayMarks > 2 || dayMarks > marks)
                return false;
            if (!ProgressionLedger.ValidCounters(projects, 1200000) || !ProgressionLedger.ValidCounters(encounters, 300000))
                return false;
            return !invalidBuild && (build == null || build.Valid(this)) && projects.Sum(p => p.units) == contribution && encounters.Sum(e => e.units) <= contribution;
        }
    }

    /// <summary>
    /// Explicit serialized accounting only. No automatic pawn attachment, provider registration or grants.
    /// Caller owns lineage identity/transfer and validates evidence. Unknown/corrupt saved state is read-only.
    /// </summary>
    public sealed class ProgressionLedger : IExposable
    {
        const int ReceiptLimit = 4096;
        int schema = 1, curve = 1;
        string lineageId, activeFamily;
        long day = -1, lastTick = -1, daily, books, training, fallback;
        bool invalid, validated;
        HashSet<string> receiptIndex;
        Dictionary<string, ProgressionCounter> encounterIndex;
        List<FamilyProgression> families = new List<FamilyProgression>();
        List<string> receipts = new List<string>();
        List<ProgressionCounter> encounters = new List<ProgressionCounter>();
        public ProgressionLedger()
        {
        }
        public ProgressionLedger(string stableLineageId)
        {
            if (!Key(stableLineageId))
                throw new ArgumentException("Stable lineage ID required", nameof(stableLineageId));
            lineageId = stableLineageId;
        }
        public string LineageId => lineageId;
        public string ActiveFamilyId => activeFamily;
        public bool IsValid
        {
            get
            {
                if (!validated)
                {
                    invalid = invalid || !Valid();
                    validated = true;
                    if (!invalid)
                    {
                        receiptIndex = new HashSet<string>(receipts, StringComparer.Ordinal);
                        encounterIndex = encounters.ToDictionary(e => e.id, StringComparer.Ordinal);
                    }
                }
                return !invalid;
            }
        }
        /// <summary>Operational receipt ceiling, not the XP cap. Trusted adapters must batch useful events.</summary>
        public bool ReceiptCapacityExhausted => receipts != null && receipts.Count >= ReceiptLimit;
        public bool StorageExhausted => families != null && families.Any(f => f != null && f.lifetime == long.MaxValue);
        public FamilyProgression GetFamily(string familyId) => families?.FirstOrDefault(f => f != null && f.id == familyId);
        public void ActivateFamily(string familyId)
        {
            if (!IsValid)
                throw new InvalidOperationException("Invalid or unsupported progression ledger");
            if (!Key(familyId))
                throw new ArgumentException("Stable family ID required", nameof(familyId));
            if (GetFamily(familyId) == null)
                families.Add(new FamilyProgression(familyId));
            activeFamily = familyId;
        }
        /// <summary>Trusted adapter boundary: capability must describe this active family's native body/resource.
        /// No native provider is wired here; callers must validate evidence before recording a trial.</summary>
        public bool PurchaseRank(string familyId, string line, bool capableNativeProfile)
        {
            if (!IsValid || familyId != activeFamily) return false;
            var family = GetFamily(familyId);
            return family?.build != null && family.build.Purchase(family, line, capableNativeProfile);
        }
        public bool RecordTrial(string familyId, string profileId, string trialId)
        {
            if (!IsValid || familyId != activeFamily) return false;
            var family = GetFamily(familyId);
            return family?.build != null && family.build.RecordTrial(family, profileId, trialId);
        }
        /// <summary>Pure percentage of frozen native base per pool; never applies stats or refills resources.</summary>
        public double MasteryPercent(string familyId, bool capableNativeProfile, bool dualResource)
        {
            if (!IsValid || familyId != activeFamily) return 0;
            var family = GetFamily(familyId);
            return family?.build == null ? 0 : family.build.Mastery(family, capableNativeProfile, dualResource);
        }
        internal static bool Key(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 160;
        internal static long Add(long a, long b) => b > long.MaxValue - a ? long.MaxValue : a + b;
        internal static ProgressionCounter Counter(List<ProgressionCounter> values, string id)
        {
            var found = values.FirstOrDefault(v => v.id == id);
            if (found == null)
            {
                found = new ProgressionCounter(id);
                values.Add(found);
            }
            return found;
        }
        internal static bool ValidCounters(List<ProgressionCounter> values, long cap)
        {
            return values != null && values.All(v => v != null && !v.invalid && Key(v.id) && v.units >= 0 && v.units <= cap) && values.Select(v => v.id).Distinct().Count() == values.Count;
        }
        bool Valid()
        {
            if (schema != 1 || curve != 1 || !Key(lineageId) || families == null || receipts == null || !ValidCounters(encounters, 300000) || day < -1 || lastTick < -1 || (lastTick < 0 ? day != -1 : lastTick / 60000 != day))
                return false;
            if (daily < 0 || daily > 1200000 || books < 0 || books > 240000 || training < 0 || training > 120000 || fallback < 0 || fallback > 300000 || books + training + fallback > daily)
                return false;
            if (receipts.Count > ReceiptLimit || receipts.Any(r => !Key(r)) || receipts.Distinct().Count() != receipts.Count)
                return false;
            if (families.Any(f => f == null || !f.Valid(day)) || families.Select(f => f.id).Distinct().Count() != families.Count)
                return false;
            return (activeFamily == null || GetFamily(activeFamily) != null) && families.Where(f => f.day == day).Sum(f => f.contribution) <= daily;
        }
        public long Credit(ContributionReceipt receipt, long observedTick)
        {
            if (!IsValid || receipt == null || observedTick < 0 || observedTick < lastTick || receipt.EventTick < 0 || receipt.EventTick > observedTick || receipt.EventTick / 60000 != observedTick / 60000 || receipt.FamilyId != activeFamily || !Key(receipt.EventId) || !Key(receipt.ProjectId) || receipt.Units <= 0 || receipt.EligibleTicks < 0)
                return 0;
            if (receipt.Source != "Book" && receipt.Source != "Training" && receipt.Source != "Fallback" && receipt.Source != "Work" && receipt.Source != "Encounter")
                return 0;
            var family = GetFamily(activeFamily);
            if (family == null)
                return 0;
            long nextDay = observedTick / 60000;
            if (nextDay != day)
            {
                day = nextDay;
                daily = books = training = fallback = 0;
                receipts.Clear();
                receiptIndex.Clear();
            }
            lastTick = observedTick;
            if (receiptIndex.Contains(receipt.EventId) || receipts.Count >= ReceiptLimit)
                return 0;
            // Record even exhausted receipts: a later switch/source reinterpretation cannot reclaim them.
            receipts.Add(receipt.EventId);
            receiptIndex.Add(receipt.EventId);
            if (family.day != day)
                family.StartDay(day);
            long units = Math.Min(receipt.Units, 1200000 - daily);
            if (receipt.Source == "Book")
                units = Math.Min(units, 240000 - books);
            if (receipt.Source == "Training")
            {
                if (family.Level >= 10)
                    units = 0;
                else
                    units = Math.Min(units, Math.Min(120000 - training, CareerCurve.CumulativeUnits(10) - family.lifetime));
            }
            if (receipt.Source == "Fallback")
                units = Math.Min(units, 300000 - fallback);
            ProgressionCounter encounter = null;
            if (receipt.Source == "Encounter")
            {
                if (!encounterIndex.TryGetValue(receipt.ProjectId, out encounter))
                {
                    encounter = new ProgressionCounter(receipt.ProjectId);
                    encounters.Add(encounter);
                    encounterIndex.Add(receipt.ProjectId, encounter);
                }
                units = Math.Min(units, 300000 - encounter.units);
            }
            units = Math.Min(units, long.MaxValue - family.lifetime);
            if (units <= 0)
                return 0;
            family.lifetime += units;
            daily += units;
            if (receipt.Source == "Book")
                books += units;
            else if (receipt.Source == "Training")
                training += units;
            else
            {
                if (receipt.Source == "Fallback")
                    fallback += units;
                family.Service(units, receipt);
            }
            if (encounter != null)
                encounter.units += units;
            return units;
        }
        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving) invalid = !IsValid;
            ReforgeScalar.Flag(ref invalid, "invalid");
            ReforgeScalar.Look(ref schema, "schema", 0, ref invalid);
            ReforgeScalar.Look(ref curve, "curve", 0, ref invalid);
            ReforgeScalar.Text(ref lineageId, "lineageId", false, ref invalid);
            ReforgeScalar.Text(ref activeFamily, "activeFamily", true, ref invalid);
            ReforgeScalar.Look(ref day, "day", -2L, ref invalid);
            ReforgeScalar.Look(ref lastTick, "lastTick", -2L, ref invalid);
            ReforgeScalar.Look(ref daily, "daily", -1L, ref invalid);
            ReforgeScalar.Look(ref books, "books", -1L, ref invalid);
            ReforgeScalar.Look(ref training, "training", -1L, ref invalid);
            ReforgeScalar.Look(ref fallback, "fallback", -1L, ref invalid);
            ReforgeScalar.Collection(ref families, "families", LookMode.Deep, ref invalid);
            ReforgeScalar.Collection(ref receipts, "receipts", LookMode.Value, ref invalid);
            ReforgeScalar.Collection(ref encounters, "encounters", LookMode.Deep, ref invalid);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
                validated = false;
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                validated = false;
                invalid = !IsValid;
            }
        }
    }
}
#endif




