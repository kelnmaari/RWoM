#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Verse;
namespace TorannMagic.Reforge
{
    internal sealed class PriestDefensiveReceipt:IExposable
    {
        int schema=1,kind=-1,status=1,commitTick=-1,cooldownUntil=-1,rank=-1,doctrineRank=-1,casterId=-1,mapId=-1;
        long sequence,effectIdentity;bool invalid,paidConfirmed,referencesReady=true;string pawnId;Pawn caster;Map map;
        public PriestDefensiveReceipt(){}
        internal PriestCastKind Kind=>(PriestCastKind)kind;internal PriestCoreReceiptStatus Status=>(PriestCoreReceiptStatus)status;
        internal int CommitTick=>commitTick;internal int CooldownUntil=>cooldownUntil;internal int Rank=>rank;internal int DoctrineRank=>doctrineRank;
        internal int CasterId=>casterId;internal int MapId=>mapId;internal long Sequence=>sequence;internal long EffectIdentity=>effectIdentity;
        internal bool PaidConfirmed=>paidConfirmed;internal bool Terminal=>status==3 || status==4;internal string PawnId=>pawnId;
        internal Pawn Caster=>caster;internal Map Map=>map;
        internal bool Valid=>!invalid && schema==1 && (kind==3 || kind==4) && rank>=1 && rank<=3 && doctrineRank>=0 && doctrineRank<=3
            && PriestOwnedCastPolicy.TryGet(Kind,out var p) && commitTick>=0 && commitTick<=int.MaxValue-p.CooldownTicks && cooldownUntil==commitTick+p.CooldownTicks
            && sequence>0 && effectIdentity>0 && status>=1 && status<=4 && (status==1?!paidConfirmed:status==2 || status==3?paidConfirmed:true)
            && SupportCareHistory.Identity(pawnId) && casterId>0 && mapId>=0
            && (!referencesReady || (caster==null || caster.thingIDNumber==casterId && caster.GetUniqueLoadID()==pawnId) && (map==null || map.uniqueID==mapId));
        internal static PriestDefensiveReceipt Claim(PriestCorePreparationState p,int rank,int doctrine,int tick)
        {
            PriestOwnedCastPolicy.TryGet(p.CastKind,out var metadata);
            return new PriestDefensiveReceipt{kind=(int)p.CastKind,rank=rank,doctrineRank=doctrine,commitTick=tick,cooldownUntil=tick+metadata.CooldownTicks,
                sequence=p.PaidSequence,effectIdentity=p.EffectIdentity,pawnId=p.PawnId,caster=p.Caster,casterId=p.CasterId,map=p.Map,mapId=p.MapId};
        }
        internal bool MatchesPreparation(PriestCorePreparationState p)=>p!=null && p.CastKind==Kind && p.PawnId==pawnId && p.CasterId==casterId
            && p.MapId==mapId && p.PaidSequence==sequence && p.EffectIdentity==effectIdentity && p.StartTick+p.Duration==commitTick;
        internal void Confirm(){if(status!=1)throw new InvalidOperationException("Priest defense payment already resolved");paidConfirmed=true;status=2;}
        internal void Finish(bool success){if(status==1 || status==2)status=success && paidConfirmed?3:4;}
        internal static void Shape(XmlNode node)=>PriestCoreExecutionState.Shape(node,
            "schema kind status commitTick cooldownUntil rank doctrineRank casterId mapId sequence effectIdentity pawnId paidConfirmed caster map","invalid",null);
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);ReforgeScalar.Look(ref kind,"kind",-1,ref invalid);ReforgeScalar.Look(ref status,"status",-1,ref invalid);
            ReforgeScalar.Look(ref commitTick,"commitTick",-1,ref invalid);ReforgeScalar.Look(ref cooldownUntil,"cooldownUntil",-1,ref invalid);ReforgeScalar.Look(ref rank,"rank",-1,ref invalid);ReforgeScalar.Look(ref doctrineRank,"doctrineRank",-1,ref invalid);
            ReforgeScalar.Look(ref casterId,"casterId",-1,ref invalid);ReforgeScalar.Look(ref mapId,"mapId",-1,ref invalid);ReforgeScalar.Look(ref sequence,"sequence",-1L,ref invalid);ReforgeScalar.Look(ref effectIdentity,"effectIdentity",-1L,ref invalid);
            ReforgeScalar.Text(ref pawnId,"pawnId",false,ref invalid);PriestCoreExecutionState.Bool(ref paidConfirmed,"paidConfirmed",ref invalid);Scribe_References.Look(ref caster,"caster");Scribe_References.Look(ref map,"map");
            if(Scribe.mode==LoadSaveMode.LoadingVars)referencesReady=false;
            if(Scribe.mode==LoadSaveMode.PostLoadInit){referencesReady=true;invalid|=!Valid;}
        }
    }
    // One finite payload per defensive receipt. Ward arithmetic stays entirely in its
    // accepted pool. Triage stores only original membership and one-use marker claims.
    internal sealed class PriestDefensiveState:IExposable
    {
        int schema=1,kind=-1,rank=-1,doctrineRank=-1,casterId=-1,mapId=-1,commitTick=-1,expiryTick=-1;
        long effectIdentity;string lineageId,registrationId,providerId,providerVersion;
        bool invalid,ended,referencesReady=true;Pawn caster;Map map;List<Member> cohort=new List<Member>();PriestBarrierPool pool;
        PriestEffectLife life;
        public PriestDefensiveState(){}
        internal PriestCastKind Kind=>(PriestCastKind)kind;internal Pawn Caster=>caster;internal Map Map=>map;
        internal long EffectIdentity=>effectIdentity;internal int ExpiryTick=>expiryTick;internal int CommitTick=>commitTick;
        internal int Rank=>rank;internal int DoctrineRank=>doctrineRank;
        internal int PrimaryId=>cohort!=null && cohort.Count>0?cohort[0].patientId:-1;
        internal bool Ended=>ended || !Valid || kind==4 && pool!=null && pool.Ended;
        internal PriestBarrierPool Pool=>pool;
        internal IEnumerable<int> CohortIds=>cohort==null?Enumerable.Empty<int>():cohort.Select(m=>m.patientId).ToArray();
        internal IEnumerable<Pawn> Patients=>cohort==null?Enumerable.Empty<Pawn>():cohort.Select(m=>m.patient).ToArray();
        int Duration=>kind==3?720:900+120*doctrineRank;
        internal bool Valid
        {
            get
            {
                if(invalid || schema!=1 && schema!=2 || kind!=3 && kind!=4 || rank<1 || rank>3 || doctrineRank<0 || doctrineRank>3 || casterId<=0 || mapId<0 || effectIdentity<=0
                    || commitTick<0 || commitTick>int.MaxValue-Duration || expiryTick!=commitTick+Duration || !SupportCareHistory.Identity(lineageId)
                    || !PriestGameplay.IsProductionIdentity(registrationId,providerId,providerVersion) || cohort==null || cohort.Count<1 || cohort.Count>(kind==3?rank:3)
                    || cohort.Any(m=>m==null || !m.Valid(kind,referencesReady)) || cohort.Select(m=>m.patientId).Distinct().Count()!=cohort.Count)return false;
                if(kind==3?pool!=null:pool==null || !pool.IsValid)return false;
                return !referencesReady || (caster==null?ended:caster.thingIDNumber==casterId) && (map==null?ended:map.uniqueID==mapId)
                    && cohort.Where(m=>m.patient!=null).Select(m=>m.patient).Distinct().Count()==cohort.Count(m=>m.patient!=null);
            }
        }
        internal bool MatchesCommit(PriestDefensiveReceipt receipt,CareerProviderBinding binding)
        {
            if(!Valid || receipt==null || !receipt.Valid || receipt.Kind!=Kind || receipt.CasterId!=casterId || receipt.MapId!=mapId || receipt.EffectIdentity!=effectIdentity
                || receipt.CommitTick!=commitTick || receipt.Rank!=rank || receipt.DoctrineRank!=doctrineRank || binding==null || !binding.IsValid || binding.FamilyId!="Priest"
                || binding.LineageId!=lineageId || binding.RegistrationId!=registrationId || binding.ProviderId!=providerId || binding.ProviderVersion!=providerVersion
                || referencesReady && (receipt.Caster!=caster || receipt.Map!=map))return false;
            return kind==3 || pool.MatchesCommit(casterId,mapId,caster,map,effectIdentity,binding,commitTick,rank,doctrineRank,CohortIds);
        }
        internal static PriestDefensiveState Create(Pawn source,PriestCastKind kind,int rank,int doctrine,long identity,CareerProviderBinding binding,int tick,Pawn[] patients)
        {
            if(source==null || binding==null || !binding.IsValid || patients==null)return null;
            var value=new PriestDefensiveState{kind=(int)kind,rank=rank,doctrineRank=doctrine,caster=source,casterId=source.thingIDNumber,map=source.Map,mapId=source.Map.uniqueID,
                effectIdentity=identity,commitTick=tick,expiryTick=tick+(kind==PriestCastKind.Triage?720:900+120*doctrine),lineageId=binding.LineageId,registrationId=binding.RegistrationId,providerId=binding.ProviderId,providerVersion=binding.ProviderVersion};
            foreach(var p in patients){if(p==null)return null;value.cohort.Add(new Member{patient=p,patientId=p.thingIDNumber});}
            if(kind==PriestCastKind.Ward)value.pool=PriestBarrierPool.Create(source,source.Map,patients,PriestBarrierKind.Ward,rank,doctrine,identity,binding,tick);
            return value.Valid && value.ReadyForCommit()?value:null;
        }
        internal bool ReadyForCommit()=>!Ended && FireboltHitDescriptor.Now==commitTick && cohort.All(m=>!m.terminal
            && (schema==1 || life?.MemberCurrent(m.patient)==true) && PriestDefensiveNative.Target(caster,m.patient,Kind,doctrineRank,true)) && (schema==1 || LifeCurrent);
        internal bool BindLife(){if(schema!=1 || life!=null)return false;life=PriestEffectLife.Capture(caster,Patients);if(life==null)return false;schema=2;return true;}
        internal bool LifeCurrent=>schema==2 && life?.SourceCurrent(caster)==true;
        internal void ReconcileLife(){if(schema!=2 || life?.Valid!=true)Retire();}
        internal bool MemberAllowed(Pawn patient)
        {var m=cohort.SingleOrDefault(x=>x.patient==patient);if(m==null || m.terminal)return false;if(schema==2 && life?.MemberCurrent(patient)!=true){m.terminal=true;return false;}return true;}
        internal bool Attach(Func<bool> current)
        {
            if(current==null || !current() || Ended)return false;
            if(kind==4)return true;
            var def=PriestDefensiveNative.MarkerDef();if(def==null)return false;
            foreach(var member in cohort)
            {
                if(!current() || !ReadyForCommit() || member.operation!=0)return false;
                // Claim before MakeHediff and AddHediff: either may call arbitrary native code.
                member.operation=1;
                var marker=HediffMaker.MakeHediff(def,member.patient) as Hediff_PriestTriage;
                if(marker==null)return false;
                marker.Bind(caster,effectIdentity,member.patientId,expiryTick);member.marker=marker;member.markerId=marker.loadID;
                if(!current())return false;
                member.patient.health.AddHediff(marker);
                if(!current() || !Retained(member))return false;
                member.operation=2;
            }
            return current();
        }
        bool Retained(Member m)=>m.patient!=null && m.patient.thingIDNumber==m.patientId && m.marker!=null && m.marker.GetType()==typeof(Hediff_PriestTriage)
            && m.marker.loadID==m.markerId && m.marker.pawn==m.patient && m.marker.Matches(caster,effectIdentity,m.patientId,expiryTick)
            && m.marker.def==PriestDefensiveNative.MarkerDef() && m.patient.health?.hediffSet?.hediffs!=null
            && m.patient.health.hediffSet.hediffs.Count(h=>ReferenceEquals(h,m.marker))==1
            && m.patient.health.hediffSet.hediffs.Count(h=>h.loadID==m.markerId)==1
            && !m.patient.health.hediffSet.hediffs.Any(h=>h!=m.marker && h.def==m.marker.def
                && (!(h is Hediff_PriestTriage other) || other.Matches(caster,effectIdentity,m.patientId,expiryTick)));
        internal bool Suppresses(Pawn patient,int tick)
        {
            if(Ended || kind!=3 || tick<commitTick || tick>=expiryTick || caster==null || caster.Dead || caster.Downed || !caster.Spawned || caster.Map!=map || schema==2 && !LifeCurrent)return false;
            var m=cohort.SingleOrDefault(x=>x.patient==patient);if(m==null || m.terminal || m.operation!=2)return false;
            if(!MemberAllowed(patient) || !SupportPatientPolicy.Valid(caster,patient,SupportPatientMode.Allied) || patient.Map!=map || !Retained(m)){m.terminal=true;return false;}
            return true;
        }
        internal void ReconcileMarkers()
        {
            if(kind!=3 || Ended)return;
            foreach(var m in cohort)if(!m.terminal && (m.operation!=2 || !Retained(m)))m.terminal=true;
        }
        internal void Observe(int tick)
        {
            if(tick<commitTick || tick>=expiryTick){Retire();return;}
            if(kind==3){foreach(var m in cohort.Where(m=>!m.terminal).ToArray())Suppresses(m.patient,tick);if(cohort.All(m=>m.terminal))Retire();}
        }
        internal void Retire(){ended=true;life?.Retire();pool?.Retire();if(cohort!=null)foreach(var m in cohort)if(m!=null)m.terminal=true;}
        internal static void Shape(XmlNode node)
        {
            node=PriestEffectLife.KernelNode(node);
            PriestCoreExecutionState.Shape(node,"schema kind rank doctrineRank casterId mapId commitTick expiryTick effectIdentity lineageId registrationId providerId providerVersion ended caster map cohort","invalid pool","cohort pool");
            var list=node["cohort"];if(list==null || (list.Attributes?.Count??0)!=0 || list.ChildNodes.Count<1 || list.ChildNodes.Count>3)throw new FormatException();
            foreach(XmlNode m in list.ChildNodes){if(m.Name!="li")throw new FormatException();PriestCoreExecutionState.Shape(m,"patientId operation markerId terminal patient marker","invalid",null);}
            // Pool owns its established strict parser and arithmetic.
        }
        public void ExposeData()
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars){try{Shape(Scribe.loader.curXmlParent);}catch{invalid=true;}referencesReady=false;}
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);ReforgeScalar.Look(ref kind,"kind",-1,ref invalid);ReforgeScalar.Look(ref rank,"rank",-1,ref invalid);ReforgeScalar.Look(ref doctrineRank,"doctrineRank",-1,ref invalid);
            ReforgeScalar.Look(ref casterId,"casterId",-1,ref invalid);ReforgeScalar.Look(ref mapId,"mapId",-1,ref invalid);ReforgeScalar.Look(ref commitTick,"commitTick",-1,ref invalid);ReforgeScalar.Look(ref expiryTick,"expiryTick",-1,ref invalid);ReforgeScalar.Look(ref effectIdentity,"effectIdentity",-1L,ref invalid);
            ReforgeScalar.Text(ref lineageId,"lineageId",false,ref invalid);ReforgeScalar.Text(ref registrationId,"registrationId",false,ref invalid);ReforgeScalar.Text(ref providerId,"providerId",false,ref invalid);ReforgeScalar.Text(ref providerVersion,"providerVersion",false,ref invalid);
            PriestCoreExecutionState.Bool(ref ended,"ended",ref invalid);Scribe_References.Look(ref caster,"caster");Scribe_References.Look(ref map,"map");Scribe_Collections.Look(ref cohort,"cohort",LookMode.Deep);
            if(Scribe.mode!=LoadSaveMode.Saving || pool!=null)Scribe_Deep.Look(ref pool,"pool");
            if(schema==2)PriestEffectLife.Look(ref life);
            if(Scribe.mode==LoadSaveMode.PostLoadInit){referencesReady=true;if(schema==2 && life?.Valid!=true)Retire();invalid|=!Valid;}
        }
        public sealed class Member:IExposable
        {
            internal int patientId=-1,operation,markerId=-1;internal bool terminal,invalid;internal Pawn patient;internal Hediff_PriestTriage marker;
            public Member(){}
            internal bool Valid(int kind,bool ready)=>!invalid && patientId>=0 && operation>=0 && operation<=2 && (kind==3 || operation==0 && markerId==-1 && marker==null)
                && (operation==0?markerId==-1 && marker==null:operation==1?markerId>=-1:markerId>=0)
                && (!ready || (patient==null?terminal:patient.thingIDNumber==patientId) && (marker==null || marker.loadID==markerId));
            public void ExposeData()
            {ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref patientId,"patientId",-1,ref invalid);ReforgeScalar.Look(ref operation,"operation",-1,ref invalid);ReforgeScalar.Look(ref markerId,"markerId",-2,ref invalid);PriestCoreExecutionState.Bool(ref terminal,"terminal",ref invalid);Scribe_References.Look(ref patient,"patient");Scribe_References.Look(ref marker,"marker");}
        }
    }
}
#endif
