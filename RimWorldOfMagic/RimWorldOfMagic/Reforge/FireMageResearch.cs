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
    internal static class FireMageResearch
    {
        internal sealed class Binding
        {
            internal Pawn Pawn;
            internal PawnCareerArchive Archive;
            internal FireMageResearchState State;
            internal CareerRegistry Registry;
            internal string Mode;
            internal CareerSelector[] Selectors;
            internal int Since;
            internal bool Ready
            {
                get
                {
                    if(PawnCareerRepository.TryGet(Pawn)!=Archive || !ReferenceEquals(Archive.ResearchContribution,State) || !Archive.IsValid || !State.Matches(Archive) || !State.NotFuture(FireboltHitDescriptor.Now)
                        || Archive.OriginalPawnId!=Pawn.GetUniqueLoadID())return false;
                    var a=CareerAuthority.Resolve(Archive,Registry,Mode,Selectors);
                    return a.Owner==CareerOwner.Reforge && a.Reason==CareerAuthorityReason.Ready && a.FamilyId=="InnerFire"
                        && Archive.Ledger.ActiveFamilyId=="InnerFire";
                }
            }
        }
        internal sealed class Witness
        {
            internal JobDriver_Research Driver;
            internal Toil Toil;
            internal Pawn Actor;
            internal ResearchManager Manager;
            internal ResearchProjectDef Project;
            internal int Start,End,Delta,Now,Calls;
            internal bool Accepted,Invalid;
            internal Binding Learner;
            internal readonly List<SupportWitness> Sources=new List<SupportWitness>();
        }
        internal sealed class SupportWitness
        {
            internal Binding Binding;
            internal Hediff_InnerFireRecipient Effect;
            internal FireMageAssessmentTicket Assessment;
        }
        internal sealed class ManagerWitness
        {
            internal Witness Work;
            internal float Before;
        }
        static readonly ConditionalWeakTable<Pawn,Binding> bindings=new ConditionalWeakTable<Pawn,Binding>();
        [ThreadStatic]static Witness current;
        internal static bool Bind(Pawn pawn,FireMageResearchState exactState,CareerRegistry registry,string mode,CareerSelector[] selectors)
        {
            if(pawn==null || exactState==null || bindings.TryGetValue(pawn,out _) || current!=null)return false;
            var a=PawnCareerRepository.TryGet(pawn);
            var b=new Binding {Pawn=pawn,Archive=a,State=exactState,Registry=registry,Mode=mode,Selectors=selectors?.ToArray(),Since=FireboltHitDescriptor.Now};
            if(a==null || b.Since<0 || !b.Ready || !exactState.Claim(a))return false;
            bindings.Add(pawn,b);return true;
        }
        internal static void Unbind(Pawn pawn){if(pawn!=null)bindings.Remove(pawn);}
        static Binding Bound(Pawn pawn)=>pawn!=null && bindings.TryGetValue(pawn,out var b) && b.Ready && !FireMageNpc.EnemyOnly(pawn)?b:null;
        static bool Native(Action<int> original)=>original!=null && original.Method.DeclaringType?.DeclaringType==typeof(JobDriver_Research)
            && original.Method.Name.StartsWith("<MakeNewToils>",StringComparison.Ordinal);
        internal static Action<int> Wrap(JobDriver_Research driver,Toil toil,Action<int> original,int productiveIndex)
        {
            // Unknown/modded callbacks keep their exact behavior and supply no work evidence.
            if(driver?.GetType()!=typeof(JobDriver_Research) || toil==null || productiveIndex<0 || !Native(original))return original;
            return delta=>Observe(driver,toil,original,productiveIndex,delta);
        }
        static bool Eligible(JobDriver_Research driver,Toil toil,ResearchProjectDef project,int productiveIndex)
        {
            var p=driver?.pawn;var job=driver?.job;var bench=job?.targetA.Thing as Building_ResearchBench;
            return driver?.GetType()==typeof(JobDriver_Research) && p!=null && !driver.ended && p.CurJob==job && p.jobs?.curDriver==driver
                && job?.def==JobDefOf.Research && driver.CurToilIndex==productiveIndex && toil.actor==p && p.Spawned && FireboltHitDescriptor.Living(p) && !p.Downed
                && p.IsColonist && !p.IsPrisoner && WorkTypeDefOf.Research!=null && !p.WorkTypeIsDisabled(WorkTypeDefOf.Research)
                && bench!=null && bench.Spawned && bench.Map==p.Map && !bench.IsForbidden(p) && !bench.IsBurning()
                && (p.Position==bench.InteractionCell || p.Position.AdjacentTo8WayOrInside(bench.Position))
                && project!=null && project.baseCost>0 && ProgressionLedger.Key(project.defName) && !project.IsFinished
                && project.CanBeResearchedAt(bench,ignoreResearchBenchPowerStatus:false);
        }
        static void Observe(JobDriver_Research driver,Toil toil,Action<int> original,int productiveIndex,int delta)
        {
            if(current!=null){current.Invalid=true;original(delta);return;}
            int now=FireboltHitDescriptor.Now;
            var manager=Find.ResearchManager;var project=manager?.GetProject();
            if(delta<=0 || delta>60000 || now<delta-1 || now==int.MaxValue || DebugSettings.fastResearch || !Eligible(driver,toil,project,productiveIndex))
            {original(delta);return;}
            var w=new Witness {Driver=driver,Toil=toil,Actor=driver.pawn,Manager=manager,Project=project,Delta=delta,Now=now,Start=now-delta+1,End=now+1,Learner=Bound(driver.pawn)};
            foreach(var effect in driver.pawn.health.hediffSet.hediffs.OfType<Hediff_InnerFireRecipient>())
            {
                var b=Bound(effect.Descriptor?.Source);
                if(b!=null && b.Pawn!=driver.pawn && InnerFireAura.Active(effect))w.Sources.Add(new SupportWitness {Binding=b,Effect=effect,Assessment=FireMageAssessment.Capture(b.Pawn)});
            }
            if(w.Learner==null && w.Sources.Count==0){original(delta);return;}
            current=w;
            try{original(delta);}
            finally{current=null;}
            // Only successful completion of the original native callback can settle evidence.
            if(w.Invalid || !w.Accepted || w.Calls!=1 || DebugSettings.fastResearch || FireboltHitDescriptor.Now!=now
                || driver.pawn!=w.Actor || driver.CurToilIndex!=productiveIndex || w.Actor.jobs?.curDriver!=driver || w.Actor.CurJob!=driver.job || !FireboltHitDescriptor.Living(w.Actor) || w.Actor.Downed)return;
            string key="research:"+project.defName;
            if(!ProgressionLedger.Key(key))return;
            if(w.Learner!=null && ReferenceEquals(Bound(w.Actor),w.Learner))
            {
                int before=w.Learner.Archive.Ledger.GetFamily("InnerFire").Level;
                w.Learner.State.Contribute(w.Learner.Archive.Ledger,false,Math.Max(w.Start,w.Learner.Since),w.End,key);
                FireMageGameplay.ProgressChanged(w.Actor,before);
            }
            foreach(var source in w.Sources)
                if(ReferenceEquals(Bound(source.Binding.Pawn),source.Binding) && InnerFireAura.Active(source.Effect)
                    && source.Effect.Descriptor.Source==source.Binding.Pawn)
                {
                    int start=Math.Max(Math.Max(w.Start,source.Binding.Since),source.Effect.Descriptor.Application);
                    if(source.Assessment!=null)
                    {
                        FireMageAssessment.ResearchAccepted(source.Assessment,w.Actor,source.Effect,start,w.End,key);
                        source.Binding.State.DiscardSupport(start,w.End);
                    }
                    else
                    {
                        int before=source.Binding.Archive.Ledger.GetFamily("InnerFire").Level;
                        source.Binding.State.Contribute(source.Binding.Archive.Ledger,true,start,w.End,key);
                        FireMageGameplay.ProgressChanged(source.Binding.Pawn,before);
                    }
                }
        }
        internal static ManagerWitness Before(ResearchManager manager,float amount,Pawn researcher)
        {
            var w=current;
            if(w==null)return null;
            w.Calls++;
            if(w.Calls!=1 || manager!=w.Manager || researcher!=w.Actor || researcher==null || DebugSettings.fastResearch
                || float.IsNaN(amount) || float.IsInfinity(amount) || amount<=0 || manager.GetProject()!=w.Project || w.Project.IsFinished)
            {w.Invalid=true;return null;}
            float before=manager.GetProgress(w.Project);
            if(float.IsNaN(before) || float.IsInfinity(before) || before<0){w.Invalid=true;return null;}
            return new ManagerWitness {Work=w,Before=before};
        }
        internal static void After(ResearchManager manager,ManagerWitness evidence)
        {
            var w=evidence?.Work;
            if(w==null || current!=w || w.Invalid || manager!=w.Manager)return;
            float after=manager.GetProgress(w.Project);
            // A completed batched callback cannot authenticate which ticks were consumed.
            // Keep its native result, but conservatively discard the ambiguous final batch.
            w.Accepted=!float.IsNaN(after) && !float.IsInfinity(after) && after>evidence.Before
                && (!w.Project.IsFinished || w.Delta==1) && !DebugSettings.fastResearch;
        }
    }
    [HarmonyPatch(typeof(JobDriver_Research),"MakeNewToils")]
    internal static class FireMageResearchToilsPatch
    {
        static IEnumerable<Toil> Postfix(IEnumerable<Toil> values,JobDriver_Research __instance)
        {
            int index=0;
            foreach(var toil in values)
            {
                if(toil?.tickIntervalAction!=null)toil.tickIntervalAction=FireMageResearch.Wrap(__instance,toil,toil.tickIntervalAction,index);
                yield return toil;
                index++;
            }
        }
    }
    [HarmonyPatch(typeof(ResearchManager),nameof(ResearchManager.ResearchPerformed))]
    internal static class FireMageResearchManagerPatch
    {
        static void Prefix(ResearchManager __instance,float amount,Pawn researcher,out FireMageResearch.ManagerWitness __state)
            =>__state=FireMageResearch.Before(__instance,amount,researcher);
        static void Postfix(ResearchManager __instance,FireMageResearch.ManagerWitness __state)=>FireMageResearch.After(__instance,__state);
    }
}
#endif
