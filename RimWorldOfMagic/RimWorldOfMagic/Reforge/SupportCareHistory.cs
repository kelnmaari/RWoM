#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Verse;

namespace TorannMagic.Reforge
{
    // Arithmetic/provenance only. The trusted native adapter must authenticate patient,
    // injury, episode, eligibility and actual changes, and allocate the shared sequence.
    // Neither observing a loss nor consuming healing awards progression or proves legitimacy.
    internal sealed class SupportCareHistory : IExposable
    {
        const int WoundLimit = 256;
        const long WoundUnitLimit = 1000000000;
        int schema = 1;
        bool invalid;
        string patientId;
        long lastSequence;
        List<SupportCareWound> wounds = new List<SupportCareWound>();

        public SupportCareHistory() { }
        internal static SupportCareHistory Create(string patientId)
            => new SupportCareHistory { patientId = patientId, invalid = !Identity(patientId) };
        internal string PatientId => patientId;
        internal bool IsValid => !invalid && schema == 1 && Identity(patientId)
            && lastSequence >= 0 && wounds != null && wounds.Count <= WoundLimit
            && (lastSequence > 0 || wounds.Count == 0)
            && wounds.All(w => w != null && w.Valid)
            && wounds.Select(w => w.injuryId).Distinct(StringComparer.Ordinal).Count() == wounds.Count;

        internal static bool Identity(string id) => ProgressionLedger.Key(id)
            && id == id.Trim() && !id.Any(char.IsControl);
        static bool Severity(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0;
        bool Observe(long sequence, string injuryId, double beforeSeverity, double afterSeverity)
        {
            if (!IsValid || sequence <= 0 || sequence <= lastSequence || !Identity(injuryId)
                || !Severity(beforeSeverity) || !Severity(afterSeverity)) return false;
            lastSequence = sequence;
            return true;
        }
        static long Units(double delta)
        {
            if (delta <= 0) return 0;
            // Clamp before scaling/casting; even the largest finite severity cannot overflow.
            return delta >= WoundUnitLimit / 1000d ? WoundUnitLimit : (long)Math.Floor(delta * 1000d);
        }
        // True means a valid observation was accepted (including equality/decrease no-ops).
        // Capacity refusal returns false but retains its sequence, preventing reinterpretation.
        internal bool ObserveLoss(long sequence, string injuryId, string episodeId,
            double beforeSeverity, double afterSeverity, bool eligible)
        {
            if (!Identity(episodeId) || !Observe(sequence, injuryId, beforeSeverity, afterSeverity)) return false;
            if (afterSeverity <= beforeSeverity) return true;
            var wound = wounds.FirstOrDefault(w => w.injuryId == injuryId);
            // Any positive ineligible loss revokes old eligibility, even below one unit.
            if (!eligible)
            {
                if (wound != null) wounds.Remove(wound);
                return true;
            }
            if (wound != null && wound.episodeId != episodeId)
            {
                wounds.Remove(wound);
                wound = null;
            }
            long units = Units(afterSeverity - beforeSeverity);
            if (units == 0) return true;
            if (wound == null)
            {
                if (wounds.Count >= WoundLimit) return false;
                wounds.Add(new SupportCareWound(injuryId, episodeId, units));
            }
            else wound.units += Math.Min(units, WoundUnitLimit - wound.units);
            return true;
        }
        // A null result means no eligible units. Valid no-op observations still advance the
        // shared sequence. Consume immediately, even if a later healer XP cap rejects reward.
        internal SupportCareResult ConsumeHealing(long sequence, string injuryId, double beforeSeverity, double afterSeverity)
        {
            if (!Observe(sequence, injuryId, beforeSeverity, afterSeverity) || beforeSeverity <= afterSeverity) return null;
            var wound = wounds.FirstOrDefault(w => w.injuryId == injuryId);
            if (wound == null) return null;
            long restored = Math.Min(wound.units, Units(beforeSeverity - afterSeverity));
            if (restored == 0) return null;
            wound.units -= restored;
            if (wound.units == 0) wounds.Remove(wound);
            return new SupportCareResult(wound.episodeId, wound.injuryId, sequence, restored);
        }

        // Check closed XML envelopes before Verse can default malformed values, select a
        // duplicate container or silently discard an unknown/contradictory field.
        static bool Closed(XmlNode node, params string[] fields) => node != null
            && (node.Attributes?.Count ?? 0) == 0
            && node.ChildNodes.Cast<XmlNode>().All(n => n.NodeType == XmlNodeType.Element && fields.Contains(n.Name))
            && fields.All(f => node.SelectNodes(f).Count == 1);
        static bool Scalar(XmlNode node) => node != null && (node.Attributes?.Count ?? 0) == 0
            && node.ChildNodes.Cast<XmlNode>().All(n => n.NodeType == XmlNodeType.Text);
        static bool Shape(XmlNode node)
        {
            if (!Closed(node, "schema", "invalid", "patientId", "lastSequence", "wounds")
                || !new[] { "schema", "invalid", "patientId", "lastSequence" }.All(f => Scalar(node[f]))) return false;
            var list = node["wounds"];
            return (list.Attributes?.Count ?? 0) == 0 && list.ChildNodes.Count <= WoundLimit
                && list.ChildNodes.Cast<XmlNode>().All(n => n.Name == "li" && n.NodeType == XmlNodeType.Element
                    && Closed(n, "injuryId", "episodeId", "units")
                    && new[] { "injuryId", "episodeId", "units" }.All(f => Scalar(n[f])));
        }
        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars && !Shape(Scribe.loader.curXmlParent))
            {
                invalid = true;
                return;
            }
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                invalid = !IsValid;
                if (wounds != null) wounds = wounds.OrderBy(w => w?.injuryId, StringComparer.Ordinal).ToList();
            }
            ReforgeScalar.Look(ref schema, "schema", 0, ref invalid);
            // Schema1 always saves the flag, including false; missing is a malformed component.
            if (Scribe.mode == LoadSaveMode.LoadingVars) ReforgeScalar.Flag(ref invalid, "invalid");
            else Scribe_Values.Look(ref invalid, "invalid", false, true);
            ReforgeScalar.Text(ref patientId, "patientId", false, ref invalid);
            ReforgeScalar.Look(ref lastSequence, "lastSequence", -1L, ref invalid);
            ReforgeScalar.Collection(ref wounds, "wounds", LookMode.Deep, ref invalid);
            if ((Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit) && !IsValid) invalid = true;
        }

        internal sealed class SupportCareWound : IExposable
        {
            internal string injuryId, episodeId;
            internal long units;
            bool invalid;
            public SupportCareWound() { }
            internal SupportCareWound(string injuryId, string episodeId, long units)
            { this.injuryId = injuryId; this.episodeId = episodeId; this.units = units; }
            internal bool Valid => !invalid && Identity(injuryId) && Identity(episodeId) && units > 0 && units <= WoundUnitLimit;
            public void ExposeData()
            {
                ReforgeScalar.Text(ref injuryId, "injuryId", false, ref invalid);
                ReforgeScalar.Text(ref episodeId, "episodeId", false, ref invalid);
                ReforgeScalar.Look(ref units, "units", -1L, ref invalid);
            }
        }
    }

    internal sealed class SupportCareResult
    {
        internal string EpisodeId { get; }
        internal string InjuryId { get; }
        internal long EventSequence { get; }
        internal long RestoredUnits { get; }
        internal SupportCareResult(string episodeId, string injuryId, long sequence, long restoredUnits)
        { EpisodeId = episodeId; InjuryId = injuryId; EventSequence = sequence; RestoredUnits = restoredUnits; }
    }
}
#endif
