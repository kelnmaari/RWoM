using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
namespace TorannMagic
{
    public sealed class JobDriver_StudyTowerSeal : JobDriver
    {
        private Building_MageTowerStair Stair=>job.targetA.Thing as Building_MageTowerStair;
        public override bool TryMakePreToilReservations(bool errorOnFailed)=>pawn.Reserve(job.targetA,job,1,-1,null,errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A,PathEndMode.Touch);
            var study=ToilMaker.MakeToil("StudyTowerSeal");
            study.defaultCompleteMode=ToilCompleteMode.Never;
            study.tickIntervalAction=delta=>{
                if(Stair==null){EndJobWith(JobCondition.Incompletable);return;}
                if(Stair.Unlocked){ReadyForNextToil();return;}
                if(Stair.Study(delta)){
                    Messages.Message("TM_TowerOpened".Translate(),Stair,MessageTypeDefOf.PositiveEvent);
                    ReadyForNextToil();
                }
            };
            study.WithProgressBar(TargetIndex.A,()=>Stair?.Progress??0);
            study.FailOnCannotTouch(TargetIndex.A,PathEndMode.Touch);
            yield return study;
        }
    }
}
