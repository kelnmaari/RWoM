#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace TorannMagic.Reforge
{
    internal sealed class FireMageAssessmentTicket
    {
        internal readonly FireMageAssessmentState State;
        internal readonly Pawn Pawn;
        internal readonly long Sequence;
        internal FireMageAssessmentTicket(Pawn p,FireMageAssessmentState s){Pawn=p;State=s;Sequence=s.Sequence;}
    }
    internal static class FireMageAssessment
    {
        internal const string JobName="TM_ReforgeFireMageAssessment";
        internal sealed class Binding
        {
            internal Pawn Pawn;
            internal PawnCareerArchive Archive;
            internal FireMageAssessmentState State;
            internal CareerRegistry Registry;
            internal string Mode;
            internal CareerSelector[] Selectors;
            internal bool Starting;
            internal bool Ready
            {
                get
                {
                    State?.RefreshTarget();
                    if(PawnCareerRepository.TryGet(Pawn)!=Archive || !ReferenceEquals(Archive.Assessment,State) || !Archive.IsValid || !State.Matches(Archive) || !State.NotFuture(FireboltHitDescriptor.Now))return false;
                    var d=CareerAuthority.Resolve(Archive,Registry,Mode,Selectors);
                    return d.Owner==CareerOwner.Reforge && d.Reason==CareerAuthorityReason.Ready && d.FamilyId=="InnerFire" && Archive.Ledger.ActiveFamilyId=="InnerFire";
                }
            }
        }
        static readonly ConditionalWeakTable<Pawn,Binding> bindings=new ConditionalWeakTable<Pawn,Binding>();
        internal static bool Bind(Pawn p,FireMageAssessmentState exactState,CareerRegistry registry,string mode,CareerSelector[] selectors)
        {
            if(p==null || exactState==null || bindings.TryGetValue(p,out _))return false;
            var a=PawnCareerRepository.TryGet(p);var b=new Binding {Pawn=p,Archive=a,State=exactState,Registry=registry,Mode=mode,Selectors=selectors?.ToArray()};
            if(a==null || !b.Ready || !exactState.Claim(p,a))return false;
            bindings.Add(p,b);return true;
        }
        internal static void Unbind(Pawn p){if(p!=null)bindings.Remove(p);}
        static Binding Bound(Pawn p)=>p!=null && bindings.TryGetValue(p,out var b) && b.Ready?b:null;
        internal static FireMageAssessmentView View(Pawn p)
        {if(p==null || !bindings.TryGetValue(p,out var b))return null;b.State.RefreshTarget();return new FireMageAssessmentView(b.State);}
        internal static bool CanStart(Pawn p,int kind)
        {
            var b=Bound(p);var d=FireMageAssessmentDescriptor.For(kind);
            return !FireMageNpc.EnemyOnly(p) && b!=null && !b.Starting && !b.State.Active && b.State.Collected==0 && d!=null && d.Prerequisites(b.Archive)
                && FireMageAssessmentDescriptor.SilverAvailable && Actor(p) && Defs(out _);
        }
        static bool Defs(out JobDef def)
        {def=DefDatabase<JobDef>.GetNamedSilentFail(JobName);return def!=null && def.driverClass==typeof(JobDriver_FireMageAssessment) && !def.suspendable;}
        static bool Actor(Pawn p)=>p!=null && p.Spawned && p.IsColonist && !p.IsPrisoner && FireboltHitDescriptor.Living(p) && !p.Downed
            && p.jobs!=null && p.pather!=null && p.carryTracker!=null && p.inventory?.innerContainer!=null && !p.InMentalState;
        static bool SafeCell(Pawn p,IntVec3 cell)=>cell.IsValid && cell.InBounds(p.Map) && cell.Standable(p.Map) && !cell.IsForbidden(p)
            && !cell.GetThingList(p.Map).Any(t=>t is Fire)
            && !GenRadial.RadialDistinctThingsAround(cell,p.Map,5,true).OfType<Pawn>().Any(q=>q!=p && FireboltHitDescriptor.Living(q) && !q.Downed && q.HostileTo(p));
        internal static bool Begin(Pawn p,int kind,IntVec3 cell)
        {
            var b=Bound(p);
            if(b==null || !CanStart(p,kind) || !SafeCell(p,cell) || !p.CanReserveAndReach(cell,PathEndMode.OnCell,Danger.Some))return false;
            // Read-only bundle planning occurs before committing an attempt or interrupting a job.
            if(!Bundle(p,FireMageAssessmentDescriptor.For(kind).Silver,0,out var targets,out var counts))return false;
            b.Starting=true;
            try
            {
                if(!b.State.Start(kind,p.Map,cell))return false;
                return StartJob(b,targets,counts);
            }
            finally{b.Starting=false;}
        }
        internal static bool Resume(Pawn p)
        {
            var b=Bound(p);var s=b?.State;
            if(FireMageNpc.EnemyOnly(p) || b==null || b.Starting || s==null || !s.Active || s.Phase==FireMageAssessmentPhase.Committing || !Actor(p)
                || p.Map!=s.Map || !SafeCell(p,s.Cell) || !p.CanReserveAndReach(s.Cell,PathEndMode.OnCell,Danger.Some))return false;
            if(p.jobs.curDriver is JobDriver_FireMageAssessment current && current.Attempt==s.Sequence)return false;
            var targets=new List<LocalTargetInfo>();var counts=new List<int>();
            if(!s.Paid && !Bundle(p,FireMageAssessmentDescriptor.For(s.Kind).Silver-s.Collected,s.Collected,out targets,out counts))return false;
            b.Starting=true;try{return StartJob(b,targets,counts);}finally{b.Starting=false;}
        }
        static bool Bundle(Pawn p,int needed,int claimed,out List<LocalTargetInfo> targets,out List<int> counts)
        {
            targets=new List<LocalTargetInfo>();counts=new List<int>();
            int inventory=p.inventory?.innerContainer.Where(t=>t.def==ThingDefOf.Silver && !t.Destroyed).Sum(t=>t.stackCount)??0;
            needed-=Math.Min(needed,Math.Max(0,inventory-claimed));
            var carrying=p.carryTracker?.CarriedThing;
            if(carrying!=null){if(carrying.def!=ThingDefOf.Silver)return false;needed-=Math.Min(needed,carrying.stackCount);}
            if(needed<=0)return true;
            foreach(var t in p.Map.listerThings.ThingsOfDef(ThingDefOf.Silver).Where(t=>t.Spawned && !t.Destroyed && !t.IsForbidden(p)
                && p.CanReserveAndReach(t,PathEndMode.ClosestTouch,Danger.Some)).OrderBy(t=>p.Position.DistanceToSquared(t.Position)).ThenBy(t=>t.thingIDNumber))
            {
                int amount=Math.Min(needed,t.stackCount);if(amount<=0)continue;
                targets.Add(t);counts.Add(amount);needed-=amount;if(needed==0)return true;
            }
            return false;
        }
        static bool StartJob(Binding b,List<LocalTargetInfo> targets,List<int> counts)
        {
            if(!b.Ready || !Defs(out var def))return false;
            var p=b.Pawn;var job=JobMaker.MakeJob(def,b.State.Cell);job.targetQueueB=targets;job.countQueue=counts;job.playerForced=true;
            p.jobs.StartJob(job,JobCondition.InterruptForced,resumeCurJobAfterwards:false);
            return p.CurJob==job && p.jobs.curDriver is JobDriver_FireMageAssessment driver && driver.Bind(b.State.Sequence);
        }
        internal static bool Validate(JobDriver_FireMageAssessment driver)
        {
            var p=driver?.pawn;var b=Bound(p);var s=b?.State;
            return b!=null && s!=null && s.Active && s.Phase!=FireMageAssessmentPhase.Committing && driver.Attempt==s.Sequence && !driver.ended
                && Actor(p) && p.Map==s.Map && p.CurJob==driver.job && p.jobs.curDriver==driver && driver.job.targetA.Cell==s.Cell
                && Defs(out var def) && driver.job.def==def && SafeCell(p,s.Cell);
        }
        internal static bool Initial(JobDriver_FireMageAssessment driver)
        {
            var s=Bound(driver?.pawn)?.State;
            return s!=null && s.Active && driver.job?.def?.defName==JobName && driver.job.targetA.Cell==s.Cell && driver.job.def.driverClass==typeof(JobDriver_FireMageAssessment)
                && driver.Bind(s.Sequence);
        }
        internal static bool Paid(JobDriver_FireMageAssessment driver)=>Validate(driver) && Bound(driver.pawn).State.Paid;
        internal static bool HasInventoryInputs(JobDriver_FireMageAssessment driver)
        {
            if(!Validate(driver))return false;
            var s=Bound(driver.pawn).State;
            return s.Collected>=FireMageAssessmentDescriptor.For(s.Kind).Silver || (driver.pawn.inventory?.innerContainer.Where(t=>t.def==ThingDefOf.Silver && !t.Destroyed).Sum(t=>t.stackCount)??0)>s.Collected;
        }
        internal static bool Deposit(JobDriver_FireMageAssessment driver)
        {
            if(!Validate(driver))return false;
            var s=Bound(driver.pawn).State;
            if(s.Paid)return true;
            int moved=s.ClaimInventory(driver.pawn)+s.Deliver(driver.pawn);
            if(s.Collected==FireMageAssessmentDescriptor.For(s.Kind).Silver)return s.Commit(driver.pawn);
            return moved>0;
        }
        internal static void Work(JobDriver_FireMageAssessment driver,int delta,int entryTick)
        {
            if(!Validate(driver) || driver.CurToilIndex!=JobDriver_FireMageAssessment.WorkIndex || driver.pawn.Position!=Bound(driver.pawn).State.Cell
                || driver.pawn.pather.Moving || driver.pawn.GetPosture()!=PawnPosture.Standing || driver.pawn.stances?.stunner?.Stunned==true
                || !Paid(driver) || delta<=0 || delta>60000)return;
            int now=FireboltHitDescriptor.Now;
            if(now<delta-1 || now==int.MaxValue || entryTick<0 || now<entryTick)return;
            var b=Bound(driver.pawn);var s=b.State;
            s.ObserveWork(Math.Max(now-delta+1,Math.Max(entryTick,s.PaidTick)),now+1);
            if(s.Complete(b.Archive.Ledger) && driver.pawn.CurJob==driver.job)driver.EndJobWith(JobCondition.Succeeded);
        }
        internal static float Progress(Pawn p)
        {var s=Bound(p)?.State;return s==null?0:(float)s.Worked/FireMageAssessmentDescriptor.For(s.Kind).Work;}
        internal static void Abandon(Pawn p)
        {
            if(p==null || !bindings.TryGetValue(p,out var b))return;
            b.State.Abandon(p);
            if(p.jobs?.curDriver is JobDriver_FireMageAssessment d && d.Attempt==b.State.Sequence)d.EndJobWith(JobCondition.InterruptForced);
        }
        internal static void Lost(Pawn p){Abandon(p);Unbind(p);}
        internal static void Died(Pawn p)
        {
            if(p?.Dead!=true)return;
            var a=PawnCareerRepository.TryGet(p);var s=a?.Assessment;
            if(s?.Matches(a)==true)s.ConfirmDeath(p);
        }
        internal static FireMageAssessmentTicket Capture(Pawn p)
        {var s=Bound(p)?.State;return !FireMageNpc.EnemyOnly(p) && s?.Phase==FireMageAssessmentPhase.Paid?new FireMageAssessmentTicket(p,s):null;}
        static Binding Ticket(FireMageAssessmentTicket ticket)
        {
            var b=Bound(ticket?.Pawn);
            return b!=null && ReferenceEquals(b.State,ticket.State) && b.State.Sequence==ticket.Sequence && b.State.Phase==FireMageAssessmentPhase.Paid?b:null;
        }
        internal static bool SuppressContribution(Pawn p)=>Capture(p)!=null;
        // Hook after actual source state preparation, BEFORE native job-start callbacks.
        internal static void AuraPrepared(Pawn p,long generation)
        {
            var b=Bound(p);var native=b?.Archive.InnerFireSource;
            if(b?.State.Phase==FireMageAssessmentPhase.Paid && p.Map==b.State.Map && native?.Phase==InnerFireSourcePhase.Preparing && native.Generation==generation
                && native.StartTick>=b.State.PaidTick && native.Owns(p))b.State.AuraPrepared(generation);
        }
        // Hook after Complete has unwound its actual native activation transaction.
        internal static void AuraCommitted(Pawn p,long generation)
        {
            var b=Bound(p);var native=b?.Archive.InnerFireSource;
            if(b?.State.Phase==FireMageAssessmentPhase.Paid && p.Map==b.State.Map && native?.Phase==InnerFireSourcePhase.Active && native.Generation==generation
                && native.Owns(p) && native.StartTick>=b.State.PaidTick && InnerFireUpkeep.Installed(p))b.State.AuraCommitted(generation);
        }
        internal static void AuraMemberFinalized(Pawn p,Hediff_InnerFireRecipient h)
        {
            var b=Bound(p);
            if(b?.State.Phase!=FireMageAssessmentPhase.Paid || p.Map!=b.State.Map || h?.Descriptor?.Source!=p || !InnerFireAura.Active(h))return;
            b.State.Member(h.Descriptor.Generation,h.pawn.GetUniqueLoadID());
        }
        internal static void FirebreakCommitted(FireMageAssessmentTicket ticket,CastExecutionState receipt,FirebreakProtection.PreparedFirebreak plan)
        {
            var b=Ticket(ticket);var p=b?.Pawn;var s=b?.State;
            if(b==null || p.Map!=s.Map || plan==null || plan.Caster!=p || plan.Map!=p.Map || plan.Tick!=FireboltHitDescriptor.Now || plan.Tick<s.PaidTick
                || !ReferenceEquals(b.Archive.FirebreakCast,receipt) || receipt.Status!=CastExecutionStatus.Completed || !receipt.Matches(b.Archive.Binding))return;
            var cells=plan.CopyCells();
            if(cells.Any(c=>!FirebreakProtection.IsProtected(p.Map,c,plan.Tick)))return;
            bool ally=p.Map.mapPawns?.AllPawnsSpawned.Any(q=>q!=p && cells.Contains(q.Position) && InnerFireAura.Eligible(p,q))==true;
            bool pair=s.ProtectedPair.Count==2 && s.ProtectedPair.All(id=>p.Map.mapPawns.AllPawnsSpawned.Any(q=>q.GetUniqueLoadID()==id && cells.Contains(q.Position)
                && q.health.hediffSet.hediffs.OfType<Hediff_InnerFireRecipient>().Any(h=>h.Descriptor?.Source==p && h.Descriptor.Generation==s.AuraGeneration && InnerFireAura.Active(h))));
            s.Firebreak(receipt.Sequence,cells,pair,ally);s.Complete(b.Archive.Ledger);
        }
        internal static void ResearchAccepted(FireMageAssessmentTicket ticket,Pawn recipient,Hediff_InnerFireRecipient effect,int start,int end,string project)
        {
            var b=Ticket(ticket);
            if(b==null || b.Pawn.Map!=b.State.Map || recipient==null || recipient==b.Pawn || effect?.pawn!=recipient || effect.Descriptor?.Source!=b.Pawn
                || !InnerFireAura.Active(effect) || effect.Descriptor.Application<b.State.PaidTick || !ProgressionLedger.Key(project))return;
            b.State.Research(effect.Descriptor.Generation,recipient.GetUniqueLoadID(),Math.Max(start,Math.Max(effect.Descriptor.Application,b.State.PaidTick)),end);
            b.State.Complete(b.Archive.Ledger);
        }
    }
    // SetDead is the engine's irreversible transition, including deaths outside Pawn.Kill.
    [HarmonyPatch(typeof(Pawn_HealthTracker),nameof(Pawn_HealthTracker.SetDead))]
    internal static class FireMageAssessmentDeadPatch
    {
        [HarmonyPriority(PatientLifeNative.CapturePriority)]
        static void Prefix(Pawn ___pawn,out PatientLifeNative.Frame __state)=>__state=PatientLifeNative.Begin(___pawn,false);
        [HarmonyPriority(PatientLifeNative.CapturePriority)]
        static void Postfix(Pawn ___pawn,PatientLifeNative.Frame __state){PatientLifeNative.Confirm(__state);FireMageAssessment.Died(___pawn);}
        [HarmonyPriority(PatientLifeNative.SettlePriority)]
        static Exception Finalizer(Exception __exception,PatientLifeNative.Frame __state){PatientLifeNative.EndDeath(__state,__exception);return __exception;}
    }
    // Kill's confirmed postcondition also covers a caller compiled before the small SetDead body was patched.
    [HarmonyPatch(typeof(Pawn),nameof(Pawn.Kill))]
    internal static class FireMageAssessmentKilledPatch
    {
        [HarmonyPriority(PatientLifeNative.CapturePriority)]
        static void Prefix(Pawn __instance,out PatientLifeNative.Frame __state)=>__state=PatientLifeNative.Begin(__instance,true);
        [HarmonyPriority(PatientLifeNative.SettlePriority)]
        static void Postfix(Pawn __instance,PatientLifeNative.Frame __state){PatientLifeNative.EndKill(__state,null);FireMageAssessment.Died(__instance);}
        [HarmonyPriority(PatientLifeNative.SettlePriority)]
        static Exception Finalizer(Exception __exception,PatientLifeNative.Frame __state){if(__exception!=null)PatientLifeNative.EndKill(__state,__exception);return __exception;}
    }
}
#endif
