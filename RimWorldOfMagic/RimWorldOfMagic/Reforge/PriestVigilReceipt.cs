#if RW17
using System;
using System.Xml;
using Verse;
namespace TorannMagic.Reforge
{
    // Latest Vigil claim only; both modes use the shared owner sequence/allocator.
    internal sealed class PriestVigilReceipt:IExposable
    {
        int schema=1,kind=5,status=1,commitTick=-1,successUntil,lockoutUntil,casterId=-1,mapId=-1,startTick=-1;
        long sequence,effectIdentity;float nominal,storage;bool fee,invalid,paidConfirmed,referencesReady=true;
        string pawnId;Pawn caster;Map map;IntVec3 center=IntVec3.Invalid,source=IntVec3.Invalid;
        public PriestVigilReceipt(){}
        internal PriestCastKind Kind=>PriestCastKind.Vigil;internal PriestCoreReceiptStatus Status=>(PriestCoreReceiptStatus)status;
        internal int CommitTick=>commitTick;internal int CooldownUntil=>Math.Max(successUntil,lockoutUntil);internal int SuccessUntil=>successUntil;
        internal int Rank=>1;internal int CasterId=>casterId;internal int MapId=>mapId;internal long Sequence=>sequence;internal long EffectIdentity=>effectIdentity;
        internal bool Fee=>fee;internal bool PaidConfirmed=>paidConfirmed;internal bool Terminal=>status==3 || status==4;
        internal string PawnId=>pawnId;internal Pawn Caster=>caster;internal Map Map=>map;internal IntVec3 Center=>center;internal IntVec3 Source=>source;
        internal bool Valid=>!invalid && schema==1 && kind==5 && status>=1 && status<=4 && (status==1?!paidConfirmed:status==2 || status==3?paidConfirmed:true)
            && sequence>0 && effectIdentity>=sequence && casterId>0 && mapId>=0 && SupportCareHistory.Identity(pawnId)
            && startTick>=0 && startTick<=int.MaxValue-120300 && commitTick>=startTick && commitTick<=int.MaxValue-(fee?6000:120000)
            && (fee?lockoutUntil==commitTick+6000 && successUntil>=0 && successUntil<=commitTick:commitTick==startTick+300 && successUntil==commitTick+120000 && lockoutUntil==0)
            && SupportWoundHealing.Finite(nominal) && nominal>0 && SupportWoundHealing.Finite(storage) && storage==2f*nominal && .06f*nominal>0
            && center.IsValid && center.y==0 && source.IsValid && source.y==0 && (source-center).LengthHorizontalSquared<=25
            && (!referencesReady || (caster==null || caster.thingIDNumber==casterId && caster.GetUniqueLoadID()==pawnId) && (map==null || map.uniqueID==mapId));
        internal static PriestVigilReceipt Claim(PriestCorePreparationState p,bool fee,int tick,int retainedSuccess)
            =>new PriestVigilReceipt{caster=p.Caster,casterId=p.CasterId,map=p.Map,mapId=p.MapId,pawnId=p.PawnId,source=p.Source,center=p.Center,
                startTick=p.StartTick,commitTick=tick,sequence=p.PaidSequence,effectIdentity=p.EffectIdentity,nominal=p.Nominal,storage=p.Storage,
                fee=fee,successUntil=fee?retainedSuccess:tick+120000,lockoutUntil=fee?tick+6000:0};
        internal bool MatchesPreparation(PriestCorePreparationState p)=>p!=null && p.CastKind==Kind && p.PawnId==pawnId && p.CasterId==casterId && p.MapId==mapId
            && p.Center==center && p.Source==source && p.StartTick==startTick && p.PaidSequence==sequence && p.EffectIdentity==effectIdentity && p.Nominal==nominal && p.Storage==storage;
        internal void Confirm(){if(status!=1)throw new InvalidOperationException("Vigil claim already resolved");paidConfirmed=true;status=2;}
        internal void Finish(bool success){if(status==1 || status==2)status=success && paidConfirmed?3:4;}
        internal static void Shape(XmlNode node)=>PriestCoreExecutionState.Shape(node,
            "schema kind status commitTick successUntil lockoutUntil casterId mapId startTick sequence effectIdentity nominal storage fee paidConfirmed pawnId caster map center source","invalid",null);
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);ReforgeScalar.Look(ref kind,"kind",-1,ref invalid);ReforgeScalar.Look(ref status,"status",-1,ref invalid);
            ReforgeScalar.Look(ref commitTick,"commitTick",-1,ref invalid);ReforgeScalar.Look(ref successUntil,"successUntil",-1,ref invalid);ReforgeScalar.Look(ref lockoutUntil,"lockoutUntil",-1,ref invalid);
            ReforgeScalar.Look(ref casterId,"casterId",-1,ref invalid);ReforgeScalar.Look(ref mapId,"mapId",-1,ref invalid);ReforgeScalar.Look(ref startTick,"startTick",-1,ref invalid);
            ReforgeScalar.Look(ref sequence,"sequence",-1L,ref invalid);ReforgeScalar.Look(ref effectIdentity,"effectIdentity",-1L,ref invalid);
            PriestCoreExecutionState.Float(ref nominal,"nominal",ref invalid);PriestCoreExecutionState.Float(ref storage,"storage",ref invalid);PriestCoreExecutionState.Bool(ref fee,"fee",ref invalid);PriestCoreExecutionState.Bool(ref paidConfirmed,"paidConfirmed",ref invalid);
            ReforgeScalar.Text(ref pawnId,"pawnId",false,ref invalid);Scribe_References.Look(ref caster,"caster");Scribe_References.Look(ref map,"map");Scribe_Values.Look(ref center,"center",IntVec3.Invalid,true);Scribe_Values.Look(ref source,"source",IntVec3.Invalid,true);
            if(Scribe.mode==LoadSaveMode.LoadingVars)referencesReady=false;
            if(Scribe.mode==LoadSaveMode.PostLoadInit){referencesReady=true;invalid|=!Valid;}
        }
    }
}
#endif
