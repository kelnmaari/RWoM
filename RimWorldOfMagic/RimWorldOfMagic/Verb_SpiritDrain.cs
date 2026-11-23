using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using AbilityUser;
using Verse;
using Verse.AI;


namespace TorannMagic
{
    public class Verb_SpiritDrain : Verb_SB
    {
        internal static bool UsesTimedExhaustion =>
            TorannMagicDefOf.JobDriver_SpiritDrain?.driverClass == typeof(JobDriver_SpiritExhaustion);

        public override bool CanHitTargetFrom(IntVec3 root, LocalTargetInfo target)
            => (!UsesTimedExhaustion || JobDriver_SpiritExhaustion.CanDrain(CasterPawn, target.Pawn))
                && base.CanHitTargetFrom(root, target);

        protected override bool TryCastShot()
        {
            if (UsesTimedExhaustion)
            {
                var body = CasterPawn;
                var target = currentTarget.Pawn;
                var owner = ClassProgression.SpiritRebirthCasting.SkillOwner(body, Ability);
                if (owner == null || !CanHitTargetFrom(body.Position, currentTarget)) return false;
                var channel = JobMaker.MakeJob(TorannMagicDefOf.JobDriver_SpiritDrain, target, owner);
                if (owner == body) channel.verbToUse = this;
                // Finish the native cast job first so it can settle its cost and cooldown.
                body.jobs.jobQueue.EnqueueFirst(channel, JobTag.Misc);
                return true;
            }

            bool flag = false;

            Map map = base.CasterPawn.Map;

            Pawn hitPawn = (Pawn)this.currentTarget;
            Pawn caster = base.CasterPawn;

            if (hitPawn != null && !hitPawn.Dead && hitPawn != caster && !TM_Calc.IsUndead(hitPawn) && !TM_Calc.IsRobotPawn(hitPawn) && !TM_Calc.IsGolem(hitPawn))
            {
                CompAbilityUserMagic compCaster = caster.GetCompAbilityUserMagic();              

                Job job = new Job(TorannMagicDefOf.JobDriver_SpiritDrain, hitPawn);
                caster.jobs.EndCurrentJob(JobCondition.InterruptForced);
                caster.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                this.burstShotsLeft = 0;
                return false;
            }
            else
            {
                Messages.Message("TM_InvalidTarget".Translate(
                    this.CasterPawn.LabelShort,
                    this.Ability.Def.label
                ), MessageTypeDefOf.RejectInput);
            }
            this.PostCastShot(flag, out flag);
            return flag;
        }
    }
}
