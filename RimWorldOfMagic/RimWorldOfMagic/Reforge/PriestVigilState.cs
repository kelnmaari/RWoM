#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Verse;
namespace TorannMagic.Reforge
{
    internal sealed class PriestVigilState:IExposable
    {
        int schema=1,casterId=-1,mapId=-1,commitTick=-1,nextSlice=1,lastTick=-1;long effectIdentity;
        string lineageId,registrationId,providerId,providerVersion;bool invalid,ended,busy,pressurePending,referencesReady=true;
        Pawn caster;Map map;IntVec3 center=IntVec3.Invalid,source=IntVec3.Invalid;List<Member> cohort=new List<Member>();PriestBarrierPool pool;
        PriestEffectLife life;
        // The exact scope token is ephemeral; observed harmful interruption is
        // durable before any callback can save the still-eligible triggering pool.
        object pressure;
        internal object Pressure {get=>pressure;set{pressure=value;if(value!=null)pressurePending=true;}}
        public PriestVigilState(){}
        internal bool Ended=>ended || !Valid;internal PriestBarrierPool Pool=>pool;internal int CommitTick=>commitTick;internal int ExpiryTick=>commitTick+1500;
        internal Pawn Caster=>caster;internal Map Map=>map;internal IntVec3 Source=>source;internal long EffectIdentity=>effectIdentity;
        internal IEnumerable<int> CohortIds=>cohort.Select(m=>m.patientId).ToArray();internal IEnumerable<Pawn> Patients=>cohort.Select(m=>m.patient).ToArray();
        internal bool Valid=>!invalid && (schema==1 || schema==2) && casterId>0 && mapId>=0 && effectIdentity>0 && commitTick>=0 && commitTick<=int.MaxValue-1500
            && lastTick>=commitTick-1 && nextSlice>=1 && nextSlice<=26 && nextSlice==(lastTick<commitTick?1:Math.Min(26,(lastTick-commitTick)/60+1))
            && (ended || lastTick<=ExpiryTick) && source.IsValid && source.y==0 && center.IsValid && center.y==0 && (source-center).LengthHorizontalSquared<=25
            && SupportCareHistory.Identity(lineageId) && PriestGameplay.IsProductionIdentity(registrationId,providerId,providerVersion)
            && pool!=null && pool.IsValid && cohort!=null && cohort.Count>=1 && cohort.Count<=4 && cohort.All(m=>m!=null && m.Valid(referencesReady))
            && cohort.Select(m=>m.patientId).Distinct().Count()==cohort.Count
            && (!referencesReady || (caster==null?ended:caster.thingIDNumber==casterId) && (map==null?ended:map.uniqueID==mapId));
        internal bool MatchesCommit(PriestVigilReceipt r,CareerProviderBinding b)=>Valid && r!=null && r.Valid && !r.Fee && r.CasterId==casterId && r.MapId==mapId
            && r.EffectIdentity==effectIdentity && r.CommitTick==commitTick && r.Source==source && r.Center==center && b!=null && b.IsValid && b.FamilyId=="Priest"
            && b.LineageId==lineageId && b.RegistrationId==registrationId && b.ProviderId==providerId && b.ProviderVersion==providerVersion
            && (!referencesReady || r.Caster==caster && r.Map==map)
            && pool.MatchesVigilCommit(casterId,mapId,caster,map,effectIdentity,b,commitTick,CohortIds);
        internal static PriestVigilState Create(PriestCorePreparationState pending,CareerProviderBinding binding,int tick,Pawn[] patients)
        {
            if(pending==null || patients==null || binding==null)return null;
            var s=new PriestVigilState{caster=pending.Caster,casterId=pending.CasterId,map=pending.Map,mapId=pending.MapId,center=pending.Center,source=pending.Source,
                effectIdentity=pending.EffectIdentity,commitTick=tick,lastTick=tick-1,lineageId=binding.LineageId,registrationId=binding.RegistrationId,providerId=binding.ProviderId,providerVersion=binding.ProviderVersion};
            foreach(var p in patients){if(p==null)return null;s.cohort.Add(new Member{patient=p,patientId=p.thingIDNumber});}
            s.pool=PriestBarrierPool.Create(s.caster,s.map,patients,PriestBarrierKind.Vigil,1,0,s.effectIdentity,binding,tick);
            return s.Valid && s.ReadyForCommit()?s:null;
        }
        internal bool ReadyForCommit()=>!Ended && !busy && nextSlice==1 && lastTick==commitTick-1 && FireboltHitDescriptor.Now==commitTick
            && (schema==1 || LifeCurrent)
            && caster!=null && caster.Position==source && PriestVigilNative.Target(caster,new LocalTargetInfo(center)) && cohort.All(m=>!m.terminal && MemberCurrent(m));
        bool MemberCurrent(Member m)=>m.patient!=null && m.patient.thingIDNumber==m.patientId && SupportPatientPolicy.Valid(caster,m.patient,SupportPatientMode.Allied)
            && (schema==1 || life?.MemberCurrent(m.patient)==true)
            && m.patient.Map==map && (m.patient.Position-center).LengthHorizontalSquared<=25 && map.mapPawns.AllPawnsSpawned.Count(p=>p==m.patient)==1
            && map.mapPawns.AllPawnsSpawned.Count(p=>p!=null && p.thingIDNumber==m.patientId)==1;
        internal bool MemberAllowed(Pawn patient)
        {
            if(Ended)return false;var m=cohort.SingleOrDefault(x=>x.patient==patient);if(m==null || m.terminal)return false;
            if(!MemberCurrent(m)){m.terminal=true;return false;}return true;
        }
        internal void Retire(){ended=true;life?.Retire();pool?.Retire();}
        internal bool BindLife(){if(schema!=1 || life!=null)return false;life=PriestEffectLife.Capture(caster,Patients);if(life==null)return false;schema=2;return true;}
        internal bool LifeCurrent=>schema==2 && life?.SourceCurrent(caster)==true;
        internal void ReconcileLife(){if(schema!=2 || life?.Valid!=true)Retire();}
        internal void Visit(int tick,Func<bool> authority)
        {
            if(Ended || busy)return;
            if(Pressure!=null)return;
            if(tick<lastTick || tick<commitTick || tick>ExpiryTick || authority==null || !authority()){Retire();return;}
            if(tick==lastTick)return;
            int due=(tick-commitTick)/60;bool scheduled=due>=nextSlice && due>=1 && due<=25 && (tick-commitTick)%60==0;
            // Cursor claims skipped and current slices before any native callback.
            lastTick=tick;nextSlice=Math.Min(26,due+1);
            foreach(var member in cohort)if(!member.terminal && !MemberCurrent(member))member.terminal=true;
            if(scheduled)
            {
                busy=true;
                try
                {
                    foreach(var member in cohort.Where(m=>!m.terminal).ToArray())
                    {
                        float allowance=1.2f;int operations=0;
                        var wounds=member.patient.health.hediffSet.hediffs.OfType<Hediff_Injury>().Where(h=>SupportWoundHealing.Eligible(member.patient,h))
                            .OrderByDescending(h=>h.Severity).ThenBy(h=>h.loadID).ToArray();
                        foreach(var wound in wounds)
                        {
                            if(allowance<=.000001f || operations>=4 || member.spent>=30f)break;
                            Func<bool> current=()=>!ended && Pressure==null && authority() && MemberAllowed(member.patient);
                            if(!current()){Retire();return;}
                            float request=Math.Min(Math.Min(allowance,30f-member.spent),wound.Severity);
                            var prepared=SupportWoundHealing.Prepare(member.patient,wound,request,current);if(prepared==null){Retire();return;}
                            member.spent=Math.Min(30f,member.spent+request);allowance-=request;operations++;
                            var result=prepared.Apply();
                            if(!result.NativeCallCompleted || !result.AuthorityCurrent || !result.ObservationTrusted){Retire();return;}
                            // Trusted net no-op releases lifetime accounting, but never this slice's allowance.
                            member.spent=Math.Max(0f,member.spent-request+result.RestoredHp);
                        }
                    }
                }
                catch {Retire();}
                finally {busy=false;}
            }
            if(tick==ExpiryTick || cohort.All(m=>m.terminal))Retire();
        }
        internal static void Shape(XmlNode n)
        {
            n=PriestEffectLife.KernelNode(n);
            PriestCoreExecutionState.Shape(n,"schema casterId mapId commitTick nextSlice lastTick effectIdentity lineageId registrationId providerId providerVersion ended busy pressurePending caster map center source cohort pool","invalid","cohort pool");
            var list=n["cohort"];if((list.Attributes?.Count??0)!=0 || list.ChildNodes.Count<1 || list.ChildNodes.Count>4)throw new FormatException();
            foreach(XmlNode m in list.ChildNodes){if(m.Name!="li")throw new FormatException();PriestCoreExecutionState.Shape(m,"patientId patient spent terminal","invalid",null);}
        }
        public void ExposeData()
        {
            if(Scribe.mode==LoadSaveMode.LoadingVars){try{Shape(Scribe.loader.curXmlParent);}catch{invalid=true;}referencesReady=false;Pressure=null;}
            ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref schema,"schema",0,ref invalid);ReforgeScalar.Look(ref casterId,"casterId",-1,ref invalid);ReforgeScalar.Look(ref mapId,"mapId",-1,ref invalid);
            ReforgeScalar.Look(ref commitTick,"commitTick",-1,ref invalid);ReforgeScalar.Look(ref nextSlice,"nextSlice",-1,ref invalid);ReforgeScalar.Look(ref lastTick,"lastTick",-1,ref invalid);ReforgeScalar.Look(ref effectIdentity,"effectIdentity",-1L,ref invalid);
            ReforgeScalar.Text(ref lineageId,"lineageId",false,ref invalid);ReforgeScalar.Text(ref registrationId,"registrationId",false,ref invalid);ReforgeScalar.Text(ref providerId,"providerId",false,ref invalid);ReforgeScalar.Text(ref providerVersion,"providerVersion",false,ref invalid);
            PriestCoreExecutionState.Bool(ref ended,"ended",ref invalid);PriestCoreExecutionState.Bool(ref busy,"busy",ref invalid);PriestCoreExecutionState.Bool(ref pressurePending,"pressurePending",ref invalid);Scribe_References.Look(ref caster,"caster");Scribe_References.Look(ref map,"map");
            Scribe_Values.Look(ref center,"center",IntVec3.Invalid,true);Scribe_Values.Look(ref source,"source",IntVec3.Invalid,true);Scribe_Collections.Look(ref cohort,"cohort",LookMode.Deep);Scribe_Deep.Look(ref pool,"pool");
            if(schema==2)PriestEffectLife.Look(ref life);
            if(Scribe.mode==LoadSaveMode.PostLoadInit){referencesReady=true;if(caster==null || map==null || busy || pressurePending || schema==2 && life?.Valid!=true)Retire();if(cohort!=null)foreach(var m in cohort)if(m?.patient==null && m!=null)m.terminal=true;invalid|=!Valid;}
        }
        public sealed class Member:IExposable
        {
            internal int patientId=-1;internal Pawn patient;internal float spent;internal bool terminal,invalid;
            public Member(){}
            internal bool Valid(bool ready)=>!invalid && patientId>=0 && SupportWoundHealing.Finite(spent) && spent>=0 && spent<=30f && (!ready || (patient==null?terminal:patient.thingIDNumber==patientId));
            public void ExposeData(){ReforgeScalar.Flag(ref invalid,"invalid");ReforgeScalar.Look(ref patientId,"patientId",-1,ref invalid);Scribe_References.Look(ref patient,"patient");PriestCoreExecutionState.Float(ref spent,"spent",ref invalid);PriestCoreExecutionState.Bool(ref terminal,"terminal",ref invalid);}
        }
    }
}
#endif
