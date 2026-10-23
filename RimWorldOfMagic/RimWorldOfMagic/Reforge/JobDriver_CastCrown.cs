#if RW17
using System.Collections.Generic;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    public sealed class JobDriver_CastCrown : JobDriver
    {
        long generation;bool invalid,dispatchLatched,initialCheck=true;CrownCast.Evidence evidence;
        internal long Generation=>generation;
        internal CrownCast.Evidence Evidence=>evidence;
        internal void LatchDispatch(){dispatchLatched=true;}
        internal bool Bind(long key,CrownCast.Evidence trusted)
        {
            initialCheck=false;
            if(invalid || trusted==null || generation!=0 && generation!=key)return false;
            generation=key;evidence=trusted;
            if(CrownCast.Validate(this,false))return true;
            evidence=null;CrownCast.CancelDriver(this);return false;
        }
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {var s=PawnCareerRepository.TryGet(pawn)?.Crown;if(s?.Phase!=CrownPhase.Preparing || !s.Owns(pawn,job,s.Generation))return false;generation=s.Generation;return true;}
        internal bool TimingValid(CrownState s)=>!ended && !invalid && !dispatchLatched && PreparationTiming.Valid(FireboltHitDescriptor.Now,s.StartTick,300,CurToilIndex,ticksLeftThisToil);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            foreach(var toil in PreparedCastLifecycle.MakeToils(Adapter))yield return toil;
            var active=ToilMaker.MakeToil("ReforgeCrownStationaryEffect");active.defaultCompleteMode=ToilCompleteMode.Never;active.handlingFacing=true;
            active.tickAction=()=>{CrownCast.Tick(this);if(PawnCareerRepository.TryGet(pawn)?.Crown?.Phase!=CrownPhase.Active && pawn.CurJob==job && pawn.jobs.curDriver==this)EndJobWith(JobCondition.Succeeded);};
            yield return active;
        }
        CastAdapter adapter;CastAdapter Adapter=>adapter??(adapter=new CastAdapter(this));
        sealed class CastAdapter:PreparedCastLifecycle.IAdapter<CrownState>
        {
            readonly JobDriver_CastCrown owner;internal CastAdapter(JobDriver_CastCrown d){owner=d;}
            public JobDriver Driver=>owner;public int Duration=>300;public string GateName=>"ReforgeCrownElapsedGate";
            public bool Invalid=>owner.invalid;
            public bool DispatchLatched=>owner.dispatchLatched && Pending?.Phase!=CrownPhase.Active;
            public bool InitialCheck {get=>owner.initialCheck;set=>owner.initialCheck=value;}
            public bool HasEvidence=>owner.evidence!=null;
            public CrownState Pending=>PawnCareerRepository.TryGet(owner.pawn)?.Crown;
            public int StartTick(CrownState s)=>s.StartTick;
            public bool Validate(bool handoff)=>CrownCast.Validate(owner,handoff);
            public void Cancel()=>CrownCast.CancelDriver(owner);
            public bool Dispatch()=>CrownCast.Complete(owner);
            public void End(JobCondition condition){if(condition==JobCondition.Succeeded)owner.ReadyForNextToil();else owner.EndJobWith(condition);}
        }
        public override void ExposeData()
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars)
            {
                evidence=null;initialCheck=false;
                var s=PawnCareerRepository.TryGet(pawn)?.Crown;
                if(s?.Phase==CrownPhase.Preparing && !PreparationTiming.NativeDelayShape(Scribe.loader.curXmlParent))invalid=true;
            }
            base.ExposeData();
            ReforgeScalar.Look(ref generation,"reforgeCrownGeneration",-1L,ref invalid);ReforgeScalar.Flag(ref invalid,"reforgeCrownInvalid");
            ReforgeScalar.Flag(ref dispatchLatched,"reforgeCrownDispatched");
            if(Scribe.mode==LoadSaveMode.PostLoadInit && generation<=0)invalid=true;
        }
    }
}
#endif
