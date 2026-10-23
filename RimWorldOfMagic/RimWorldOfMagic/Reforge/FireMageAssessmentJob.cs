#if RW17
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    public sealed class JobDriver_FireMageAssessment : JobDriver
    {
        internal const int WorkIndex=7;
        long attempt;
        bool invalid;
        int entered=-1;
        internal long Attempt=>attempt;
        internal bool Bind(long sequence)
        {
            if(invalid || sequence<=0 || attempt!=0 && attempt!=sequence)return false;
            attempt=sequence;return true;
        }
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if(invalid || !FireMageAssessment.Initial(this) || !pawn.Reserve(job.targetA,job,1,-1,null,errorOnFailed))return false;
            if(job.targetQueueB==null)return true;
            for(int i=0;i<job.targetQueueB.Count;i++)
                if(job.countQueue==null || i>=job.countQueue.Count || job.countQueue[i]<=0 || !pawn.Reserve(job.targetQueueB[i],job,1,job.countQueue[i],null,errorOnFailed))return false;
            return true;
        }
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(()=>invalid || !FireMageAssessment.Validate(this));
            // End/interruption never awards or resets an attempt. Shared saved state owns resume.
            var select=ToilMaker.MakeToil("AssessmentSelectActualIngredient");
            var goIngredient=Toils_Goto.GotoThing(TargetIndex.B,PathEndMode.ClosestTouch);
            var take=Toils_Haul.StartCarryThing(TargetIndex.B,putRemainderInQueue:true);
            var returnCell=Toils_Goto.GotoCell(TargetIndex.A,PathEndMode.OnCell);
            var deposit=ToilMaker.MakeToil("AssessmentDepositActualIngredient");
            var loop=Toils_Jump.Jump(select);
            var goWork=Toils_Goto.GotoCell(TargetIndex.A,PathEndMode.OnCell);
            var work=ToilMaker.MakeToil("AssessmentPersonalPracticalWork");
            select.initAction=()=>
            {
                if(FireMageAssessment.Paid(this)){JumpToToil(goWork);return;}
                if(pawn.carryTracker.CarriedThing!=null || FireMageAssessment.HasInventoryInputs(this)){JumpToToil(returnCell);return;}
                if(job.targetQueueB==null || job.targetQueueB.Count==0 || job.countQueue==null || job.countQueue.Count==0)
                {EndJobWith(JobCondition.Incompletable);return;}
                job.SetTarget(TargetIndex.B,job.targetQueueB[0]);job.count=job.countQueue[0];job.targetQueueB.RemoveAt(0);job.countQueue.RemoveAt(0);
            };
            deposit.initAction=()=>{if(!FireMageAssessment.Deposit(this))EndJobWith(JobCondition.Incompletable);};
            work.defaultCompleteMode=ToilCompleteMode.Never;
            work.initAction=()=>entered=FireboltHitDescriptor.Now;
            work.tickIntervalAction=delta=>{if(entered<0)entered=FireboltHitDescriptor.Now;FireMageAssessment.Work(this,delta,entered);};
            work.WithProgressBar(TargetIndex.A,()=>FireMageAssessment.Progress(pawn));
            yield return select;yield return goIngredient;yield return take;yield return returnCell;yield return deposit;yield return loop;yield return goWork;yield return work;
        }
        public override void ExposeData()
        {
            base.ExposeData();ReforgeScalar.Look(ref attempt,"reforgeAssessmentAttempt",-1L,ref invalid);ReforgeScalar.Flag(ref invalid,"reforgeAssessmentInvalid");
            if(Scribe.mode==LoadSaveMode.LoadingVars)entered=-1;
            if(Scribe.mode==LoadSaveMode.PostLoadInit && attempt<=0)invalid=true;
        }
    }
}
#endif
