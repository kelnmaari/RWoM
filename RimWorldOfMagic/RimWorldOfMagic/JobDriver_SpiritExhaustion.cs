using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TorannMagic
{
    public sealed class JobDriver_SpiritExhaustion : JobDriver
    {
        private static HediffDef Fatigue => DefDatabase<HediffDef>.GetNamed("TM_SpiritExhaustion");
        private static HediffDef Coma => DefDatabase<HediffDef>.GetNamed("TM_SpiritExhaustionComa");

        internal static bool CanDrain(Pawn body, Pawn target)
            => body?.Spawned == true && target?.Spawned == true && target.Map == body.Map
                && target != body && !target.Dead && target.RaceProps.IsFlesh
                && !TM_Calc.IsUndead(target) && !TM_Calc.IsRobotPawn(target) && !TM_Calc.IsGolem(target)
                && !ClassProgression.SpiritRebirthActionPolicy.Marked(target) && !TM_Calc.IsSpirit(target)
                && !target.health.hediffSet.HasHediff(Coma);

        private Pawn Target => job.targetA.Pawn;
        private Pawn Owner => job.targetB.Pawn;
        private Need_Spirit Energy => ClassProgression.SpiritRebirthEnergy.Need(Owner);

        private bool CanContinue()
        {
            if (pawn.Dead || pawn.Downed || Owner == null || Energy == null || !CanDrain(pawn, Target))
                return false;
            if (Owner != pawn && (!ClassProgression.SpiritRebirthState.TryGetPossessingSpirit(pawn, out var original)
                || original != Owner || !ClassProgression.SpiritRebirthState.TryGet(original, out var state)
                || state.DepletionPending)) return false;
            if (Owner == pawn && ClassProgression.SpiritRebirthEnergy.Marked(Owner)
                && !ClassProgression.SpiritRebirthEnergy.CanCast(Owner)) return false;
            return (pawn.Position - Target.Position).LengthHorizontal < TorannMagicDefOf.TM_SpiritDrain.MainVerb.range
                && GenSight.LineOfSight(pawn.Position, Target.Position, pawn.Map, skipFirstCell: true);
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => !CanContinue());
            int ranks = Owner == null ? 0 : TM_Calc.GetSkillVersatilityLevel(Owner, TorannMagicDefOf.TM_SpiritDrain);
            int duration = Mathf.RoundToInt(600 * (1f - .15f * Mathf.Clamp(ranks, 0, 3)));
            var channel = Toils_General.Wait(duration);
            channel.tickAction = () =>
            {
                pawn.rotationTracker.FaceTarget(Target);
                if (pawn.IsHashIntervalTick(12))
                    TM_MoteMaker.ThrowCastingMote_Spirit(pawn.DrawPos, pawn.Map, .65f);
            };
            channel.WithProgressBar(TargetIndex.A, () => 1f - Mathf.Clamp01((float)ticksLeftThisToil / duration));
            yield return channel;
            yield return Toils_General.Do(() =>
            {
                if (!CanContinue())
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                var energy = Energy;
                var previous = Target.health.hediffSet.GetFirstHediffOfDef(Fatigue);
                var exhaustion = Target.health.AddHediff(previous == null ? Fatigue : Coma);
                if (!Target.health.hediffSet.hediffs.Contains(exhaustion))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                if (previous != null) Target.health.RemoveHediff(previous);
                energy.CurLevel = energy.MaxLevel;
            });
        }
    }
}
