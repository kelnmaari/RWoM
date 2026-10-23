#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    internal static class CrownCast
    {
        internal sealed class Evidence
        {
            readonly CareerRegistry registry;readonly string mode;readonly CareerSelector[] selectors;
            internal Evidence(CareerRegistry r,string m,CareerSelector[] s){registry=r;mode=m;selectors=s?.ToArray();}
            internal bool Resolve(Pawn p,PawnCareerArchive a)
            {
                if(p==null || a==null || !a.IsValid || a.OriginalPawnId!=p.GetUniqueLoadID())return false;
                var owner=CareerAuthority.Resolve(a,registry,mode,selectors);
                return owner.Owner==CareerOwner.Reforge && owner.Reason==CareerAuthorityReason.Ready && owner.FamilyId=="InnerFire"
                    && a.Ledger.ActiveFamilyId=="InnerFire" && a.Ledger.GetFamily("InnerFire").Build.Rank("Ultimate")==1;
            }
        }
        sealed class Runtime
        {
            internal Pawn Pawn;internal PawnCareerArchive Archive;internal CrownState State;internal Need_Mana Need;
            internal CompAbilityUserMagic Comp;internal Evidence Evidence;internal ResourceDiscipline.Revision Revision;
            internal bool Working;
        }
        static readonly ConditionalWeakTable<Pawn,Runtime> owners=new ConditionalWeakTable<Pawn,Runtime>();
        // Map membership is unsaved; only a trusted rebind can restore a live corridor owner.
        static readonly ConditionalWeakTable<Map,List<WeakReference>> maps=new ConditionalWeakTable<Map,List<WeakReference>>();
        internal static bool Finite(float n)=>!float.IsNaN(n) && !float.IsInfinity(n);
        static bool Actor(Pawn p)=>FireboltHitDescriptor.Living(p) && !p.Downed && !p.IsPrisoner && !p.IsSlave && p.thingIDNumber>0 && p.Faction!=null
            && p.RaceProps?.Humanlike==true && p.ageTracker!=null && p.ageTracker.AgeBiologicalYears>=13
            && p.jobs!=null && p.pather!=null && !p.pather.Moving && p.GetPosture()==PawnPosture.Standing
            && p.stances!=null && !p.stances.stunner.Stunned && !p.stances.curStance.StanceBusy;
        internal static bool Geometry(Pawn p,IntVec3 center,int axis)=>p?.Map!=null && axis>=0 && axis<=1 && center.y==0
            && center.InBounds(p.Map) && !center.Fogged(p.Map) && p.Position.DistanceToSquared(center)<=28*28
            && GenSight.LineOfSight(p.Position,center,p.Map,true) && FireMageTargeting.Allows(p,center,28f,true,true);
        internal static IntVec3[] Circle(Map map,IntVec3 center)
        {var cells=new List<IntVec3>();for(int x=-5;x<=5;x++)for(int z=-5;z<=5;z++){var c=center+new IntVec3(x,0,z);if(x*x+z*z<=25 && c.InBounds(map))cells.Add(c);}return cells.ToArray();}
        internal static bool Corridor(CrownState s,IntVec3 c)=>c.y==0 && c.DistanceToSquared(s.Center)<=25
            && (s.Axis==0 ? Math.Abs(c.x-s.Center.x)<=1 : Math.Abs(c.z-s.Center.z)<=1);
        internal static IntVec3[] Preview(Map map,IntVec3 center,int axis,bool corridor)
            =>Circle(map,center).Where(c=>!corridor || (axis==0?Math.Abs(c.x-center.x)<=1:Math.Abs(c.z-center.z)<=1)).ToArray();
        static bool Defs(out JobDef job,out DamageDef damage)
        {
            job=DefDatabase<JobDef>.GetNamedSilentFail("TM_ReforgeCrown");damage=DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeCrownDamage");
            return job!=null && job.driverClass==typeof(JobDriver_CastCrown) && !job.suspendable
                && damage!=null && damage.workerClass==typeof(DamageWorker_Crown) && !damage.isExplosive;
        }
        static bool Native(Pawn p,Need_Mana n,CompAbilityUserMagic c)=>p?.needs?.TryGetNeed<Need_Mana>()==n && n!=null && n.GetType()==typeof(Need_Mana)
            && c!=null && c.parent==p && InnerFireSourceCast.Comp(p)==c && p.GetCompAbilityUserMagic()==c && p.AllComps.Contains(c)
            && Finite(n.CurLevel) && n.CurLevel>=0f && Finite(n.MaxLevel) && n.MaxLevel>0f && Finite(2f*c.maxMP) && n.CurLevel<=2f*c.maxMP;
        static bool HeldFrame(Runtime r)=>Native(r.Pawn,r.Need,r.Comp) && r.Need.MaxLevel==r.State.Nominal && 2f*r.Comp.maxMP==r.State.Storage && r.Need.CurLevel>=r.State.Cost;
        static bool ReservationRevisionCurrent(Runtime r)
        {
            if(ResourceDiscipline.Current(r.Pawn,r.Revision))return true;
            // Saturation may publish a new rank revision without changing the held native frame.
            // Only a completed trusted resolver can supply its successor; an unresolved rank change refuses.
            if(!HeldFrame(r) || !ResourceDiscipline.TryGetRevision(r.Pawn,out var current))return false;
            r.Revision=current;return true;
        }
        static bool Current(Runtime r)=>r!=null && PawnCareerRepository.TryGet(r.Pawn)==r.Archive && r.Archive.Crown==r.State && r.State.Owns(r.Pawn)
            && r.State.Matches(r.Archive.Binding) && r.Evidence.Resolve(r.Pawn,r.Archive) && Native(r.Pawn,r.Need,r.Comp);
        static void Install(Runtime r)
        {owners.Remove(r.Pawn);owners.Add(r.Pawn,r);if(!maps.TryGetValue(r.State.Map,out var list)){list=new List<WeakReference>();maps.Add(r.State.Map,list);}list.RemoveAll(w=>!w.IsAlive || w.Target is Runtime old && old.Pawn==r.Pawn);list.Add(new WeakReference(r));}
        internal static void Forget(Pawn p){if(p!=null)owners.Remove(p);}
        internal static bool Begin(Pawn p,IntVec3 center,int axis,long generation,CareerRegistry registry,string mode,CareerSelector[] selectors)
        {
            if(p==null || InnerFireUpkeep.Busy(p) || !PaidCastDispatch.TryEnter(p))return false;
            CrownState state=null;
            try
            {
                var a=PawnCareerRepository.TryGet(p);var e=new Evidence(registry,mode,selectors);int now=FireboltHitDescriptor.Now;
                if(!Actor(p) || !e.Resolve(p,a) || !Geometry(p,center,axis) || !a.CanPrepareCrown(generation,now) || !Defs(out var def,out _)
                    || !ResourceDiscipline.TryGetRevision(p,out var revision))return false;
                var n=p.needs.TryGetNeed<Need_Mana>();var c=InnerFireSourceCast.Comp(p);float nominal=n.MaxLevel,cost=.6f*nominal;
                if(!Native(p,n,c) || !Finite(cost) || cost<=0f || n.CurLevel<cost || n.CurLevel-cost>=n.CurLevel || n.CurLevel-.06f*nominal>=n.CurLevel)return false;
                var j=JobMaker.MakeJob(def,center);state=CrownState.Create(p,j,generation,a.Binding,now,center,axis,nominal,2f*c.maxMP);
                a.PrepareCrown(state);Install(new Runtime {Pawn=p,Archive=a,State=state,Need=n,Comp=c,Evidence=e,Revision=revision});
                p.jobs.StartJob(j,JobCondition.InterruptForced,resumeCurJobAfterwards:false);
                if(p.CurJob!=j || !(p.jobs.curDriver is JobDriver_CastCrown d) || !d.Bind(generation,e)){Cancel(p);return false;}
                return true;
            }
            catch {if(state!=null)Cancel(p);return false;}
            finally{PaidCastDispatch.Exit(p);}
        }
        // Returns the exact hold token as well as its amount, so cancel/replace cannot validate an old payment.
        internal static bool PaymentReady(Pawn p,Need_Mana n,out CrownState token,out float held)
        {
            token=null;held=0f;var s=PawnCareerRepository.TryGet(p)?.Crown;
            if(s==null || s.Phase!=CrownPhase.Preparing)return true;
            if(!owners.TryGetValue(p,out var r) || r.State!=s || r.Need!=n || !Current(r) || !HeldFrame(r))return false;
            token=s;held=s.Cost;return true;
        }
        internal static float HeldFor(Pawn p)=>PawnCareerRepository.TryGet(p)?.Crown?.Phase==CrownPhase.Preparing ? PawnCareerRepository.TryGet(p).Crown.Cost:0f;
        internal static bool PaymentCurrent(Pawn p,Need_Mana n,CrownState token,float held)
            =>PaymentReady(p,n,out var current,out float amount) && ReferenceEquals(token,current) && held==amount;
        // This path deliberately does not demand a resource revision: it runs inside the resource resolver,
        // after that owner's exact snapshot check, or in a native unavoidable debit before any callback.
        static bool Settle(Runtime r,string reason)
        {
            var s=r.State;if(s.Phase!=CrownPhase.Preparing)return true;
            if(!HeldFrame(r) || !s.Matches(r.Archive.Binding) || PawnCareerRepository.TryGet(r.Pawn)!=r.Archive || r.Archive.Crown!=s)
            {s.Fault("MissingExactNativeReservation:"+reason);return false;}
            int now=FireboltHitDescriptor.Now;if(now< s.StartTick || now>int.MaxValue-6000){s.Fault("InvalidCancellationClock");return false;}
            float before=r.Need.CurLevel;s.Cancel(now,reason);
            if(!r.Need.TryCrownDebit(r.Comp,before,s.Fee)){s.Fault("CancellationDebitFailed");return false;}return true;
        }
        internal static void Cancel(Pawn p)
        {
            if(p==null)return;
            if(owners.TryGetValue(p,out var r)) {if(r.State.Phase==CrownPhase.Preparing)Settle(r,"Interrupted");else r.State.End("InterruptedAfterCommit");}
            else {var s=PawnCareerRepository.TryGet(p)?.Crown;if(s?.Phase==CrownPhase.Active)s.End("UnboundOwnerInterrupted");else if(s?.Phase==CrownPhase.Preparing)CancelLoaded(p);}
        }
        internal static void Withdraw(Pawn p){Cancel(p);Forget(p);}
        internal static bool CancelLoaded(Pawn p)
        {
            var a=PawnCareerRepository.TryGet(p);var s=a?.Crown;
            if(s?.Phase!=CrownPhase.Preparing || !a.IsValid || !s.Matches(a.Binding) || !s.Owns(p)
                || !ResourceDiscipline.TryGetRevision(p,out var revision))return false;
            var r=new Runtime {Pawn=p,Archive=a,State=s,Need=p.needs?.TryGetNeed<Need_Mana>(),Comp=InnerFireSourceCast.Comp(p),Revision=revision};
            return Settle(r,"LoadedPreparationNotResumed");
        }
        internal static bool BeforeCapacityChange(Pawn p,Need_Mana n,CompAbilityUserMagic c,float nominal,float storage)
        {
            if(p==null || !owners.TryGetValue(p,out var r) || r.State.Phase!=CrownPhase.Preparing)return true;
            if(r.Need!=n || r.Comp!=c){r.State.Fault("CapacityIdentityChanged");return false;}
            return nominal==r.State.Nominal && storage==r.State.Storage || Settle(r,"CapacityChanged");
        }
        internal static float BeforeNativeReduction(Pawn p,Need_Mana n,float before,float requested)
        {
            float delta=requested-before;
            if(delta>=0f || p==null || !owners.TryGetValue(p,out var r) || r.State.Phase!=CrownPhase.Preparing)return requested;
            if(r.Need!=n){r.State.Fault("NeedIdentityChanged");return requested;}
            if(requested<r.State.Cost && Settle(r,"NativeReductionCrossedHold"))return n.CurLevel+delta;
            return requested;
        }
        internal static float BeforeNativeDebit(Pawn p,Need_Mana n,float before,float debit)
        {
            if(debit>0f && p!=null && owners.TryGetValue(p,out var r) && r.State.Phase==CrownPhase.Preparing && r.Need==n
                && before-debit<r.State.Cost && Settle(r,"NativeReductionCrossedHold"))return n.CurLevel-debit;
            return before-debit;
        }
        internal static void CancelDriver(JobDriver_CastCrown d)
        {var s=PawnCareerRepository.TryGet(d.pawn)?.Crown;if(s!=null && s.Owns(d.pawn,d.job,d.Generation)){if(owners.TryGetValue(d.pawn,out _))Cancel(d.pawn);else CancelLoaded(d.pawn);}}
        internal static bool AllowNeedTick(Pawn p)
        {
            var s=PawnCareerRepository.TryGet(p)?.Crown;
            // Bootstrap reconstructs resources and then this hold before needs/jobs can advance.
            if(s==null || s.Terminal)return true;
            if(!owners.TryGetValue(p,out var r) || r.State!=s)return false;
            if(!Current(r)){if(s.Phase==CrownPhase.Preparing)Settle(r,"ProviderLost");else s.End("ProviderLost");}
            return true;
        }
        internal static bool IsSuppressingRegen(Pawn p)
        {if(p==null || !owners.TryGetValue(p,out var r) || r.State.Phase!=CrownPhase.Active)return false;if(!Live(r)){r.State.End("OwnerInterrupted");return false;}return true;}
        internal static float FilterRecovery(Pawn p,float amount)=>amount>0f && IsSuppressingRegen(p)?0f:amount;
        internal static bool Validate(JobDriver_CastCrown d,bool handoff)
        {
            var p=d.pawn;if(!owners.TryGetValue(p,out var r) || r.State!=PawnCareerRepository.TryGet(p)?.Crown)return false;var s=r.State;
            return (s.Phase==CrownPhase.Preparing || s.Phase==CrownPhase.Active) && s.Owns(p,d.job,d.Generation) && !d.ended
                && p.CurJob==d.job && p.jobs.curDriver==d && Actor(p) && p.Map==s.Map && p.Position==s.Source
                && Geometry(p,s.Center,s.Axis) && Defs(out var j,out _) && d.job.def==j
                && (handoff || d.Evidence!=null && Current(r))
                && (s.Phase==CrownPhase.Active || d.TimingValid(s) && HeldFrame(r) && ReservationRevisionCurrent(r));
        }
        static bool Live(Runtime r)=>r.State.Phase==CrownPhase.Active && FireboltHitDescriptor.Now>=r.State.CommitTick && FireboltHitDescriptor.Now<r.State.EndTick
            && r.Pawn.jobs?.curDriver is JobDriver_CastCrown d && d.Evidence!=null && Validate(d,false);
        internal static bool Complete(JobDriver_CastCrown d)
        {
            var p=d.pawn;if(!PaidCastDispatch.TryEnter(p)){Cancel(p);return false;}
            try
            {
                if(!Validate(d,false)){Cancel(p);return false;}var r=owners.GetValue(p,_=>null);var s=r.State;int now=FireboltHitDescriptor.Now;
                if(now!=s.StartTick+300){Cancel(p);return false;}
                float before=r.Need.CurLevel;d.LatchDispatch();s.Commit(now);
                if(!r.Need.TryCrownDebit(r.Comp,before,s.Cost)){s.Fault("CommitDebitFailed");return false;}
                s.Activate(Select(r));
                if(!Live(r)){s.End("CommitOwnerLost");return false;}
                r.Working=true;
                try {Maintain(r);Pulse(r,0);return s.Phase==CrownPhase.Active;}
                finally{r.Working=false;}
            }
            catch {if(owners.TryGetValue(p,out var r))r.State.Fault("NativeEffectCallbackFailed");return false;}
            finally{PaidCastDispatch.Exit(p);}
        }
        static bool Eligible(Runtime r,Pawn target)=>FireboltHitDescriptor.Living(target) && !target.Downed && target.GetPosture()==PawnPosture.Standing
            && target.Map==r.State.Map && target.Faction!=null && !target.IsPrisoner && !target.IsSlave && target.HostileTo(r.Pawn)
            && target.Position.DistanceToSquared(r.State.Center)<=25 && !Corridor(r.State,target.Position)
            && GenSight.LineOfSight(r.State.Center,target.Position,r.State.Map,true);
        static Pawn[] Select(Runtime r)=>r.State.Map.mapPawns.AllPawnsSpawned.Where(p=>p.thingIDNumber>0 && Eligible(r,p))
            .OrderBy(p=>p.Position.DistanceToSquared(r.State.Center)).ThenBy(p=>p.thingIDNumber).Take(6).ToArray();
        sealed class Packet {internal Pawn Pawn;internal IntVec3 Cell;internal float Amount;internal string Id;}
        static void Pulse(Runtime r,int cursor)
        {
            var s=r.State;if(!Live(r) || s.Dispatching)return;
            float rain=s.Map.weatherManager.RainRate;if(!Finite(rain)){s.Fault("InvalidRainRate");return;}rain=Math.Max(0f,Math.Min(1f,rain));
            // Weather, cells, roofs and eligibility are all sampled before the first native damage callback.
            var packets=s.Recipients.Where(e=>e.Pawn!=null && e.Id==e.Pawn.GetUniqueLoadID() && Eligible(r,e.Pawn))
                .Select(e=>new Packet {Pawn=e.Pawn,Id=e.Id,Cell=e.Pawn.Position,Amount=12f*(e.Pawn.Position.Roofed(s.Map)?1f:1f-rain)}).ToArray();
            s.BeginPulse(cursor);
            try
            {
                foreach(var packet in packets)
                {
                    if(!Live(r))break;
                    if(packet.Amount<=0f || packet.Pawn.GetUniqueLoadID()!=packet.Id || packet.Pawn.Position!=packet.Cell || !Eligible(r,packet.Pawn))continue;
                    var def=DefDatabase<DamageDef>.GetNamedSilentFail("TM_ReforgeCrownDamage");
                    if(def==null || def.workerClass!=typeof(DamageWorker_Crown)){s.Fault("MissingCrownDamageDef");break;}
                    var info=new DamageInfo(def,packet.Amount,0f,-1f,r.Pawn);
                    using(var combat=FireMageCombat.Capture(r.Pawn,packet.Pawn,"Crown","Crown"+s.Generation,cursor))
                    {
                        var result=CrownDamageInvocation.Take(r.Pawn,s,packet.Pawn,info);
                        combat?.Complete(result);
                    }
                }
            }
            finally{s.FinishPulse();}
        }
        internal static bool Authorizes(Pawn p,CrownState state,Pawn target)=>owners.TryGetValue(p,out var r) && r.State==state && state.Dispatching && Live(r) && Eligible(r,target);
        internal static void Tick(JobDriver_CastCrown d)
        {
            var p=d.pawn;if(!owners.TryGetValue(p,out var r))return;var s=r.State;int now=FireboltHitDescriptor.Now;
            if(r.Working)return;
            if(s.Phase!=CrownPhase.Active)return;
            if(now>=s.EndTick){s.End("DurationComplete");return;}
            if(!Live(r)){s.End("OwnerInterrupted");return;}
            try
            {
                r.Working=true;Maintain(r);
                int cursor=(now-s.CommitTick)/360;
                if(cursor<3 && cursor>=s.NextPulse && now==s.CommitTick+cursor*360)Pulse(r,cursor);
                else s.SkipPulses(cursor+1); // A missed slot is retired, never delivered at a later clock value.
            }
            catch {s.Fault("NativeEffectCallbackFailed");}
            finally{r.Working=false;}
        }
        static void Maintain(Runtime r)
        {
            var s=r.State;s.BeginMaintenance();
            try{FirebreakProtection.ClearFires(s.Map,Preview(s.Map,s.Center,s.Axis,true),()=>Live(r));}
            finally{s.FinishPulse();}
        }
        internal static bool IsProtected(Map map,IntVec3 cell,int now)
        {
            if(map==null || !maps.TryGetValue(map,out var list))return false;
            list.RemoveAll(w=>!w.IsAlive);
            foreach(var w in list.ToArray())if(w.Target is Runtime r && owners.TryGetValue(r.Pawn,out var current) && current==r
                && r.State.Phase==CrownPhase.Active && now==FireboltHitDescriptor.Now && Live(r) && Corridor(r.State,cell))return true;
            return false;
        }
        // Call only after trusted ResourceDiscipline.TryRebind + a completed native resolver.
        internal static bool Rebind(JobDriver_CastCrown d,long generation,CareerRegistry registry,string mode,CareerSelector[] selectors)
        {
            if(d?.pawn==null)return false;var p=d.pawn;var a=PawnCareerRepository.TryGet(p);var s=a?.Crown;var e=new Evidence(registry,mode,selectors);
            if(s==null || s.Terminal || !s.Owns(p,d.job,generation) || !e.Resolve(p,a) || !s.Matches(a.Binding)
                || !ResourceDiscipline.TryGetRevision(p,out var revision))return false;
            var n=p.needs.TryGetNeed<Need_Mana>();var c=InnerFireSourceCast.Comp(p);
            if(!Native(p,n,c)){s.Fault("RebindNativeIdentityInvalid");return false;}
            var r=new Runtime {Pawn=p,Archive=a,State=s,Need=n,Comp=c,Evidence=e,Revision=revision};Install(r);
            if(s.Phase==CrownPhase.Preparing && (n.MaxLevel!=s.Nominal || 2f*c.maxMP!=s.Storage))
            {
                // The trusted reconstructed identity can settle the frozen fee, without inventing an applied rank.
                float before=n.CurLevel;s.Cancel(FireboltHitDescriptor.Now,"RebuiltCapacityChanged");if(!n.TryCrownDebit(c,before,s.Fee))s.Fault("RebuildCancellationFailed");return false;
            }
            return d.Bind(generation,e);
        }
        internal sealed class View
        {
            internal readonly string Phase,Reason;
            internal readonly int CooldownUntil,ReadyTick,EndTick,Axis;
            internal readonly long NextGeneration;
            internal readonly float Total,Held,Available,Nominal,Cost,CancelFee;
            internal readonly IntVec3 Center;
            internal View(Pawn p,CrownState s)
            {
                Phase=s?.Phase.ToString()??"Absent";Reason=s?.Diagnostic??"None";CooldownUntil=s?.CooldownUntil??0;
                if(s!=null && !s.Terminal && !owners.TryGetValue(p,out _))Reason="RuntimeRebindRequired";
                ReadyTick=s==null?0:s.StartTick+300;EndTick=s?.Phase==CrownPhase.Active?s.EndTick:0;
                Axis=s?.Axis??0;Center=s?.Center??IntVec3.Invalid;NextGeneration=s==null?1:s.Generation==long.MaxValue?0:s.Generation+1;
                var n=p?.needs?.TryGetNeed<Need_Mana>();Total=n?.CurLevel??0f;Nominal=n?.MaxLevel??0f;Held=s?.Phase==CrownPhase.Preparing?s.Cost:0f;
                Available=Math.Max(0f,Total-Held);Cost=s?.Cost??.6f*Nominal;CancelFee=s?.Fee??.06f*Nominal;
            }
        }
        internal static View Inspect(Pawn p)=>new View(p,PawnCareerRepository.TryGet(p)?.Crown);
        internal static bool CanBegin(Pawn p,IntVec3 center,int axis,CareerRegistry registry,string mode,CareerSelector[] selectors,out string reason)
        {
            reason="None";var a=PawnCareerRepository.TryGet(p);var e=new Evidence(registry,mode,selectors);
            if(!Actor(p)){reason="CasterUnavailable";return false;}
            if(!e.Resolve(p,a)){reason="UltimateOrProviderUnavailable";return false;}
            var view=Inspect(p);
            if(!a.CanPrepareCrown(view.NextGeneration,FireboltHitDescriptor.Now)){reason="CrownBusyOrCooldown";return false;}
            if(!Geometry(p,center,axis)){reason="InvalidCenterOrAxis";return false;}
            if(!Defs(out _,out _)){reason="CrownDefinitionsUnavailable";return false;}
            var n=p.needs?.TryGetNeed<Need_Mana>();var c=InnerFireSourceCast.Comp(p);
            if(!Native(p,n,c) || !ResourceDiscipline.TryGetRevision(p,out _)){reason="NativeResourceUnavailable";return false;}
            if(n.CurLevel<.6f*n.MaxLevel){reason="InsufficientAvailableMana";return false;}
            if(InnerFireUpkeep.Busy(p)){reason="NativeDispatchBusy";return false;}
            return true;
        }
        internal static void DrawPreview(Pawn p)
        {
            var s=PawnCareerRepository.TryGet(p)?.Crown;
            if(s==null || s.Phase!=CrownPhase.Preparing && s.Phase!=CrownPhase.Active || !s.Owns(p) || p.Map!=s.Map)return;
            GenDraw.DrawFieldEdges(Preview(s.Map,s.Center,s.Axis,false).ToList(),new Color(1f,.4f,.1f));
            GenDraw.DrawFieldEdges(Preview(s.Map,s.Center,s.Axis,true).ToList(),new Color(.2f,.8f,1f));
        }
    }
    [HarmonyPatch(typeof(Pawn),nameof(Pawn.DrawExtraSelectionOverlays))]
    internal static class CrownPreviewPatch {static void Postfix(Pawn __instance)=>CrownCast.DrawPreview(__instance);}
    [HarmonyPatch(typeof(Pawn),nameof(Pawn.DeSpawn))]
    internal static class CrownDespawnPatch {static void Prefix(Pawn __instance)=>CrownCast.Cancel(__instance);}
    [HarmonyPatch(typeof(Pawn),nameof(Pawn.Kill))]
    internal static class CrownDeathPatch {static void Prefix(Pawn __instance)=>CrownCast.Cancel(__instance);}
    [HarmonyPatch(typeof(Pawn_HealthTracker),"MakeDowned")]
    internal static class CrownDownedPatch {static void Prefix(Pawn ___pawn)=>CrownCast.Cancel(___pawn);}
    [HarmonyPatch(typeof(Pawn),nameof(Pawn.SetFaction))]
    internal static class CrownFactionPatch {static void Prefix(Pawn __instance,Faction newFaction){if(newFaction!=__instance.Faction)CrownCast.Cancel(__instance);}}
}
#endif
