#if RW17
using System;
using System.Collections.Generic;
using Verse;

namespace TorannMagic.Reforge
{
    internal sealed class PriestAdvancedHealResult
    {
        internal float RestoredHp { get; }
        internal int WoundOperations { get; }
        internal int SealedParts { get; }
        internal bool AuthorityCurrent { get; }
        internal bool NativeOperationsCompleted { get; }
        internal PriestAdvancedHealResult(float hp, int wounds, int seals, bool authority, bool completed)
        { RestoredHp = hp; WoundOperations = wounds; SealedParts = seals; AuthorityCurrent = authority; NativeOperationsCompleted = completed; }
    }

    // Unsaved mechanics only. The paid lifecycle must claim its durable cast first.
    internal sealed class PriestAdvancedHeal
    {
        readonly Pawn caster, patient;
        readonly PriestCorePolicy policy;
        readonly Func<bool> authority;
        bool used;

        private PriestAdvancedHeal(Pawn caster, Pawn patient, PriestCorePolicy policy, Func<bool> authority)
        { this.caster = caster; this.patient = patient; this.policy = policy; this.authority = authority; }

        internal static PriestAdvancedHeal Create(Pawn caster, Pawn patient, PriestCorePolicy policy, Func<bool> currentAuthority)
            => currentAuthority != null && SupportPatientPolicy.AdvancedHealTarget(caster, patient, policy)
                ? new PriestAdvancedHeal(caster, patient, policy, currentAuthority) : null;

        private bool Current() => authority() && SupportPatientPolicy.AdvancedHealTarget(caster, patient, policy);

        internal PriestAdvancedHealResult Execute()
        {
            if (used) return new PriestAdvancedHealResult(0, 0, 0, false, false);
            used = true; // Before the first caller callback, including snapshot admission.
            if (!Current()) return new PriestAdvancedHealResult(0, 0, 0, false, false);
            var health = patient.health; var set = health.hediffSet; var list = set.hediffs;
            var def = patient.def; var race = def.race; var body = race.body;
            var map = patient.Map; var casterMap = caster.Map;
            int patientId = patient.thingIDNumber, casterId = caster.thingIDNumber;
            bool contextRefused = false;
            Func<bool> current = () =>
            {
                // Shared Prepare/Apply also call this guard. Their first observed
                // denial ends this cast even if the caller/context later recovers.
                if (contextRefused) return false;
                bool valid = Current() && ReferenceEquals(patient.health, health)
                    && ReferenceEquals(health.hediffSet, set) && ReferenceEquals(set.hediffs, list)
                    && ReferenceEquals(patient.def, def) && ReferenceEquals(def.race, race) && ReferenceEquals(race.body, body)
                    && ReferenceEquals(patient.Map, map) && ReferenceEquals(caster.Map, casterMap)
                    && patient.thingIDNumber == patientId && caster.thingIDNumber == casterId;
                if (!valid) contextRefused = true;
                return valid;
            };
            var wounds = new List<SupportWoundCandidate>(); var seals = new List<SupportWoundCandidate>();
            var ids = new HashSet<int>();
            foreach (var h in list)
            {
                // Reject ambiguous native identities before any native health traversal.
                if (h == null || h.loadID < 0 || !ids.Add(h.loadID) || h.def == null
                    || !ReferenceEquals(h.pawn, patient) || !SupportWoundHealing.Finite(h.Severity))
                    return new PriestAdvancedHealResult(0, 0, 0, true, false);
                if (h is Hediff_Injury injury && injury.Severity > 0f && injury.CanHealNaturally())
                {
                    var candidate = SupportWoundCandidate.Capture(h, body);
                    if (candidate == null) return new PriestAdvancedHealResult(0, 0, 0, true, false);
                    if (SupportWoundHealing.Eligible(patient, injury)) wounds.Add(candidate);
                }
                else if (h is Hediff_MissingPart missing && missing.IsFresh)
                {
                    var candidate = SupportWoundCandidate.Capture(h, body);
                    if (candidate == null) return new PriestAdvancedHealResult(0, 0, 0, true, false);
                    seals.Add(candidate);
                }
            }
            wounds.Sort((a, b) => { int c = b.Severity.CompareTo(a.Severity); return c != 0 ? c : a.Id.CompareTo(b.Id); });
            seals.Sort((a, b) => { int c = a.AnatomyIndex.CompareTo(b.AnatomyIndex); return c != 0 ? c : a.Id.CompareTo(b.Id); });
            float restored = 0f, remaining = policy.WoundHpBudgetPerPatient;
            int woundCount = 0, sealCount = 0;
            bool completed = true, authorized = true, uncertain = false;
            var perPart = new Dictionary<BodyPartRecord, int>();
            foreach (var candidate in wounds)
            {
                if (woundCount + sealCount >= policy.SharedInjuryOrSealLimit || remaining <= 0f) break;
                if (!current()) { authorized = false; break; }
                perPart.TryGetValue(candidate.Part, out int count);
                if (count >= policy.InjuriesPerPartLimit || !candidate.Unchanged(list, body)) continue;
                float request = Math.Min(remaining, Math.Min(policy.WoundHpPerOperation, candidate.Severity));
                var prepared = SupportWoundHealing.Prepare(patient, (Hediff_Injury)candidate.Hediff, request, current);
                if (prepared == null) { if (!current()) { authorized = false; break; } continue; }
                // Reserve before Heal/callbacks. Only a normal completed call reconciles it.
                remaining -= request;
                var result = prepared.Apply();
                completed &= result.NativeCallCompleted;
                if (result.NativeCallCompleted && !result.ObservationTrusted)
                {
                    // Native healing happened but its result is unprovable. Keep
                    // the reserved request; never turn uncertainty into refunded HP.
                    completed = false; authorized = result.AuthorityCurrent; uncertain = true; break;
                }
                if (result.NativeCallCompleted)
                {
                    remaining += request - result.RestoredHp;
                    restored += result.RestoredHp;
                    if (result.RestoredHp > 0f) { woundCount++; perPart[candidate.Part] = count + 1; }
                }
                if (!result.AuthorityCurrent || !current()) { authorized = false; break; }
            }
            if (authorized && !uncertain)
                foreach (var candidate in seals)
                {
                    if (woundCount + sealCount >= policy.SharedInjuryOrSealLimit) break;
                    if (!current()) { authorized = false; break; }
                    if (!candidate.Unchanged(list, body)) continue;
                    var missing = (Hediff_MissingPart)candidate.Hediff;
                    if (!missing.IsFresh) continue;
                    missing.IsFresh = false; // Native bleeding seal; never regrowth or HP.
                    if (candidate.Unchanged(list, body) && !missing.IsFresh) sealCount++;
                    if (!current()) { authorized = false; break; }
                }
            if (!uncertain) authorized = authorized && current();
            return new PriestAdvancedHealResult(Math.Min(restored, policy.WoundHpBudgetPerPatient), woundCount, sealCount, authorized, completed);
        }

    }
}
#endif
