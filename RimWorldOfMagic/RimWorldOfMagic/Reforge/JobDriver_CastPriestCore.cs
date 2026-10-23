#if RW17
using System.Collections.Generic;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    public sealed class JobDriver_CastPriestCore:JobDriver
    {
        long generation;int kind=-1;bool invalid,dispatchLatched,initialCheck=true;PriestCoreCastEvidence evidence;
        internal long Generation=>generation;internal PriestCoreKind Kind=>(PriestCoreKind)kind;
        internal PriestCastKind CastKind=>(PriestCastKind)kind;
        internal PriestCoreCastEvidence Evidence=>evidence;internal bool DispatchLatched=>dispatchLatched;
        internal void LatchDispatch(){dispatchLatched=true;}
        internal bool Bind(PriestCoreCastEvidence trusted)
        {
            initialCheck=false;
            if(invalid || dispatchLatched || trusted==null)return false;
            evidence=trusted;if(PaidPriestCoreCast.Validate(this,false))return true;
            evidence=null;PaidPriestCoreCast.Cancel(this);return false;
        }
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            var p=PawnCareerRepository.TryGet(pawn)?.PriestCore?.Pending;
            if(p==null || !p.Preparing || !p.Owns(pawn,job,p.Generation))return false;
            generation=p.Generation;kind=(int)p.CastKind;return true;
        }
        internal bool TimingValid(PriestCorePreparationState p)=>!ended && !invalid && !dispatchLatched
            && Kind==p.Kind && PreparationTiming.Valid(FireboltHitDescriptor.Now,p.StartTick,p.Duration,CurToilIndex,ticksLeftThisToil);
        internal bool ActiveTiming(PriestCorePreparationState p)=>p!=null && !ended && !invalid && dispatchLatched && CastKind==PriestCastKind.Vigil
            && p.CastKind==CastKind && p.Status==PriestCorePreparationStatus.Completed && generation==p.Generation && CurToilIndex==2
            && FireboltHitDescriptor.Now>=p.StartTick+300 && FireboltHitDescriptor.Now<=p.StartTick+1800;
        internal bool BindActive(){initialCheck=false;evidence=PriestCoreCastEvidence.CaptureCast(pawn,PriestCastKind.Vigil);return evidence!=null && PriestVigilNative.IsChannel(this);}
        float Progress()=>PreparedCastLifecycle.Progress(Adapter);
        void Complete(){if(!dispatchLatched)PreparedCastLifecycle.Complete(Adapter);}
        protected override IEnumerable<Toil> MakeNewToils()
        {
            foreach(var toil in PreparedCastLifecycle.MakeToils(Adapter))yield return toil;
            if(CastKind!=PriestCastKind.Vigil)yield break;
            var active=ToilMaker.MakeToil("ReforgePriestVigilChannel");active.defaultCompleteMode=ToilCompleteMode.Never;active.handlingFacing=true;
            active.initAction=()=>PriestVigilNative.Tick(pawn,PawnCareerRepository.TryGet(pawn));
            active.tickAction=()=>{PriestVigilNative.Tick(pawn,PawnCareerRepository.TryGet(pawn));if(!PriestVigilNative.IsChannel(this) && pawn.CurJob==job && pawn.jobs.curDriver==this)EndJobWith(JobCondition.Succeeded);};
            yield return active;
        }
        CastAdapter adapter;CastAdapter Adapter=>adapter??(adapter=new CastAdapter(this));
        sealed class CastAdapter:PreparedCastLifecycle.IAdapter<PriestCorePreparationState>
        {
            readonly JobDriver_CastPriestCore owner;internal CastAdapter(JobDriver_CastPriestCore owner){this.owner=owner;}
            public JobDriver Driver=>owner;public int Duration=>PriestOwnedCastPolicy.TryGet(owner.CastKind,out var p)?p.PreparationTicks:0;
            public string GateName=>"ReforgePriestCoreElapsedGate";public bool Invalid=>owner.invalid;public bool DispatchLatched=>owner.dispatchLatched && !PriestVigilNative.IsChannel(owner);
            public bool InitialCheck{get=>owner.initialCheck;set=>owner.initialCheck=value;}public bool HasEvidence=>owner.evidence!=null;
            public PriestCorePreparationState Pending=>PawnCareerRepository.TryGet(owner.pawn)?.PriestCore?.Pending;
            public int StartTick(PriestCorePreparationState p)=>p.StartTick;public bool Validate(bool handoff)=>PaidPriestCoreCast.Validate(owner,handoff);
            public void Cancel()=>PaidPriestCoreCast.Cancel(owner);public bool Dispatch()=>PaidPriestCoreCast.Complete(owner);
            public void End(JobCondition condition){if(condition==JobCondition.Succeeded && owner.CastKind==PriestCastKind.Vigil)owner.ReadyForNextToil();else owner.EndJobWith(condition);}
        }
        public override void ExposeData()
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars){evidence=null;initialCheck=false;
                var p=PawnCareerRepository.TryGet(pawn)?.PriestCore?.Pending;
                if((p?.CastKind!=PriestCastKind.Vigil || p.Preparing) && !PreparationTiming.NativeDelayShape(Scribe.loader.curXmlParent))invalid=true;}
            base.ExposeData();ReforgeScalar.Look(ref generation,"reforgePriestGeneration",-1L,ref invalid);ReforgeScalar.Look(ref kind,"reforgePriestKind",-1,ref invalid);
            ReforgeScalar.Flag(ref invalid,"reforgePriestInvalid");
            if(Scribe.mode==LoadSaveMode.LoadingVars)
            {
                var nodes=Scribe.loader.curXmlParent.SelectNodes("reforgePriestDispatched");
                if(nodes.Count!=1 || (nodes[0].Attributes?.Count??0)!=0 || nodes[0].ChildNodes.Count!=1 || nodes[0].FirstChild.NodeType!=System.Xml.XmlNodeType.Text
                    || !bool.TryParse(nodes[0].InnerText,out dispatchLatched))invalid=true;
            }
            else Scribe_Values.Look(ref dispatchLatched,"reforgePriestDispatched",false,true);
            if(Scribe.mode==LoadSaveMode.PostLoadInit && (generation<=0 || !PriestOwnedCastPolicy.TryGet(CastKind,out _)))invalid=true;
        }
    }
}
#endif
