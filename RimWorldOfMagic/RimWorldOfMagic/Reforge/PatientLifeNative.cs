#if RW17
using System;
using HarmonyLib;
using RimWorld;
using Verse;
namespace TorannMagic.Reforge
{
    // Only native boundaries and explicit admission write this producer. Every
    // observer error refuses authority while leaving native health work runnable.
    internal static class PatientLifeNative
    {
        internal const int CapturePriority=Priority.First+100,SettlePriority=Priority.Last-100;
        internal sealed class Frame
        {internal Pawn Pawn;internal PatientLifeState State;internal bool WasAlive,Closed,Entered;}
        internal static Frame Begin(Pawn p,bool kill)
        {
            var f=new Frame{Pawn=p};
            try{
                f.WasAlive=p!=null && !p.Dead;
                var s=PatientLifeRepository.State(p);
                if(s==null && f.WasAlive){PatientLifeRepository.ObserveLiving(p);s=PatientLifeRepository.State(p);}
                f.State=s;if(s==null || !s.Valid)return f;
                if(s.Status==PatientLifeStatus.Resurrecting){s.Reject();return f;}
                // Direct SetDead has its own durable completion window. Count
                // even duplicate dead invocations before any later callbacks.
                if(!kill){if(s.deathDepth>=32){s.Reject();return f;}s.deathDepth++;f.Entered=true;}
                if(!f.WasAlive && !kill)return f;
                if(s.candidate && !s.candidateReady){s.Reject();return f;}
                if(f.WasAlive && !s.candidate){
                    if(s.Status!=PatientLifeStatus.Living || s.patient!=p){s.Reject();return f;}
                    s.candidate=true;s.candidateReady=false;s.transitionCommitted=true;s.phase=(int)PatientLifeStatus.DeathPending;
                    s.candidateOwned=PatientResurrectionPolicy.Owned(p);s.candidateRefusal=PatientResurrectionPolicy.Refusal(p,null);
                    if(!s.Valid)return f;s.candidateReady=true;
                }
                if(kill){if(s.killDepth>=32){s.Reject();return f;}s.killDepth++;f.Entered=true;}
                s.transitionCommitted=true;
            }catch{PatientLifeRepository.Reject(p);}
            return f;
        }
        static void Cleanup(Pawn p)
        {
            // Retirement precedes optional cleanup; no Owner() recursion and no
            // alternate fee engine. Existing exact reservation owns settlement.
            try{PriestVigilNative.Retire(p);}catch{}
            try{PawnCareerRepository.TryGet(p)?.PriestCore?.Retire();}catch{}
        }
        internal static void Confirm(Frame f)
        {
            if(f==null)return;
            try{
                var s=f.State;var p=f.Pawn;if(s==null || !f.WasAlive || p==null || !p.Dead)return;
                if(!s.Valid){Cleanup(p);return;}
                if(s.Status==PatientLifeStatus.Dead && s.deathCommitted && s.deathGeneration==s.generation)return;
                if(!s.candidate || !s.candidateReady || s.Status!=PatientLifeStatus.DeathPending){s.Reject();Cleanup(p);return;}
                if(!s.Advance(false)){Cleanup(p);return;}
                s.deathCommitted=true;s.deathGeneration=s.generation;s.deathEvent=s.eventSequence;
                s.ownedAtDeath=s.candidateOwned;s.resurrectionRefusal=s.candidateRefusal;
                s.bodyBound=false;s.corpse=null;s.corpseId=-1;s.corpseLoadId="None";s.settled=false;s.consumed=false;
                s.candidate=s.candidateReady=false;s.phase=(int)PatientLifeStatus.Dead;s.transitionCommitted=s.killDepth>0;
                Cleanup(p);
            }catch{PatientLifeRepository.Reject(f.Pawn);Cleanup(f.Pawn);}
        }
        internal static void EndDeath(Frame f,Exception error)
        {
            if(f==null)return;
            if(f.Closed){if(error!=null)PatientLifeRepository.Reject(f.Pawn);return;}f.Closed=true;
            try{
                Confirm(f);var s=f.State;if(s==null)return;
                if(f.Entered && s.deathDepth>0)s.deathDepth--;
                if(error!=null){s.Reject();return;}if(!s.Valid || s.deathDepth!=0 || s.killDepth!=0)return;
                if(s.candidate && f.Pawn!=null && !f.Pawn.Dead){s.candidate=s.candidateReady=false;s.phase=(int)PatientLifeStatus.Living;s.transitionCommitted=false;}
                // A nested MakeCorpse may bind the exact body, but only this
                // successful outer finalizer can certify completed callbacks.
                if(!s.InFlight && s.Status==PatientLifeStatus.Dead && !s.consumed && !f.Pawn.health.isBeingKilled && s.BodyExact(f.Pawn,s.corpse))s.settled=true;
            }catch{PatientLifeRepository.Reject(f.Pawn);}
        }
        internal static void EndKill(Frame f,Exception error)
        {
            if(f==null)return;
            if(f.Closed){if(error!=null)PatientLifeRepository.Reject(f.Pawn);return;}f.Closed=true;
            try{
                Confirm(f);var s=f.State;if(s==null)return;
                if(f.Entered && s.killDepth>0)s.killDepth--;
                if(error!=null){s.Reject();return;}if(!s.Valid || s.killDepth!=0)return;
                // A skipped nested Kill may return while the enclosing direct
                // SetDead has only captured its candidate, not mutated health.
                s.transitionCommitted=s.candidate && s.deathDepth!=0;
                if(s.InFlight)return;
                if(s.candidate && !f.Pawn.Dead){s.candidate=s.candidateReady=false;s.phase=(int)PatientLifeStatus.Living;return;}
                if(s.Status!=PatientLifeStatus.Dead)return;
                // Native Kill catches some exceptions and leaves isBeingKilled.
                // A returned method is not sufficient proof of settled actions.
                if(f.Pawn.health.isBeingKilled || !s.BodyExact(f.Pawn,s.corpse)){s.LoseBody();return;}
                s.settled=true;
            }catch{PatientLifeRepository.Reject(f.Pawn);}
        }
        internal static Frame BeginCorpse(Pawn p)
        {
            var f=new Frame{Pawn=p,State=PatientLifeRepository.State(p)};
            try{if(f.State?.Valid==true && p.Dead && f.State.Status==PatientLifeStatus.Dead && f.State.deathCommitted && !f.State.consumed){f.Entered=true;f.State.transitionCommitted=true;}}
            catch{PatientLifeRepository.Reject(p);}return f;
        }
        internal static void EndCorpse(Frame f,Corpse result,Exception error)
        {
            if(f==null)return;if(f.Closed){if(error!=null)PatientLifeRepository.Reject(f.Pawn);return;}f.Closed=true;
            try{
                var s=f.State;if(s==null || !f.Entered)return;
                if(error!=null){s.Reject();return;}
                s.transitionCommitted=s.killDepth>0;
                if(!s.Valid || s.Status!=PatientLifeStatus.Dead || !f.Pawn.Dead || s.consumed)return;
                if(s.bodyBound){if(!s.BodyExact(f.Pawn,result))s.LoseBody();return;}
                if(result==null || result.GetType()!=typeof(Corpse) || result.Destroyed || result.InnerPawn!=f.Pawn || f.Pawn.Corpse!=result || result.thingIDNumber<0){s.LoseBody();return;}
                s.bodyBound=true;s.corpse=result;s.corpseId=result.thingIDNumber;s.corpseLoadId=result.GetUniqueLoadID();s.settled=!s.InFlight;
            }catch{PatientLifeRepository.Reject(f.Pawn);}
        }
        internal static Frame BeginResurrection(Pawn p)
        {
            var f=new Frame{Pawn=p,State=PatientLifeRepository.State(p)};
            try{
                f.WasAlive=p!=null && !p.Dead;
                var s=f.State;if(s==null || !s.Valid || f.WasAlive)return f;
                // Missing/inlined chronology inside an outer death callback is
                // ambiguous. Never synthesize a successful intermediate life.
                s.settled=false;s.consumed|=s.deathCommitted;
                if(s.Status!=PatientLifeStatus.Dead || s.InFlight){s.Reject();return f;}
                s.phase=(int)PatientLifeStatus.Resurrecting;s.transitionCommitted=true;f.Entered=true;
            }catch{PatientLifeRepository.Reject(p);}return f;
        }
        internal static void EndResurrection(Frame f,Exception error)
        {
            if(f==null)return;if(f.Closed){if(error!=null)PatientLifeRepository.Reject(f.Pawn);return;}f.Closed=true;
            try{
                var s=f.State;if(s==null)return;if(error!=null){s.Reject();return;}
                if(!f.Entered)return;
                if(!s.Valid || s.Status!=PatientLifeStatus.Resurrecting || f.Pawn.Dead || !s.Advance(true)){s.Reject();return;}
                s.phase=(int)PatientLifeStatus.Living;s.transitionCommitted=false;s.candidate=false;s.corpse=null;
            }catch{PatientLifeRepository.Reject(f.Pawn);}
        }
    }
    [HarmonyPatch(typeof(Pawn),nameof(Pawn.MakeCorpse),new Type[]{typeof(Building_Grave),typeof(bool),typeof(float)})]
    internal static class PatientLifeMakeCorpsePatch
    {
        [HarmonyPriority(PatientLifeNative.CapturePriority)]static void Prefix(Pawn __instance,out PatientLifeNative.Frame __state)=>__state=PatientLifeNative.BeginCorpse(__instance);
        [HarmonyPriority(PatientLifeNative.SettlePriority)]static void Postfix(Corpse __result,PatientLifeNative.Frame __state)=>PatientLifeNative.EndCorpse(__state,__result,null);
        [HarmonyPriority(PatientLifeNative.SettlePriority)]static Exception Finalizer(Exception __exception,PatientLifeNative.Frame __state){if(__exception!=null)PatientLifeNative.EndCorpse(__state,null,__exception);return __exception;}
    }
    [HarmonyPatch(typeof(Pawn_HealthTracker),nameof(Pawn_HealthTracker.Notify_Resurrected))]
    internal static class PatientLifeResurrectedPatch
    {
        [HarmonyPriority(PatientLifeNative.CapturePriority)]static void Prefix(Pawn ___pawn,out PatientLifeNative.Frame __state)=>__state=PatientLifeNative.BeginResurrection(___pawn);
        [HarmonyPriority(PatientLifeNative.SettlePriority)]static void Postfix(PatientLifeNative.Frame __state)=>PatientLifeNative.EndResurrection(__state,null);
        [HarmonyPriority(PatientLifeNative.SettlePriority)]static Exception Finalizer(Exception __exception,PatientLifeNative.Frame __state){if(__exception!=null)PatientLifeNative.EndResurrection(__state,__exception);return __exception;}
    }
}
#endif
