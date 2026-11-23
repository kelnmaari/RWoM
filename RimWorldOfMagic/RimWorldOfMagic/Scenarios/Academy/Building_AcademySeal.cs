using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
namespace TorannMagic
{
    public sealed class Building_AcademySeal : Building_Door
    {
        private float work;
        public string roomKey;
        public bool Unlocked=>work>=1200;
        public float Progress=>work/1200f;
        public override bool FreePassage=>Unlocked&&base.FreePassage;
        public override bool PawnCanOpen(Pawn p)=>Unlocked&&(base.PawnCanOpen(p)||p.HostileTo(Faction.OfPlayer));
        protected override void DoorOpen(int ticksToClose=110){if(Unlocked)base.DoorOpen(ticksToClose);}
        internal static void RevealVisibleThresholds(Map map)
        {
            foreach (var thing in map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("TM_AcademySeal")))
            {
                if (thing is not Building_AcademySeal seal || seal.Unlocked || !seal.Position.Fogged(map)) continue;
                foreach (var cell in GenAdj.CellsAdjacentCardinal(seal))
                {
                    // A revealed wall or another door is not a visible approach.
                    if (!cell.InBounds(map) || cell.Fogged(map) || !cell.Standable(map) || cell.GetEdifice(map) is Building_Door) continue;
                    map.fogGrid.Unfog(seal.Position);
                    break;
                }
            }
        }

        public bool Study(float amount)
        {
            if(Unlocked||float.IsNaN(amount)||float.IsInfinity(amount)||amount<=0)return false;
            work=Math.Min(1200,work+amount);if(!Unlocked)return false;
            if (Spawned)
            {
                Map.reachability.ClearCache();
                DoorOpen();
                Map.fogGrid.FloodUnfogAdjacent(this);
                RevealVisibleThresholds(Map);
            }
            return true;
        }
        public override void ExposeData(){base.ExposeData();Scribe_Values.Look(ref work,"academySealWork");Scribe_Values.Look(ref roomKey,"academyRoomKey");}
        public override string GetInspectString()=>base.GetInspectString()+"\n"+(roomKey??"TM_AcademyWing").Translate()+"\n"+(Unlocked?"TM_AcademyUnlocked".Translate():"TM_AcademySealProgress".Translate(Progress.ToStringPercent()));
        public override IEnumerable<Gizmo> GetGizmos()
        {
            if(Unlocked){foreach(var g in base.GetGizmos())yield return g;yield break;}
            yield return new Command_Action
            {
                defaultLabel = "TM_AcademyUnlock".Translate(),
                defaultDesc = "TM_AcademyUnlockDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/AcademyUnlock"),
                action = () => TowerWork.Assign(this, "TM_UnlockAcademySeal")
            };
        }
    }
    public sealed class JobDriver_UnlockAcademySeal : JobDriver
    {
        private Building_AcademySeal Seal=>job.targetA.Thing as Building_AcademySeal;
        public override bool TryMakePreToilReservations(bool errorOnFailed)=>pawn.Reserve(job.targetA,job,1,-1,null,errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);yield return Toils_Goto.GotoThing(TargetIndex.A,PathEndMode.Touch);
            var toil=ToilMaker.MakeToil("UnsealAcademy");toil.defaultCompleteMode=ToilCompleteMode.Never;
            toil.tickIntervalAction=delta=>{if(Seal==null){EndJobWith(JobCondition.Incompletable);return;}if(Seal.Unlocked||Seal.Study(delta))ReadyForNextToil();};
            toil.WithProgressBar(TargetIndex.A,()=>Seal?.Progress??0);toil.FailOnCannotTouch(TargetIndex.A,PathEndMode.Touch);yield return toil;
        }
    }
}
