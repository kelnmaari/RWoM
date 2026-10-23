#if RW17
using System;
using RimWorld;
using Verse;

namespace TorannMagic.Reforge
{
    internal enum SupportPatientMode { Ordinary, Allied }

    // Eligibility is deliberately independent of a spell's range and line of sight.
    internal static class SupportPatientPolicy
    {
        internal static bool Valid(Pawn caster, Pawn patient, SupportPatientMode mode)
        {
            if (mode != SupportPatientMode.Ordinary && mode != SupportPatientMode.Allied
                || !LivingOnMap(caster) || caster.Downed || !LivingOnMap(patient)
                || !ReferenceEquals(caster.Map, patient.Map)) return false;
            var race = patient.def?.race;
            var body = race?.body;
            if (race == null || !race.IsFlesh || (!race.Humanlike && !race.Animal)
                || body?.corePart == null || body.AllParts == null
                || !body.AllParts.Exists(p => ReferenceEquals(p, body.corePart))
                || !HealthData(patient) || TM_Calc.IsUndead(patient) || TM_Calc.IsPolymorphed(patient)) return false;
            if (ReferenceEquals(caster, patient)) return true;
            var faction = caster.Faction;
            if (faction == null || patient.HostileTo(caster)) return false;
            // Prisoners never enter the narrow allied mode, even with a shared faction.
            if (patient.IsPrisoner)
                return mode == SupportPatientMode.Ordinary && ReferenceEquals(patient.HostFaction, faction);
            if (ReferenceEquals(patient.Faction, faction)) return true;
            bool ally = patient.Faction != null && faction.RelationKindWith(patient.Faction) == FactionRelationKind.Ally;
            if (ally) return true;
            if (mode == SupportPatientMode.Allied) return false;
            // Explicit native hosted Guest care only. HostFaction by itself must not
            // turn a free enemy into a patient; null faction alone grants nothing.
            return patient.guest != null && patient.guest.GuestStatus == GuestStatus.Guest
                && ReferenceEquals(patient.HostFaction, faction)
                && (patient.Faction == null || !patient.Faction.HostileTo(faction));
        }

        private static bool LivingOnMap(Pawn pawn)
            => pawn != null && !pawn.Destroyed && pawn.Spawned && pawn.health != null && !pawn.Dead
                && pawn.Map != null && pawn.Position.InBounds(pawn.Map);

        private static bool HealthData(Pawn pawn)
        {
            var list = pawn.health.hediffSet?.hediffs;
            if (list == null) return false;
            foreach (var h in list)
                if (h == null || h.def == null || h.def.defName == null) return false;
            return true;
        }

        internal static bool AdvancedHealTarget(Pawn caster, Pawn patient, PriestCorePolicy policy)
            => policy != null && policy.Kind == PriestCoreKind.AdvancedHeal
                && Valid(caster, patient, SupportPatientMode.Ordinary)
                && (caster.Position - patient.Position).LengthHorizontalSquared < policy.Range * policy.Range;
    }
}
#endif
