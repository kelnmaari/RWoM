using System.Linq;
using RimWorld;
using Verse;

namespace TorannMagic.ClassProgression
{
    internal static class SniperFoundation
    {
        internal const string Id = "rwom.sniper";

        internal static float Offset(Pawn pawn, StatDef stat)
        {
            if (stat == null || !ClassIdentity.TryGetState(pawn, out var state) ||
                state.Find(Id) is not DisciplineProgress path || path.Domain != DisciplineDomain.Might ||
                DisciplineTraitEffects.HasNativeSource(pawn,TorannMagicDefOf.TM_Sniper)) return 0f;
            int rank = pawn.GetCompAbilityUserMight()?.ExistingMightData?.MightPowerSkill_SniperFocus
                .FirstOrDefault(skill => skill.label == "TM_SniperFocus_pwr")?.level ?? 0;
            var degrees = TorannMagicDefOf.TM_Sniper?.degreeDatas;
            int grade = DisciplineTraitEffects.TrainingDegree(pawn,TorannMagicDefOf.TM_Sniper,rank);
            var degree = degrees?.Find(d => d.degree == grade);
            float offset = degree?.statOffsets?.FirstOrDefault(entry => entry.stat == stat)?.value ?? 0f;
            if (path.SniperPatientAim && stat == StatDefOf.AimingDelayFactor && pawn.Spawned && !pawn.Downed &&
                pawn.pather != null && !pawn.pather.Moving && Find.TickManager.TicksGame - pawn.pather.LastMovedTick >= 180)
                offset -= .02f * UnityEngine.Mathf.Clamp(rank + 1, 1, 5);
            return offset;
        }
    }
}
