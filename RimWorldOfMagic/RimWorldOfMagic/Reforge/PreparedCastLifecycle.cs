#if RW17
using System.Collections.Generic;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    internal static class PreparedCastLifecycle
    {
        internal interface IAdapter<TPreparation> where TPreparation : class
        {
            JobDriver Driver { get; }
            int Duration { get; }
            string GateName { get; }
            bool Invalid { get; }
            bool DispatchLatched { get; }
            bool InitialCheck { get; set; }
            bool HasEvidence { get; }
            TPreparation Pending { get; }
            int StartTick(TPreparation pending);
            bool Validate(bool handoff);
            void Cancel();
            bool Dispatch();
            void End(JobCondition condition);
        }

        internal static bool Continue<TPreparation>(IAdapter<TPreparation> cast) where TPreparation : class
        {
            // StartJob checks the first toil before initAction and before its caller can rebind.
            // Only that check omits evidence. Init closes it before any tick can run.
            if (cast.InitialCheck && !cast.HasEvidence && cast.Driver.CurToilIndex == 0 && cast.Driver.ticksLeftThisToil == cast.Duration)
                return !cast.Invalid && cast.Validate(true);
            return !cast.Invalid && !cast.DispatchLatched && cast.Validate(false);
        }

        internal static float Progress<TPreparation>(IAdapter<TPreparation> cast) where TPreparation : class
        {
            var pending = cast.Pending;
            if (pending == null) return 0f;
            return PreparationTiming.Progress(FireboltHitDescriptor.Now, cast.StartTick(pending), cast.Duration, cast.Driver.CurToilIndex, cast.Driver.ticksLeftThisToil);
        }

        internal static IEnumerable<Toil> MakeToils<TPreparation>(IAdapter<TPreparation> cast) where TPreparation : class
        {
            cast.Driver.AddFinishAction(condition => cast.Cancel());
            cast.Driver.FailOn(() => !Continue(cast));
            var delay = Toils_General.Wait(cast.Duration, TargetIndex.A).WithProgressBar(TargetIndex.A, () => Progress(cast));
            var waitInit = delay.initAction;
            delay.initAction = () => { cast.InitialCheck = false; waitInit(); };
            yield return delay;
            var gate = ToilMaker.MakeToil(cast.GateName);
            gate.defaultCompleteMode = ToilCompleteMode.Never;
            gate.handlingFacing = true;
            gate.initAction = () => Complete(cast);
            gate.tickAction = () => Complete(cast);
            gate.tickIntervalAction = delta => cast.Driver.pawn.rotationTracker.FaceTarget(cast.Driver.job.targetA);
            yield return gate.WithProgressBar(TargetIndex.A, () => Progress(cast));
        }

        internal static void Complete<TPreparation>(IAdapter<TPreparation> cast) where TPreparation : class
        {
            if (cast.DispatchLatched) return;
            var pending = cast.Pending;
            if (!Continue(cast)) { cast.Cancel(); cast.End(JobCondition.Incompletable); return; }
            if (FireboltHitDescriptor.Now < cast.StartTick(pending) + cast.Duration) return;
            bool success = cast.Dispatch();
            // A callback may have replaced this job; never end its replacement.
            var driver = cast.Driver;
            if (driver.pawn.CurJob == driver.job && driver.pawn.jobs.curDriver == driver) cast.End(success ? JobCondition.Succeeded : JobCondition.Incompletable);
        }
    }
}
#endif
