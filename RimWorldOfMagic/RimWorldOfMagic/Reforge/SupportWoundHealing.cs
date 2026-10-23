#if RW17
using System;
using System.Collections.Generic;
using Verse;

namespace TorannMagic.Reforge
{
    internal sealed class SupportWoundResult
    {
        internal float RestoredHp { get; }
        internal bool NativeCallCompleted { get; }
        internal bool AuthorityCurrent { get; }
        // Exact native identity/net-observation only; never exclusive attribution or XP proof.
        internal bool ObservationTrusted { get; }
        internal SupportWoundResult(float restoredHp, bool nativeCallCompleted, bool authorityCurrent, bool observationTrusted)
        { RestoredHp = restoredHp; NativeCallCompleted = nativeCallCompleted; AuthorityCurrent = authorityCurrent; ObservationTrusted = observationTrusted; }
    }

    // Selected natural wounds only; selection, durable cast/pulse claims and actual source
    // authentication remain with the caller. This does not consume budgets or award XP.
    internal static class SupportWoundHealing
    {
        internal static PreparedWoundHealing Prepare(Pawn patient, Hediff_Injury injury, float requestedHp, Func<bool> currentAuthority)
            => PreparedWoundHealing.Create(patient, injury, requestedHp, currentAuthority);

        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        internal static bool Eligible(Pawn patient, Hediff_Injury injury)
        {
            if (patient == null || patient.Destroyed || patient.health == null || patient.Dead
                || patient.health.hediffSet == null || patient.health.hediffSet.hediffs == null
                || injury == null || !ReferenceEquals(injury.pawn, patient) || injury.def == null
                || ExactMembership(patient.health.hediffSet.hediffs, injury) != 1
                || !Finite(injury.Severity) || injury.Severity <= 0f || !injury.CanHealNaturally()
                || !ExistingPart(patient, injury.Part)) return false;
            return true;
        }

        internal static int ExactMembership(List<Hediff> hediffs, Hediff_Injury injury)
        {
            int count = 0;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (ReferenceEquals(hediffs[i], injury)) count++;
                else if (hediffs[i] == null || hediffs[i].loadID == injury.loadID) return -1;
            }
            return count;
        }

        internal static bool ExistingPart(Pawn patient, BodyPartRecord part)
        {
            var body = patient.def?.race?.body;
            if (part == null || part.def == null || body == null || body.AllParts == null
                || !body.AllParts.Exists(p => ReferenceEquals(p, part))) return false;
            // Check ancestors too: a disappearing limb is not wound restoration.
            var visited = new HashSet<BodyPartRecord>();
            BodyPartRecord root = null;
            for (var current = part; current != null; current = current.parent)
            {
                if (!visited.Add(current) || current.def == null || !body.AllParts.Exists(p => ReferenceEquals(p, current))
                    || patient.health.hediffSet.PartIsMissing(current)) return false;
                root = current;
            }
            return ReferenceEquals(root, body.corePart);
        }
    }

    // Ephemeral and unsaved. The latch is spent before any guard/native callback and
    // remains spent on refusal or exception; callers must not turn it into a retry.
    internal sealed class PreparedWoundHealing
    {
        readonly Pawn patient;
        readonly Hediff_Injury injury;
        readonly Pawn_HealthTracker health;
        readonly HediffSet hediffSet;
        readonly List<Hediff> hediffs;
        readonly ThingDef patientDef;
        readonly RaceProperties race;
        readonly BodyDef body;
        readonly BodyPartRecord part;
        readonly BodyPartRecord[] anatomy;
        readonly BodyPartDef[] anatomyDefs;
        readonly HediffDef injuryDef;
        readonly int patientId, injuryId;
        readonly float severity, request;
        readonly Func<bool> currentAuthority;
        bool used;

        private PreparedWoundHealing(Pawn patient, Hediff_Injury injury, float requestedHp, Func<bool> currentAuthority)
        {
            this.patient = patient; this.injury = injury; this.currentAuthority = currentAuthority;
            health = patient.health; hediffSet = health.hediffSet; hediffs = hediffSet.hediffs;
            patientDef = patient.def; race = patient.def.race; body = race.body;
            part = injury.Part; injuryDef = injury.def;
            var ancestors = new List<BodyPartRecord>(); var definitions = new List<BodyPartDef>();
            for (var current = part; current != null; current = current.parent)
            { ancestors.Add(current); definitions.Add(current.def); }
            anatomy = ancestors.ToArray(); anatomyDefs = definitions.ToArray();
            patientId = patient.thingIDNumber; injuryId = injury.loadID;
            severity = injury.Severity; request = Math.Min(requestedHp, severity);
        }

        internal static PreparedWoundHealing Create(Pawn patient, Hediff_Injury injury, float requestedHp, Func<bool> currentAuthority)
        {
            if (currentAuthority == null || !SupportWoundHealing.Finite(requestedHp) || requestedHp <= 0f
                || !SupportWoundHealing.Eligible(patient, injury)) return null;
            var prepared = new PreparedWoundHealing(patient, injury, requestedHp, currentAuthority);
            // The callback may itself mutate the selected wound or recipient.
            return currentAuthority() && prepared.Unchanged(true) ? prepared : null;
        }

        internal bool Unchanged(bool requireOriginalSeverity)
        {
            if (patient.Destroyed || !ReferenceEquals(patient.health, health) || patient.Dead
                || !ReferenceEquals(health.hediffSet, hediffSet) || !ReferenceEquals(hediffSet.hediffs, hediffs)
                || !ReferenceEquals(patient.def, patientDef) || !ReferenceEquals(patientDef.race, race) || !ReferenceEquals(race.body, body)
                || patient.thingIDNumber != patientId || injury.loadID != injuryId
                || !ReferenceEquals(injury.pawn, patient) || !ReferenceEquals(injury.Part, part)
                || !ReferenceEquals(injury.def, injuryDef)) return false;
            int membership = SupportWoundHealing.ExactMembership(hediffs, injury);
            if (membership < 0 || requireOriginalSeverity && membership != 1 || !AnatomyUnchanged()
                || !SupportWoundHealing.ExistingPart(patient, part) || !injury.CanHealNaturally()) return false;
            float now = injury.Severity;
            if (!SupportWoundHealing.Finite(now) || now < 0f) return false;
            if (requireOriginalSeverity) return membership == 1 && now == severity;
            // A fully healed injury can be removed by a native callback. Positive
            // disappearance cannot prove HP; neither can duplicate membership.
            return membership == 1 || membership == 0 && now == 0f;
        }

        private bool AnatomyUnchanged()
        {
            for (int i = 0; i < anatomy.Length; i++)
                if (!ReferenceEquals(anatomy[i].def, anatomyDefs[i])
                    || !ReferenceEquals(anatomy[i].parent, i + 1 < anatomy.Length ? anatomy[i + 1] : null)) return false;
            return true;
        }

        internal SupportWoundResult Apply()
        {
            if (used) return new SupportWoundResult(0f, false, false, false);
            used = true;
            bool authority = currentAuthority();
            if (!authority || !Unchanged(true)) return new SupportWoundResult(0f, false, authority, false);
            injury.Heal(request); // Actual native operation, once. Exceptions propagate.
            authority = currentAuthority();
            // Capture the first exact postnative observation once. A false observation
            // cannot be retried as later trust or conflated with a verified net no-op.
            bool observationTrusted = Unchanged(false);
            float restored = observationTrusted ? severity - injury.Severity : 0f;
            if (!SupportWoundHealing.Finite(restored) || restored <= 0f) restored = 0f;
            else restored = Math.Min(restored, Math.Min(request, severity));
            // Net effect is not exclusive attribution when a third party heals in
            // a nested callback. Task5 must subtract that recovery and spend the
            // shared eligible loss budget across every recovery route/healer.
            return new SupportWoundResult(restored, true, authority, observationTrusted);
        }
    }
}
#endif
