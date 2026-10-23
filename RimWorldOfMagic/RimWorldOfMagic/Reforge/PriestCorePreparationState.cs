#if RW17
using System;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    internal enum PriestCorePreparationStatus { Preparing=1,Dispatching=2,Completed=3,Canceled=4,Faulted=5 }
    internal sealed class PriestCorePreparationState:IExposable
    {
        int schema=1,kind,status=1,jobId=-1,startTick=-1,casterId=-1,mapId=-1,targetId=-1;
        long generation,paidSequence,effectIdentity;
        float nominal,storage;
        string pawnId;
        bool invalid,referencesReady=true;
        Pawn caster,target;Map map;Job nativeJob;IntVec3 source=IntVec3.Invalid,center=IntVec3.Invalid;
        internal PriestCoreKind Kind=>(PriestCoreKind)kind;
        internal PriestCastKind CastKind=>(PriestCastKind)kind;
        internal PriestCorePreparationStatus Status=>(PriestCorePreparationStatus)status;
        internal long Generation=>generation;internal long PaidSequence=>paidSequence;internal long EffectIdentity=>effectIdentity;
        internal int StartTick=>startTick;internal Pawn Caster=>caster;internal Pawn Target=>target;internal Map Map=>map;
        internal int CasterId=>casterId;internal int MapId=>mapId;internal IntVec3 Source=>source;internal IntVec3 Center=>center;
        internal int TargetId=>targetId;
        internal string PawnId=>pawnId;
        internal bool CellTarget=>Kind==PriestCoreKind.HealingCircle || CastKind==PriestCastKind.Vigil;
        internal float Nominal=>nominal;internal float Storage=>storage;
        internal LocalTargetInfo TargetInfo=>CellTarget?new LocalTargetInfo(center):new LocalTargetInfo(target);
        internal int Duration=>PriestOwnedCastPolicy.TryGet(CastKind,out var p)?p.PreparationTicks:0;
        internal bool Preparing=>status==1;internal bool Dispatching=>status==2;
        public PriestCorePreparationState(){}
        internal static PriestCorePreparationState Create(Pawn pawn,PriestCoreKind kind,LocalTargetInfo target,Job job,long generation,long paid,long effect,int tick)
            =>new PriestCorePreparationState{caster=pawn,pawnId=pawn.GetUniqueLoadID(),casterId=pawn.thingIDNumber,map=pawn.Map,mapId=pawn.Map.uniqueID,source=pawn.Position,
                kind=(int)kind,target=kind==PriestCoreKind.HealingCircle?null:target.Pawn,targetId=kind==PriestCoreKind.HealingCircle?-1:target.Pawn.thingIDNumber,
                center=kind==PriestCoreKind.HealingCircle?target.Cell:IntVec3.Invalid,jobId=job.loadID,nativeJob=job,generation=generation,paidSequence=paid,effectIdentity=effect,startTick=tick};
        internal static PriestCorePreparationState CreateOrdinary(Pawn pawn,PriestCastKind kind,LocalTargetInfo target,Job job,long generation,long paid,long effect,int tick)
        {
            if(!PriestOwnedCastPolicy.TryGet(kind,out _))return null;
            if(kind==PriestCastKind.Vigil)
            {
                var p=Create(pawn,PriestCoreKind.HealingCircle,target,job,generation,paid,effect,tick);p.kind=5;p.schema=3;
                p.nominal=pawn.needs.TryGetNeed<Need_Mana>().MaxLevel;p.storage=2f*InnerFireSourceCast.Comp(pawn).maxMP;return p;
            }
            var value=Create(pawn,(PriestCoreKind)(int)kind,target,job,generation,paid,effect,tick);
            if((int)kind>=3)value.schema=2;return value;
        }
        internal bool Valid
        {
            get
            {
                PriestOwnedCastPolicy.TryGet(CastKind,out var p);
                if(invalid || (schema==1?!PriestCoreExecutionState.KindValid(Kind):schema==2?kind<3 || kind>4:schema!=3 || kind!=5) || p==null || status<1 || status>5 || schema==3 && status==4 || generation<=0 || paidSequence<=0 || effectIdentity<=0
                    || !SupportCareHistory.Identity(pawnId) || casterId<=0 || mapId<0 || jobId<0 || startTick<0 || startTick>int.MaxValue-p.PreparationTicks-p.CooldownTicks
                    || schema==3 && (!PriestCoreExecutionState.Finite(nominal) || nominal<=0 || !PriestCoreExecutionState.Finite(storage) || storage!=2f*nominal || .06f*nominal<=0 || (source-center).LengthHorizontalSquared>25)
                    || !source.IsValid || source.y!=0 || (CellTarget?targetId!=-1 || !center.IsValid || center.y!=0:targetId<0 || center.IsValid))return false;
                if(!referencesReady)return true;
                if(caster!=null && (caster.thingIDNumber!=casterId || caster.GetUniqueLoadID()!=pawnId)
                    || map!=null && (map.uniqueID!=mapId || !source.InBounds(map) || CellTarget && !center.InBounds(map))
                    || target!=null && target.thingIDNumber!=targetId)return false;
                // Missing historical references never restore authority; live preparation rebind cancels them.
                return !CellTarget || target==null;
            }
        }
        internal bool Owns(Pawn pawn,Job job,long key)=>referencesReady && Valid && pawn!=null && pawn==caster && pawn.thingIDNumber==casterId
            && job!=null && job==nativeJob && job.loadID==jobId && generation==key && job.def?.defName=="TM_ReforgePriestCore"
            && job.def.driverClass==typeof(JobDriver_CastPriestCore) && !job.def.suspendable
            && (CellTarget?!job.targetA.HasThing && job.targetA.Cell==center:job.targetA.Thing==target && target!=null);
        internal bool RebindJob(Pawn pawn,Job job,long key)
        {
            if(nativeJob!=null)return Owns(pawn,job,key);
            if(!referencesReady || !Preparing && CastKind!=PriestCastKind.Vigil || job==null || pawn?.jobs?.curDriver?.job!=job || pawn.CurJob!=job || job.loadID!=jobId)return false;
            nativeJob=job;if(Owns(pawn,job,key))return true;nativeJob=null;return false;
        }
        internal void Cancel(){if(status==1){if(CastKind==PriestCastKind.Vigil)PriestVigilNative.Cancel(caster,this);else status=4;}}
        internal void Dispatch(){if(status!=1)throw new InvalidOperationException("Priest preparation already retired");status=2;}
        internal void Finish(bool success){if(status==2)status=success?3:5;}
        internal static void Shape(System.Xml.XmlNode node)=>PriestCoreExecutionState.Shape(node,
            "schema kind status jobId startTick casterId mapId targetId generation paidSequence effectIdentity pawnId caster target map source center"+(node["schema"]?.InnerText=="3"?" nominal storage":""),"invalid",null);
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);ReforgeScalar.Look(ref kind,"kind",-1,ref invalid);
            ReforgeScalar.Look(ref status,"status",-1,ref invalid);ReforgeScalar.Look(ref jobId,"jobId",-1,ref invalid);ReforgeScalar.Look(ref startTick,"startTick",-1,ref invalid);
            ReforgeScalar.Look(ref casterId,"casterId",-1,ref invalid);ReforgeScalar.Look(ref mapId,"mapId",-1,ref invalid);ReforgeScalar.Look(ref targetId,"targetId",-1,ref invalid);
            ReforgeScalar.Look(ref generation,"generation",-1L,ref invalid);ReforgeScalar.Look(ref paidSequence,"paidSequence",-1L,ref invalid);ReforgeScalar.Look(ref effectIdentity,"effectIdentity",-1L,ref invalid);
            ReforgeScalar.Text(ref pawnId,"pawnId",false,ref invalid);
            Scribe_References.Look(ref caster,"caster");Scribe_References.Look(ref target,"target");Scribe_References.Look(ref map,"map");
            Scribe_Values.Look(ref source,"source",IntVec3.Invalid,true);Scribe_Values.Look(ref center,"center",IntVec3.Invalid,true);
            if(schema==3){PriestCoreExecutionState.Float(ref nominal,"nominal",ref invalid);PriestCoreExecutionState.Float(ref storage,"storage",ref invalid);}
            if(Scribe.mode==LoadSaveMode.LoadingVars){referencesReady=false;nativeJob=null;}
            if(Scribe.mode==LoadSaveMode.PostLoadInit){referencesReady=true;invalid|=!Valid;}
        }
    }
}
#endif
