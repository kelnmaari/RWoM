#if RW17
using System.Collections.Generic;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    public sealed class JobDriver_CastInnerFire : JobDriver
    {
        long generation;
        bool invalid, initial = true, completed;
        InnerFireSourceEvidence evidence;
        internal long Generation => generation;
        internal InnerFireSourceEvidence Evidence => evidence;
        internal bool Bind(long key, InnerFireSourceEvidence trusted)
        {
            initial = false;
            if (invalid || completed || trusted == null || (generation != 0 && generation != key)) return false;
            generation = key; evidence = trusted;
            if (InnerFireSourceCast.Validate(this,false)) return true;
            evidence = null; InnerFireSourceCast.Cancel(this); return false;
        }
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            var s = PawnCareerRepository.TryGet(pawn)?.InnerFireSource;
            if (s?.Phase != InnerFireSourcePhase.Preparing || !s.Owns(pawn,job,s.Generation)) return false;
            generation = s.Generation; return true;
        }
        bool Continue() => !invalid && !completed && InnerFireSourceCast.Validate(this,initial && evidence == null && CurToilIndex == 0 && ticksLeftThisToil == 300);
        internal bool TimingValid(InnerFireSourceState s) => !invalid && !ended && !completed
            && PreparationTiming.Valid(FireboltHitDescriptor.Now,s.StartTick,300,CurToilIndex,ticksLeftThisToil);
        float Progress()
        { var s = PawnCareerRepository.TryGet(pawn)?.InnerFireSource; return s == null ? 0f : PreparationTiming.Progress(FireboltHitDescriptor.Now,s.StartTick,300,CurToilIndex,ticksLeftThisToil); }
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.AddFinishAction(condition => InnerFireSourceCast.Cancel(this)); this.FailOn(() => !Continue());
            var wait = Toils_General.Wait(300,TargetIndex.A).WithProgressBar(TargetIndex.A,Progress);
            var init = wait.initAction; wait.initAction = () => { initial = false; init(); }; yield return wait;
            var gate = ToilMaker.MakeToil("ReforgeInnerFireElapsedGate"); gate.defaultCompleteMode = ToilCompleteMode.Never;
            gate.initAction = Complete; gate.tickAction = Complete; yield return gate.WithProgressBar(TargetIndex.A,Progress);
        }
        void Complete()
        {
            if (completed) return;
            var s = PawnCareerRepository.TryGet(pawn)?.InnerFireSource;
            if (!Continue()) { InnerFireSourceCast.Cancel(this); EndJobWith(JobCondition.Incompletable); return; }
            if (FireboltHitDescriptor.Now < s.StartTick + 300) return;
            bool success = InnerFireSourceCast.Complete(this); completed = true;
            if (success) FireMageAssessment.AuraCommitted(pawn, Generation);
            if (pawn.CurJob == job && pawn.jobs.curDriver == this) EndJobWith(success ? JobCondition.Succeeded : JobCondition.Incompletable);
        }
        public override void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars) { evidence = null; initial = false; if (!PreparationTiming.NativeDelayShape(Scribe.loader.curXmlParent)) invalid = true; }
            base.ExposeData();
            ReforgeScalar.Look(ref generation,"reforgeInnerFireGeneration",-1L,ref invalid); ReforgeScalar.Flag(ref invalid,"reforgeInnerFireInvalid");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && generation <= 0) invalid = true;
        }
    }
}
#endif
