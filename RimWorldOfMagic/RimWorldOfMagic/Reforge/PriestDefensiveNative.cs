#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
namespace TorannMagic.Reforge
{
    public sealed class Hediff_PriestTriage:Hediff
    {
        Pawn source;long effectIdentity;int patientId=-1,expiry=-1;bool invalid;
        internal void Bind(Pawn pawn,long identity,int patient,int until){source=pawn;effectIdentity=identity;patientId=patient;expiry=until;}
        internal bool Matches(Pawn pawn,long identity,int patient,int until)=>!invalid && source==pawn && effectIdentity==identity && patientId==patient && expiry==until;
        public override bool TryMergeWith(Hediff other)=>false;
        public override void PreRemoved(){invalid=true;base.PreRemoved();}
        public override void Notify_PawnDied(DamageInfo? dinfo,Hediff culprit=null){invalid=true;base.Notify_PawnDied(dinfo,culprit);}
        public override void Notify_Resurrected(){invalid=true;base.Notify_Resurrected();}
        public override void ExposeData()
        {
            base.ExposeData();ReforgeScalar.Flag(ref invalid,"priestInvalid");Scribe_References.Look(ref source,"priestSource");
            ReforgeScalar.Look(ref effectIdentity,"priestEffect",-1L,ref invalid);ReforgeScalar.Look(ref patientId,"priestPatient",-1,ref invalid);ReforgeScalar.Look(ref expiry,"priestExpiry",-1,ref invalid);
            if(effectIdentity<=0 || patientId<0 || expiry<0)invalid=true;
        }
    }
    internal static class PriestDefensiveNative
    {
        const int Limit=64;
        internal const string MarkerName="TM_ReforgePriestTriageV1";
        sealed class TargetVerb:Verb{protected override bool TryCastShot()=>false;}
        internal static HediffDef MarkerDef()
        {
            var d=DefDatabase<HediffDef>.GetNamedSilentFail(MarkerName);
            return d!=null && d.hediffClass==typeof(Hediff_PriestTriage) && d.forceRemoveOnResurrection && (d.comps==null || d.comps.Count==0) && (d.stages==null || d.stages.Count==0)?d:null;
        }
        internal static bool Target(Pawn source,Pawn patient,PriestCastKind kind,int doctrine,bool requireBleed)
        {
            if(kind!=PriestCastKind.Triage && kind!=PriestCastKind.Ward || doctrine<0 || doctrine>3 || !SupportPatientPolicy.Valid(source,patient,SupportPatientMode.Allied))return false;
            if(kind==PriestCastKind.Triage && requireBleed)
            {float bleed=patient.health.hediffSet.BleedRateTotal;if(!SupportWoundHealing.Finite(bleed) || bleed<=0f)return false;}
            if(source==patient)return true;
            int range=kind==PriestCastKind.Triage?20+3*doctrine:20;
            if((source.Position-patient.Position).LengthHorizontalSquared>=range*range || patient.Position.Fogged(source.Map) || !patient.Position.Walkable(source.Map))return false;
            var verb=new TargetVerb{caster=source,verbTracker=new VerbTracker(source),verbProps=new VerbProperties{verbClass=typeof(TargetVerb),range=range,requireLineOfSight=true,
                targetParams=new TargetingParameters{canTargetPawns=true,canTargetSelf=true}}};
            return verb.TryFindShootLineFromTo(source.Position,new LocalTargetInfo(patient),out _);
        }
        static double Score(Pawn patient,PriestCastKind kind)
        {
            if(kind==PriestCastKind.Triage)return patient.health.hediffSet.BleedRateTotal;
            double total=0;var ids=new HashSet<int>();
            foreach(var h in patient.health.hediffSet.hediffs)
            {
                if(h==null || h.pawn!=patient || h.loadID<0 || !ids.Add(h.loadID) || !SupportWoundHealing.Finite(h.Severity))return double.NaN;
                if(h is Hediff_Injury injury && SupportWoundHealing.Eligible(patient,injury))total+=injury.Severity;
            }
            return total;
        }
        internal static PriestDefensiveState Plan(Pawn source,Pawn primary,PriestCastKind kind,int rank,int doctrine,long identity,CareerProviderBinding binding,int tick)
        {
            if(rank<1 || rank>3 || !Target(source,primary,kind,doctrine,true) || kind==PriestCastKind.Triage && MarkerDef()==null)return null;
            var all=source.Map?.mapPawns?.AllPawnsSpawned;if(all==null || all.Count(p=>p==source)!=1 || all.Count(p=>p==primary)!=1)return null;
            var candidates=new List<Tuple<Pawn,double,int>>();var ids=new HashSet<int>();
            foreach(var p in all.ToArray())
            {
                if(p==null || p.thingIDNumber<0 || !ids.Add(p.thingIDNumber))return null;
                if(p==primary || !Target(source,p,kind,doctrine,true))continue;
                double score=Score(p,kind);if(double.IsNaN(score) || double.IsInfinity(score) || score<0)return null;
                candidates.Add(Tuple.Create(p,score,(p.Position-source.Position).LengthHorizontalSquared));
            }
            var fixedPatients=new[]{primary}.Concat(candidates.OrderByDescending(x=>x.Item2).ThenBy(x=>x.Item3).ThenBy(x=>x.Item1.thingIDNumber)
                .Take((kind==PriestCastKind.Triage?rank:3)-1).Select(x=>x.Item1)).ToArray();
            return PriestDefensiveState.Create(source,kind,rank,doctrine,identity,binding,tick,fixedPatients);
        }
        sealed class Entry
        {
            internal readonly Pawn Source;internal readonly PawnCareerArchive Archive;internal readonly PriestCoreExecutionState Core;internal readonly PriestDefensiveState Effect;
            internal readonly PriestVigilState Vigil;
            internal readonly PriestCastReceipt Receipt;internal readonly Game Game;
            internal Entry(Pawn p,PawnCareerArchive a,PriestDefensiveState effect){Source=p;Archive=a;Core=a.PriestCore;Effect=effect;Receipt=Core.ReceiptOrdinary(effect.Kind);Game=Verse.Current.Game;}
            internal Entry(Pawn p,PawnCareerArchive a,PriestVigilState effect){Source=p;Archive=a;Core=a.PriestCore;Vigil=effect;Receipt=Core.ReceiptOrdinary(PriestCastKind.Vigil);Game=Verse.Current.Game;}
            internal int ExpiryTick=>Effect?.ExpiryTick??Vigil.ExpiryTick;
            internal PriestBarrierPool Pool=>Effect?.Pool??Vigil.Pool;
            internal bool Current(object pressure=null)
            {
                if(Vigil!=null)return Game!=null && Game==Verse.Current.Game && Receipt.Same(Core.ReceiptOrdinary(PriestCastKind.Vigil)) && PriestVigilNative.ActiveCurrent(Source,Archive,Vigil,pressure);
                return Game!=null && Game==Verse.Current.Game && Effect!=null && !Effect.Ended && Receipt!=null && Receipt.Status==PriestCoreReceiptStatus.Completed && Receipt.PaidConfirmed
                    && Effect.LifeCurrent
                    && Source!=null && !Source.Destroyed && Source.Spawned && !Source.Dead && !Source.Downed && Source.Map==Receipt.Map
                    && PawnCareerRepository.TryGet(Source)==Archive && Archive.PriestCore==Core && Core.CanonicalDefense(Effect,Receipt)
                    && Receipt.Same(Core.ReceiptOrdinary(Effect.Kind)) && Effect.MatchesCommit(Receipt.Defense,Archive.Binding)
                    && Archive.IsValid && PriestGameplay.Owner(Source).Owner==CareerOwner.Reforge;
            }
        }
        sealed class Bucket
        {
            internal readonly Game Game=Current.Game;internal readonly List<Entry> Entries=new List<Entry>();internal int OverflowUntil=-1;
        }
        static readonly ConditionalWeakTable<Pawn,Bucket> index=new ConditionalWeakTable<Pawn,Bucket>();
        static Bucket BucketFor(Pawn patient)
        {
            if(index.TryGetValue(patient,out var b) && b.Game!=Current.Game){index.Remove(patient);b=null;}
            return b??index.GetValue(patient,_=>new Bucket());
        }
        static void Prune(Bucket b,int now)=>b.Entries.RemoveAll(e=>now>=e.ExpiryTick || !e.Current(e.Vigil?.Pressure));
        internal static void Register(Pawn source,PawnCareerArchive archive,PriestDefensiveState effect)
        {
            if(effect==null || effect.Ended)return;var entry=new Entry(source,archive,effect);if(!entry.Current())return;
            foreach(var patient in effect.Patients)
            {
                if(patient==null)continue;var b=BucketFor(patient);Prune(b,FireboltHitDescriptor.Now);
                if(b.Entries.Any(e=>e.Effect==effect))continue;
                // Overflow refuses the whole local lookup until every affected finite
                // lifetime has elapsed; no silently truncated arbitrary candidate set.
                if(b.Entries.Count>=Limit || b.OverflowUntil>FireboltHitDescriptor.Now)
                {b.OverflowUntil=Math.Max(b.OverflowUntil,Math.Max(effect.ExpiryTick,b.Entries.Count==0?0:b.Entries.Max(e=>e.ExpiryTick)));continue;}
                b.Entries.Add(entry);
            }
        }
        internal static void RegisterVigil(Pawn source,PawnCareerArchive archive,PriestVigilState effect)
        {
            if(effect==null || effect.Ended)return;var entry=new Entry(source,archive,effect);if(!entry.Current())return;
            foreach(var patient in effect.Patients)
            {
                if(patient==null)continue;var b=BucketFor(patient);Prune(b,FireboltHitDescriptor.Now);
                if(b.Entries.Any(e=>e.Vigil==effect))continue;
                if(b.Entries.Count>=Limit || b.OverflowUntil>FireboltHitDescriptor.Now)
                {b.OverflowUntil=Math.Max(b.OverflowUntil,Math.Max(effect.ExpiryTick,b.Entries.Count==0?0:b.Entries.Max(e=>e.ExpiryTick)));continue;}
                b.Entries.Add(entry);
            }
        }
        internal static void Rebind(Pawn source,PawnCareerArchive archive)
        {
            foreach(var effect in new[]{archive?.PriestCore?.TriageEffect,archive?.PriestCore?.WardEffect})
            {if(effect==null || effect.Ended)continue;effect.ReconcileMarkers();Register(source,archive,effect);}
        }
        internal static void Tick(Pawn source,PawnCareerArchive archive)
        {
            foreach(var effect in new[]{archive?.PriestCore?.TriageEffect,archive?.PriestCore?.WardEffect})
            {
                if(effect==null || effect.Ended)continue;var receipt=archive.PriestCore.ReceiptOrdinary(effect.Kind);
                if(receipt?.Status==PriestCoreReceiptStatus.Paid && archive.PriestCore.Pending?.Dispatching==true)continue;
                var e=new Entry(source,archive,effect);if(!e.Current()){effect.Retire();continue;}effect.Observe(FireboltHitDescriptor.Now);
            }
        }
        static Entry[] CurrentFor(Pawn patient)
        {
            if(patient==null || !index.TryGetValue(patient,out var b) || b.Game!=Current.Game)return new Entry[0];
            int now=FireboltHitDescriptor.Now;Prune(b,now);if(now<0 || now<b.OverflowUntil)return new Entry[0];return b.Entries.ToArray();
        }
        internal static bool Suppress(Pawn patient)
        {
            if(Scribe.mode!=LoadSaveMode.Inactive)return false;
            try{foreach(var e in CurrentFor(patient))if(e.Effect?.Kind==PriestCastKind.Triage && e.Current() && e.Effect.Suppresses(patient,FireboltHitDescriptor.Now))return true;}
            catch{/* uncertain native data leaves the original native result intact */}
            return false;
        }
        internal static float Absorb(Pawn patient,float amount,PriestNativeHitScope scope=null)
        {
            if(Scribe.mode!=LoadSaveMode.Inactive || !SupportWoundHealing.Finite(amount) || amount<=0)return amount;
            var entries=CurrentFor(patient).Where(e=>(e.Effect?.Kind==PriestCastKind.Ward && e.Effect.MemberAllowed(patient) || e.Vigil!=null && e.Vigil.MemberAllowed(patient)) && e.Current(scope)).ToArray();if(entries.Length==0 || entries.Length>Limit)return amount;
            var candidates=entries.Select(e=>new PriestBarrierPool.Candidate(e.Pool,e.Source,e.Receipt.Map,e.Receipt.EffectIdentity,e.Archive.Binding,"Priest.tree.v1",()=>e.Current(scope) && (e.Effect==null || e.Effect.MemberAllowed(patient)) && (e.Vigil==null || e.Vigil.MemberAllowed(patient)))).ToArray();
            return PriestBarrierPool.AbsorbOne(candidates,patient,amount,FireboltHitDescriptor.Now).Remainder;
        }
    }
    [HarmonyPatch(typeof(HediffSet),"get_BleedRateTotal")]
    internal static class PriestTriageBleedPatch
    {
        static void Postfix(Pawn ___pawn,ref float __result){if(PriestDefensiveNative.Suppress(___pawn))__result=0f;}
    }
    // One scoped native hit identity. Task4c connects Vigil interruption to this
    // same scope after absorption, including skipped originals and exceptions.
    internal sealed class PriestNativeHitScope
    {
        [ThreadStatic]static List<PriestNativeHitScope> active;
        internal readonly Pawn Patient;internal readonly float OriginalPressure;internal readonly bool Nested;
        internal readonly PriestVigilState Channel;
        internal bool Settled,Closed;
        internal PriestNativeHitScope(Pawn patient,DamageInfo info)
        {
            Patient=patient;OriginalPressure=Harmful(info)?info.Amount:0f;
            if(active==null)active=new List<PriestNativeHitScope>();Nested=active.Any(s=>s.Patient==patient && !s.Closed);active.Add(this);
            if(OriginalPressure>0f)Channel=PriestVigilNative.PressureEnter(patient,this);
        }
        internal static bool Harmful(DamageInfo info)=>info.Def!=null && info.Def.harmsHealth && !info.Def.consideredHelpful && SupportWoundHealing.Finite(info.Amount) && info.Amount>0f;
        internal void Close(){if(Closed)return;Closed=true;PriestVigilNative.PressureClose(Channel,this);active?.Remove(this);}
    }
    [HarmonyPatch(typeof(Pawn),nameof(Pawn.PreApplyDamage))]
    internal static class PriestDefensiveDamagePatch
    {
        [HarmonyPriority(Priority.First)]
        static void Prefix(Pawn __instance,DamageInfo dinfo,out PriestNativeHitScope __state){__state=new PriestNativeHitScope(__instance,dinfo);}
        [HarmonyPriority(Priority.Last)]
        static void Postfix(Pawn __instance,ref DamageInfo dinfo,ref bool absorbed,bool __runOriginal,PriestNativeHitScope __state)
        {
            if(__state==null || __state.Closed || __state.Settled || __state.Nested || __state.Patient!=__instance)return;
            __state.Settled=true;
            if(!__runOriginal || absorbed || __state.OriginalPressure<=0f || !PriestNativeHitScope.Harmful(dinfo))return;
            float remainder=PriestDefensiveNative.Absorb(__instance,dinfo.Amount,__state);
            if(remainder<dinfo.Amount){dinfo.SetAmount(remainder);absorbed=remainder<=0f;}
        }
        [HarmonyPriority(Priority.Last)]
        static Exception Finalizer(Exception __exception,PriestNativeHitScope __state){__state?.Close();return __exception;}
    }
}
#endif
