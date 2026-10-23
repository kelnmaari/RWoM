using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI;

namespace RWoM.RegressionTests;

// Only future campaign/readiness prerequisites are substituted by the accepted owner fixture.
// The native job, resolver, owner, need/debit, healing operations and Scribe remain executable.
internal static class ReforgePriestPaidCoreTests
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    static Type T(string n)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Call(string t,string m,params object?[] a)=>Check.NotNull(T(t).GetMethod(m,F),m).Invoke(null,a);
    static object? Invoke(object o,string m,params object?[] a)=>Check.NotNull(o.GetType().GetMethod(m,F),m).Invoke(o,a);
    static V Get<V>(object o,string n)=>(V)Check.NotNull(o.GetType().GetProperty(n,F),n).GetValue(o)!;
    static void Set(object o,string n,object? v)=>FleshStatTests.Set(o,n,v!);
    static X Blank<X>()=>(X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    static object Kind(int k)=>Enum.ToObject(T("PriestCoreKind"),k);
    static readonly int[] Duration=[150,240,360], Cooldown=[480,3600,36000];
    static readonly float[] Cost=[.28f,.60f,.80f];
    static readonly string[] Names=["AdvancedHeal","HealingCircle","Purify"];
    static List<Toil> Toils(JobDriver d)=>(List<Toil>)typeof(JobDriver).GetField("toils",F)!.GetValue(d)!;
    static void StripGraphics(JobDriver d){foreach(var t in Toils(d)){t.preTickActions?.Clear();t.preTickIntervalActions?.Clear();}}
    static void Hook(string n,Action? a)=>typeof(ReforgeInnerFireSourceTests).GetField(n,F)!.SetValue(null,a);
    static void Near(float expected,float actual,string why)=>FleshStatTests.Near(expected,actual,why);
    static object? Potency(Pawn p){object?[] a=[p,null];return (bool)Call("PriestNativePotency","TryCapture",a)!?a[1]:null;}
    static bool CurrentPotency(object p)=>(bool)Invoke(p,"Current")!;

    static void Run(RuntimeFixture f,Action<World> body,bool earn=true,bool future=true)
    {
        T("PaidPriestCoreCast");T("PriestCoreExecutionState");T("PriestNativePotency");
        Action<ReforgeGameplayFixture.World> action=n=>{
            using var w=new World(n);
            if(future){Call("ProductionCareers","OfferStartingCareer",w.Pawn);Check.Equal(true,(bool)Call("ProductionCareers","Initialize",w.Pawn)!,"actual production enrollment");if(earn)w.Earn();}
            body(w);
        };
        typeof(ReforgePriestOwnerResourceTests).GetMethod("Run",F)!.Invoke(null,[f,action,future]);
    }
    public static IEnumerable<TestCase> Cases()
    {
        foreach(int k in new[]{0,1,2})foreach(bool admissionTick in new[]{false,true})
            yield return new("ReforgePriestPaidCore.NativeDelay."+Names[k]+"."+admissionTick,f=>Run(f,w=>{
                var h=w.Wound(scar:k==2);Check.Equal(true,w.Begin(k),"real native StartJob");var d=w.Driver!;
                Check.Equal(Duration[k],d.ticksLeftThisToil,"closed native duration");Check.Equal(true,Toils(d).All(t=>t.preTickIntervalActions?.Count>0),"native progress callbacks");
                Check.Equal(false,w.Pawn.pather.Moving,"stationary native wait");StripGraphics(d);
                for(int t=admissionTick?100:101;t<100+Duration[k];t++)w.Tick(t);
                Near(1,w.Mana.CurLevel,"elapsed gate has no early debit");Near(100,h.Severity,"no early effect");
                Check.Equal("Preparing",Get<object>(w.Pending!,"Status").ToString(),"pending at elapsed gate");
                Near((Duration[k]-1f)/Duration[k],(float)Invoke(d,"Progress")!,"simulation-time progress");
                w.Tick(100+Duration[k]);Near(1-Cost[k],w.Mana.CurLevel,"one exact native debit");
                Check.Equal("Completed",Get<object>(w.Receipt(k)!,"Status").ToString(),"confirmed complete receipt");
                Check.Equal(100+Duration[k]+Cooldown[k],Get<int>(w.Receipt(k)!,"CooldownUntil"),"independent deadline");
                Check.Equal(1L,Get<long>(w.Core!,"EffectSequence"),"global paid identity");Check.Equal(true,h.Severity<100,"actual native effect");
                float after=h.Severity;Invoke(d,"Complete");Near(after,h.Severity,"duplicate completion cannot repeat effect");Near(1-Cost[k],w.Mana.CurLevel,"duplicate cannot pay");
            }));
        foreach(int k in new[]{0,1,2})yield return new("ReforgePriestPaidCore.SupportTargets."+Names[k],f=>Run(f,w=>{
            var h=w.Wound(scar:k==2);Set(w.Patient.health,"healthState",PawnHealthState.Down);
            Check.Equal(true,w.Begin(k),"downed lawful support patient accepted");w.Finish();Check.Equal("Completed",Get<object>(w.Receipt(k)!,"Status").ToString(),"downed never uses offensive cancellation");Check.Equal(true,h.Severity<100,"downed native patient treated");
        }));
        foreach(int k in new[]{0,2})yield return new("ReforgePriestPaidCore.Self."+Names[k],f=>Run(f,w=>{
            var h=w.Wound(w.Pawn,scar:k==2);Check.Equal(true,w.Begin(k,target:new LocalTargetInfo(w.Pawn)),"self support");w.Finish();Check.Equal(true,h.Severity<100,"native self healing");
        }));
        yield return new("ReforgePriestPaidCore.DefaultDormant",f=>Run(f,w=>{
            w.Wound();foreach(int k in new[]{0,1,2})Check.Equal(false,w.Begin(k),"default canonical owner remains unavailable");Near(1,w.Mana.CurLevel,"unreleased work never spends");
        },future:false));
        yield return new("ReforgePriestPaidCore.ActualLedgerAccessAndRanks",f=>Run(f,w=>{
            var h=w.Wound();Check.Equal(false,w.Begin(1),"level1 Circle locked");Check.Equal(false,w.Begin(2),"level1 Purify locked");
            Check.Equal(true,w.Begin(0),"level1 rank0 AH unlocked");w.Finish();Near(87.4f,h.Severity,"rank0 from actual ledger");
            w.Earn();w.Rank("Core1",1);w.Rank("Passive1",5);w.Mana.CurLevel=1;w.Now(730);
            Check.Equal(true,w.Begin(0,2,2),"earned next paid rank");w.Finish();Near(59.68f,h.Severity,"rank1 Hands5 from owned build");
        },earn:false));
        foreach(string reason in new[]{"move","down","targetDead","targetGone","mana","need","class","rewind","job","rank"})
            yield return new("ReforgePriestPaidCore.FreeCancellation."+reason,f=>Run(f,w=>{
                var h=w.Wound();Check.Equal(true,w.Begin(0),"begin");var d=w.Driver!;StripGraphics(d);w.Tick(101);
                switch(reason){case "move":Set(w.Pawn,"positionInt",new IntVec3(6,0,6));break;case "down":Set(w.Pawn.health,"healthState",PawnHealthState.Down);break;
                    case "targetDead":Set(w.Patient.health,"healthState",PawnHealthState.Dead);break;case "targetGone":Set(w.Patient,"mapIndexOrState",(sbyte)-1);break;
                    case "mana":w.Mana.CurLevel=.1f;break;case "need":w.Pawn.needs.AllNeeds.Remove(w.Mana);break;
                    case "class":w.Pawn.story.traits.allTraits.Clear();Call("ProductionCareers","IdentityChanged",w.Pawn);break;
                    case "job":w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);break;case "rank":w.Ledger.GetType().GetMethod("ActivateFamily")!.Invoke(w.Ledger,["InnerFire"]);break;}
                float before=w.Mana.CurLevel;w.Tick(reason=="rewind"?99:102);Invoke(d,"Complete");Near(before,w.Mana.CurLevel,"cancel free");Near(100,h.Severity,"no canceled effect");
                Check.Equal<object?>(null,w.Receipt(0),"no cooldown on preclaim refusal");Check.Equal("Canceled",Get<object>(w.Pending!,"Status").ToString(),"retired generation");
            }));
        yield return new("ReforgePriestPaidCore.ClosedTargetsGeometryAndDefinitions",f=>Run(f,w=>{
            w.Wound();foreach(int k in new[]{0,1,2}){
                Check.Equal(false,w.Begin(k,target:k==1?new LocalTargetInfo(w.Patient):new LocalTargetInfo(w.Patient.Position)),"closed pawn versus exact cell shape");
                var old=w.Patient.Position;Set(w.Patient,"positionInt",w.Pawn.Position+new IntVec3(k==0?25:k==1?45:16,0,0));
                Check.Equal(false,w.Begin(k),"strict authored range boundary");Set(w.Patient,"positionInt",old);
            }
            var def=DefDatabase<JobDef>.GetNamed("TM_ReforgePriestCore");def.suspendable=true;Check.Equal(false,w.Begin(0),"modified suspendable definition refuses");def.suspendable=false;
            def.driverClass=typeof(JobDriver_Wait);Check.Equal(false,w.Begin(0),"foreign native driver refuses");Near(1,w.Mana.CurLevel,"definition refusal free");
        }));
        yield return new("ReforgePriestPaidCore.EmptyCircleAndOnePendingLane",f=>Run(f,w=>{
            Check.Equal(false,w.Begin(1),"empty fixed cohort refuses before payment");var h=w.Wound();Check.Equal(true,w.Begin(0),"one pending lane");
            Check.Equal(false,w.Begin(1,2),"Circle cannot replace pending AH");Check.Equal(false,w.Begin(2,2),"Purify cannot replace pending AH");
            w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);Check.Equal(false,w.Begin(1,1),"old generation replay refused");Check.Equal(true,w.Begin(1,2),"free canceled generation permits new kind");
            Hook("BeforeAssignment",()=>{Hook("BeforeAssignment",null);h.Severity=0;});w.Finish();Near(1,w.Mana.CurLevel,"cohort emptied during final native resolve refuses unpaid");
            Check.Equal(0L,Get<long>(w.Core!,"EffectSequence"),"refused final cohort never claims identity");w.Wound();
            Check.Equal(true,w.Begin(1,3),"new generation can capture a lawful cohort");w.Finish();Check.Equal(1L,Get<long>(w.Core!,"EffectSequence"),"cancellation never increments paid identity");
        }));
        yield return new("ReforgePriestPaidCore.GlobalIdentitySeparateCooldownSequences",f=>Run(f,w=>{
            w.Wound();w.Wound(scar:true);Check.Equal(true,w.Begin(0),"AH");w.Finish();w.Mana.CurLevel=1;
            Check.Equal(false,w.Begin(0,2,2),"AH cooling down");Check.Equal(true,w.Begin(2,2,1),"other kind independent cooldown");w.Finish();
            Check.Equal(2L,Get<long>(w.Core!,"EffectSequence"),"global identity advances across kinds");Check.Equal(1L,Get<long>(w.Receipt(0)!,"Sequence"),"AH local sequence");Check.Equal(1L,Get<long>(w.Receipt(2)!,"Sequence"),"Purify local sequence");
            Check.Equal(1L,Get<long>(w.Receipt(0)!,"EffectIdentity"),"AH exact identity");Check.Equal(2L,Get<long>(w.Receipt(2)!,"EffectIdentity"),"Purify exact identity");
        }));
        foreach(string failure in new[]{"staleNeed","reentry","throw","save"})yield return new("ReforgePriestPaidCore.DebitBoundary."+failure,f=>Run(f,w=>{
            var h=w.Wound();string? saved=null;Check.Equal(true,w.Begin(0),"begin");var d=w.Driver!;
            Hook("BeforeDebit",()=>{Hook("BeforeDebit",null);Check.Equal("Claimed",Get<object>(w.Receipt(0)!,"Status").ToString(),"claim durable before debit");
                Check.Equal("Dispatching",Get<object>(w.Pending!,"Status").ToString(),"pending latched before debit");Check.Equal(true,Get<bool>(d,"DispatchLatched"),"driver latched");
                if(failure=="staleNeed")w.Pawn.needs.AllNeeds.Remove(w.Mana);if(failure=="reentry")Invoke(d,"Complete");if(failure=="throw")throw new InvalidOperationException("native debit uncertainty");if(failure=="save")saved=Save(f,w);
            });w.Finish();
            bool paid=failure is "reentry" or "save";Near(paid ? .72f : 1f,w.Mana.CurLevel,"one native debit or guarded refusal");Check.Equal(paid?"Completed":"Faulted",Get<object>(w.Receipt(0)!,"Status").ToString(),"claim terminal on debit failure");
            Check.Equal(730,Get<int>(w.Receipt(0)!,"CooldownUntil"),"postclaim cooldown consumed");
            if(saved!=null){Load(f,w,saved);Call("PriestGameplay","Rebind",w.Pawn);Check.Equal("Faulted",Get<object>(w.Receipt(0)!,"Status").ToString(),"uncertain saved claim terminal");Check.Equal(false,Get<bool>(w.Receipt(0)!,"PaidConfirmed"),"no manufactured payment confirmation");float before=h.Severity;w.Tick(251);Near(before,h.Severity,"no instant load replay");}
        }));
        foreach(string boundary in new[]{"setterBefore","setterAfter"})yield return new("ReforgePriestPaidCore.NativeSetterSave."+boundary,f=>Run(f,w=>{
            w.Wound();string? saved=null;Check.Equal(true,w.Begin(0),"begin");w.SetterBefore=boundary=="setterBefore"?()=>saved=Save(f,w):null;w.SetterAfter=boundary=="setterAfter"?()=>saved=Save(f,w):null;
            w.Finish();w.SetterBefore=w.SetterAfter=null;Check.NotNull(saved,"actual native setter callback save");Load(f,w,saved!);Call("PriestGameplay","Rebind",w.Pawn);
            Check.Equal("Faulted",Get<object>(w.Receipt(0)!,"Status").ToString(),"setter uncertainty cannot resume");Check.Equal(false,Get<bool>(w.Receipt(0)!,"PaidConfirmed"),"setter-return not observed in saved frame");
            float before=w.Mana.CurLevel;w.Tick(251);Near(before,w.Mana.CurLevel,"uncertain setter snapshot neither debits nor refunds");
        }));
        foreach(string callback in new[]{"reentry","replacement","throw","save","resolve"})yield return new("ReforgePriestPaidCore.NativeHealCallback."+callback,f=>Run(f,w=>{
            var h=w.Wound();string? saved=null;Job? replacement=null;Check.Equal(true,w.Begin(0),"begin");var d=w.Driver!;
            w.Callback(h).After=()=>{
                Check.Equal("Paid",Get<object>(w.Receipt(0)!,"Status").ToString(),"confirmed payment before Heal callback");Near(.72f,w.Mana.CurLevel,"effect follows actual native debit");
                if(callback=="reentry")Invoke(d,"Complete");if(callback=="replacement"){w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);replacement=JobMaker.MakeJob(d.job.def,w.Patient);Set(w.Pawn.jobs,"curJob",replacement);}
                if(callback=="throw")throw new InvalidOperationException("native Heal uncertainty");if(callback=="save")saved=Save(f,w);if(callback=="resolve")w.Native.Comp.ResolveEnchantments();
            };w.Finish();Check.Equal(1,w.Heals,"one actual native Heal");Near(87.4f,h.Severity,"paid frozen rank0 amount");Near(.72f,w.Mana.CurLevel,"no repeated payment");
            if(replacement!=null)Check.Same(replacement,w.Pawn.CurJob,"old driver never ends replacement");
            if(callback=="throw")Check.Equal("Faulted",Get<object>(w.Receipt(0)!,"Status").ToString(),"throw retains spent fault");
            if(saved!=null){Load(f,w,saved);Call("PriestGameplay","Rebind",w.Pawn);Check.Equal("Faulted",Get<object>(w.Receipt(0)!,"Status").ToString(),"uncertain instant effect retired");w.Tick(251);Check.Equal(1,w.Heals,"no saved instant retry");}
        }));
        yield return new("ReforgePriestPaidCore.NativePotencyTrustAndEpoch",f=>Run(f,w=>{
            w.Mana.CurLevel=.7f;w.Native.Comp.arcaneDmg=999;var first=Check.NotNull(Potency(w.Pawn),"native resolution token");Near(1,Get<float>(first,"ArcaneFactor"),"raw stale field not trusted");Near(.7f,w.Mana.CurLevel,"capture no refill");
            var second=Check.NotNull(Potency(w.Pawn),"capacity-neutral second native resolution");Check.Equal(false,CurrentPotency(first),"resolution epoch stales old evidence even unchanged resource revision");Check.Equal(true,CurrentPotency(second),"normal postfinally completion current");
            w.Native.Comp.arcaneDmg=777;Check.Equal(true,CurrentPotency(second),"raw field assignment cannot replace frozen evidence");Near(1,Get<float>(second,"ArcaneFactor"),"immutable captured local A");
        }));
        foreach(string failure in new[]{"nested","throw","identity","forget"})yield return new("ReforgePriestPaidCore.NativePotencyRefusal."+failure,f=>Run(f,w=>{
            var previous=Check.NotNull(Potency(w.Pawn),"initial evidence");Hook("BeforeAssignment",()=>{Hook("BeforeAssignment",null);Check.Equal(false,CurrentPotency(previous),"entry immediately invalidates prior evidence");
                if(failure=="nested")w.Native.Comp.ResolveEnchantments();if(failure=="throw")throw new InvalidOperationException("native resolver failed");if(failure=="identity")Set(w.Native.Comp.MagicData,"magicPawn",w.Patient);if(failure=="forget")Call("ResourceDiscipline","Forget",w.Pawn);
            });Check.Equal<object?>(null,Potency(w.Pawn),"failed/native nested frame cannot publish");Check.Equal(false,CurrentPotency(previous),"outer failure never revives prior token");
        }));
        yield return new("ReforgePriestPaidCore.NativePotencyOrdinarySourcesAndClassicIsolation",f=>Run(f,w=>{
            w.Native.EquipBonus(.5f);var trait=new TraitDef{defName="OrdinaryPriestPotency",degreeDatas=[new TraitDegreeData()],modExtensions=[new TorannMagic.TMDefs.DefModExtension_TraitEnchantments{arcaneDmg=.25f}]};
            w.Pawn.story.traits.allTraits.Add(new Trait(trait){pawn=w.Pawn});StatDefOf.PsychicSensitivity.defaultBaseValue=2f;
            foreach(var s in w.Native.Comp.MagicData.MagicPowerSkill_global_spirit.Concat(w.Native.Comp.MagicData.MagicPowerSkill_WandererCraft)) s.level=3;
            var token=Check.NotNull(Potency(w.Pawn),"actual native equipped+ordinary+psychic resolver");Near(2,Get<float>(token,"ArcaneFactor"),"1+.5 equipment+.25 ordinary+.25 psychic, no dormant Classic global");
            var h=w.Wound(scar:true);Check.Equal(true,w.Begin(2),"Purify native plan");w.Finish();Near(95.2f,h.Severity,"rank0 Purify uses captured actual A2");
        }));
        yield return new("ReforgePriestPaidCore.NativeHediffPotencyAndAdvancedHealIgnoresA",f=>Run(f,w=>{
            var def=new HediffDef{defName="OrdinaryPriestHediffPotency",maxSeverity=10,modExtensions=[new TorannMagic.TMDefs.DefModExtension_HediffEnchantments{
                stages=[new TorannMagic.TMDefs.HediffEnchantment{minSeverity=0,maxSeverity=2,enchantments=new TorannMagic.TMDefs.DefModExtension_TraitEnchantments{arcaneDmg=.5f}}]}]};
            w.Pawn.health.hediffSet.hediffs.Add(new Hediff{pawn=w.Pawn,def=def,loadID=900,Severity=1});
            var token=Check.NotNull(Potency(w.Pawn),"native Hediff stage source");Near(1.5f,Get<float>(token,"ArcaneFactor"),"actual native Hediff contribution");
            var h=w.Wound();Check.Equal(true,w.Begin(0),"AH final native capture");w.Finish();Near(87.4f,h.Severity,"AH accepted amount ignores A");
        }));
        yield return new("ReforgePriestPaidCore.PreparationActualScribeResume",f=>Run(f,w=>{
            var h=w.Wound();Check.Equal(true,w.Begin(0),"begin");StripGraphics(w.Driver!);for(int t=101;t<=125;t++)w.Tick(t);
            Load(f,w,Save(f,w));Check.Equal(true,(bool)Call("PriestGameplay","Rebind",w.Pawn)!,"actual saved owner reconstructs and rebinds exact driver");
            for(int t=126;t<=250;t++)w.Tick(t);Near(.72f,w.Mana.CurLevel,"resumed exact remaining native wait");Near(87.4f,h.Severity,"one instant effect");
        }));
        foreach(string loss in new[]{"missingDriver","foreignJob","clock"})yield return new("ReforgePriestPaidCore.PreparationLoadRetirement."+loss,f=>Run(f,w=>{
            var h=w.Wound();Check.Equal(true,w.Begin(0),"begin");StripGraphics(w.Driver!);w.Tick(101);string xml=Save(f,w);Load(f,w,xml);
            if(loss=="missingDriver")Set(w.Pawn.jobs,"curDriver",null);if(loss=="foreignJob")Set(w.Pawn.jobs,"curJob",JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("TM_ReforgePriestCore"),w.Patient));if(loss=="clock")w.Now(99);
            Call("PriestGameplay","Rebind",w.Pawn);Check.Equal("Canceled",Get<object>(w.Pending!,"Status").ToString(),"invalid native saved handoff retired");w.Tick(250);Near(1,w.Mana.CurLevel,"no reconstructed spend");Near(100,h.Severity,"no effect replay");
        }));
        yield return new("ReforgePriestPaidCore.CircleCanonicalPaidFirstAndLoadedNextPulse",f=>Run(f,w=>{
            var h=w.Wound();Check.Equal(true,w.Begin(1),"Circle");w.Finish();var circle=Check.NotNull(Get<object?>(w.Core!,"Circle"),"canonical attached before visit");
            Check.Equal(1,Get<int>(circle,"NextPulse"),"paid first pulse");Near(94.6f,h.Severity,"rank0 first native pulse");float mana=w.Mana.CurLevel;
            Load(f,w,Save(f,w));Check.Equal(true,(bool)Call("PriestGameplay","Rebind",w.Pawn)!,"exact loaded Circle ownership");w.Tick(340);Near(94.6f,h.Severity,"first pulse not repeated");
            w.Native.Comp.arcaneDmg=1000;w.Native.EquipBonus(5);w.Native.Comp.ResolveEnchantments();w.Tick(640);Near(89.2f,h.Severity,"loaded second pulse retains original A and finite budget");w.Tick(940);Near(89.2f,h.Severity,"no budget refill");Near(mana,w.Mana.CurLevel,"autonomous pulses never repay");
        }));
        yield return new("ReforgePriestPaidCore.CircleFirstPulseSaveUncertainRetirement",f=>{
          Run(f,w=>{
            var h=w.Wound();string? saved=null;w.Callback(h).After=()=>{Check.NotNull(Get<object?>(w.Core!,"Circle"),"attached canonical Circle before first callback");Check.Equal(true,Get<bool>(w.Receipt(1)!,"PaidConfirmed"),"actual confirmed payment");saved=Save(f,w);};
            Check.Equal(true,w.Begin(1),"Circle");w.Finish();Load(f,w,Check.NotNull(saved,"first pulse callback saved"));Call("PriestGameplay","Rebind",w.Pawn);float hp=h.Severity;w.Tick(640);Near(hp,h.Severity,"uncertain first-pulse dispatch conservatively retired");
            Check.Equal(true,Get<bool>(Get<object>(w.Core!,"Circle"),"Ended"),"retirement durable");
          });
          // Observe every native branch before reporting status differences, so the
          // expected RED also records the lawful budget-exhaustion success control.
          var failures=new List<string>();var observations=new List<string>();
          foreach(string outcome in new[]{"remove","replace","part","budgetExhausted"})Run(f,w=>{
            bool fault=outcome!="budgetExhausted";if(!fault)w.Native.EquipBonus(1f);
            var h=w.Wound();Hediff_Injury? replacement=null;bool callbackCurrent=false;
            w.Callback(h).After=()=>{
                callbackCurrent=Get<object>(Call("PriestGameplay","Owner",w.Pawn)!,"Owner").ToString()=="Reforge"
                    && Get<bool>(w.Receipt(1)!,"PaidConfirmed") && w.Pawn.jobs.curDriver!=null && h.Severity>0;
                if(outcome=="remove" || outcome=="replace")w.Patient.health.hediffSet.hediffs.Remove(h);
                if(outcome=="replace"){replacement=w.Wound();replacement.loadID=h.loadID;}
                if(outcome=="part")h.Part=w.Patient.RaceProps.body.corePart;
            };
            Check.Equal(true,w.Begin(1),"native first-pulse vector "+outcome);w.Finish();
            string receipt=Get<object>(w.Receipt(1)!,"Status").ToString()!,pending=Get<object>(w.Pending!,"Status").ToString()!;
            bool ended=Get<bool>(Get<object>(w.Core!,"Circle"),"Ended");
            observations.Add(outcome+": receipt="+receipt+", pending="+pending+", ended="+ended+", nativeHeals="+w.Heals);
            void Require(bool yes,string message){if(!yes)failures.Add(outcome+": "+message);}
            Require(callbackCurrent,"actual native callback retained current owner, target and confirmed payment");
            Require(receipt==(fault?"Faulted":"Completed"),"receipt expected "+(fault?"Faulted":"Completed")+", got "+receipt);
            Require(pending==(fault?"Faulted":"Completed"),"pending expected "+(fault?"Faulted":"Completed")+", got "+pending);
            Require(ended==fault,"uncertain first Visit ends, lawful exhausted budget remains successful");
            Require(Get<bool>(w.Receipt(1)!,"PaidConfirmed"),"confirmed payment retained");
            Require(Math.Abs(w.Mana.CurLevel-.4f)<.00001f && Get<int>(w.Receipt(1)!,"CooldownUntil")==3940
                && Get<long>(w.Core!,"EffectSequence")==1 && Get<long>(w.Receipt(1)!,"Sequence")==1,"one .60 debit, cooldown and global/local identity consumed");
            Require(w.Heals==1 && Math.Abs(h.Severity-(fault?94.6f:89.2f))<.0001f,"one actual native Heal; success control exhausts10.8 budget");
            float hp=h.Severity;w.Tick(640);Require(w.Heals==1 && h.Severity==hp,"no later native replay");
            Load(f,w,Save(f,w));Require((bool)Call("PriestGameplay","Rebind",w.Pawn)!,"real native owner rebind after persisted terminal/completed effect");w.Tick(940);
            Require(w.Heals==1 && h.Severity==hp && (replacement==null || replacement.Severity==100),"no loaded replay or replacement injury treatment");
            Require(Get<object>(w.Receipt(1)!,"Status").ToString()==(fault?"Faulted":"Completed")
                && Get<object>(w.Pending!,"Status").ToString()==(fault?"Faulted":"Completed") && Get<bool>(w.Receipt(1)!,"PaidConfirmed"),"durable status and payment survive actual Scribe");
            Require(Math.Abs(w.Mana.CurLevel-.4f)<.00001f && Get<int>(w.Receipt(1)!,"CooldownUntil")==3940
                && Get<long>(w.Core!,"EffectSequence")==1,"load never refunds, repays or restores identity");
          });
          Check.Equal(0,failures.Count,"first-pulse native observation contract: "+string.Join("; ",observations)+"; failures: "+string.Join("; ",failures));
        });
        yield return new("ReforgePriestPaidCore.CircleSurvivesLaterOtherKindReceipt",f=>Run(f,w=>{
            var h=w.Wound();Check.Equal(true,w.Begin(1),"Circle");w.Finish();var circle=Get<object>(w.Core!,"Circle");w.Mana.CurLevel=1;
            Check.Equal(true,w.Begin(0,2,1),"later AH allowed while Circle active");w.Finish();Check.Equal(2L,Get<long>(w.Core!,"EffectSequence"),"later distinct paid identity");
            Check.Same(circle,Get<object>(w.Core!,"Circle"),"same original Circle remains canonical");w.Tick(640);Near(76.6f,h.Severity,"Circle second pulse after AH uses its own receipt identity");
        }));
        yield return new("ReforgePriestPaidCore.CircleSkippedPulseAndNoCohortReplacement",f=>Run(f,w=>{
            var h=w.Wound();Check.Equal(true,w.Begin(1),"Circle");w.Finish();var late=w.Wound(w.Pawn);w.Tick(1240);Near(89.2f,h.Severity,"jump performs one current pulse only");
            Near(100,late.Severity,"late injured caster never joins fixed cohort");Check.Equal(4,Get<int>(Get<object>(w.Core!,"Circle"),"NextPulse"),"missed pulses consumed without catchup");
        }));
        yield return new("ReforgePriestPaidCore.ExistingCompTickRoutesCircle",f=>Run(f,w=>{
            var h=w.Wound();Check.Equal(true,w.Begin(1),"Circle");w.Finish();w.Now(640);
            int seed=(int)typeof(ReforgePriestHealingCircleTests).GetMethod("Seed",F)!.Invoke(null,[12])!;Rand.PushState(seed);
            try{Call("FireMagePendingInitializationPatch","Prefix",w.Native.Comp);}finally{Rand.PopState();}
            Near(89.2f,h.Severity,"existing shared native CompTick hook drives paid Circle");
        }));
        foreach(string loss in new[]{"owner","map","clone"})yield return new("ReforgePriestPaidCore.CircleLiveCanonicalLoss."+loss,f=>Run(f,w=>{
            var h=w.Wound();Check.Equal(true,w.Begin(1),"Circle");w.Finish();var old=Get<object>(w.Core!,"Circle");
            if(loss=="owner"){w.Pawn.story.traits.allTraits.Clear();Call("ProductionCareers","IdentityChanged",w.Pawn);}if(loss=="map")Set(w.Pawn,"mapIndexOrState",(sbyte)-1);
            if(loss=="clone"){var clone=Invoke(old,"MemberwiseClone")!;Set(w.Core!,"circle",clone);}
            float hp=h.Severity;w.Tick(640);Near(hp,h.Severity,"lost canonical owner never visits");
        }));
        foreach(string bad in new[]{"unknown","duplicate","null","missingMarker","foreign","sequence","receipt","pending","circle"})yield return new("ReforgePriestPaidCore.StrictEnvelope."+bad,f=>Run(f,w=>{
            w.Wound();Check.Equal(true,w.Begin(bad=="circle"?1:0),"create state");if(bad is "receipt" or "circle")w.Finish();
            var xml=new XmlDocument();xml.LoadXml(Save(f,w));var a=xml.SelectSingleNode("//TM_ReforgeCareer")!;var e=a["priestCore"]!;
            switch(bad){case "unknown":e.AppendChild(xml.CreateElement("foreignField"));break;case "duplicate":a.AppendChild(e.CloneNode(true));break;case "null":e.RemoveAll();((XmlElement)e).SetAttribute("IsNull","True");break;
                case "missingMarker":a.RemoveChild(a["priestCoreCommitted"]!);break;case "foreign":e["familyId"]!.InnerText="InnerFire";break;case "sequence":e["effectSequence"]!.InnerText="-1";break;
                case "receipt":e["advancedHeal"]!["effectIdentity"]!.InnerText="2";break;case "pending":e["pending"]!["generation"]!.InnerText="2";break;case "circle":e["circle"]!["castIdentity"]!.InnerText="2";break;}
            Load(f,w,xml.OuterXml);Check.Equal(false,Get<bool>(w.Archive,"IsValid"),"contradictory committed state fails closed");Check.Equal(false,(bool)Call("PriestGameplay","Rebind",w.Pawn)!,"no malformed owner/effect authority");
            Load(f,w,Save(f,w));Check.Equal(false,Get<bool>(w.Archive,"IsValid"),"invalidity survives resave");
        }));
        yield return new("ReforgePriestPaidCore.AbsentOldSlotDoesNotEnrollWork",f=>Run(f,w=>{
            string xml=Save(f,w);Load(f,w,xml);Check.Equal(true,(bool)Call("PriestGameplay","Rebind",w.Pawn)!,"old owner archive still valid");Check.Equal<object?>(null,w.Core,"absent core slot stays absent");Near(1,w.Mana.CurLevel,"no implicit work or refill");
        }));
        yield return new("ReforgePriestPaidCore.ForeignCoreSlotRejectsFireMageArchive",f=>{
            string? priestCore=null;ILoadReferenceable[] priestReferences=[];
            Run(f,w=>{w.Wound();Check.Equal(true,w.Begin(0),"Priest envelope");var xml=new XmlDocument();xml.LoadXml(Save(f,w));priestCore=xml.SelectSingleNode("//priestCore")!.OuterXml;priestReferences=[w.Pawn,w.Patient,w.Map];});
            ReforgeGameplayFixture.Run(f,w=>{Check.Equal(true,w.Enroll(),"actual independent FireMage owner");string xml=(string)typeof(ReforgePawnTests).GetMethod("Save",F)!.Invoke(null,[f,w.Pawn])!;
                var d=new XmlDocument();d.LoadXml(xml);var a=d.SelectSingleNode("//TM_ReforgeCareer")!;var fragment=d.CreateDocumentFragment();fragment.InnerXml=priestCore+"<priestCoreCommitted>True</priestCoreCommitted>";a.AppendChild(fragment);
                Check.Equal(false,ReferenceEquals(priestReferences[0],w.Pawn),"source Priest and actual FireMage owner remain distinct native objects");
                string path=Path.Combine(f.WorkingDirectory,"priest-foreign-core-load.xml");File.WriteAllText(path,d.OuterXml);ReforgePawnTests.Envelope? envelope=null;
                try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref envelope,"data",w.Pawn);
                    var directory=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;
                    foreach(var source in priestReferences)directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory,[source]);Scribe.loader.FinalizeLoading();}
                finally{Scribe.ForceStop();}
                Check.Same(priestReferences[0],Get<Pawn>(Get<object>(Get<object>(w.Archive,"PriestCore"),"Pending"),"Caster"),"actual original Priest reference resolves without aliasing FireMage owner");
                Check.Equal(false,Get<bool>(w.Archive,"IsValid"),"foreign committed support family cannot be ignored by FireMage archive");
            });
        });
    }

    public sealed class HealCallback:HediffComp
    {public Action? After;public override void CompPostInjuryHeal(float amount){active!.Heals++;After?.Invoke();}}
    static World? active;
    static bool Cache(HediffSet __instance)=>active==null||(__instance!=active.Pawn.health.hediffSet&&__instance!=active.Patient.health.hediffSet);
    static void Setting(Need_Mana __instance){if(active?.Mana==__instance)active.SetterBefore?.Invoke();}
    static void SetDone(Need_Mana __instance){if(active?.Mana==__instance)active.SetterAfter?.Invoke();}
    public sealed class World:IDisposable
    {
        internal readonly ReforgeGameplayFixture.World Native;
        internal Pawn Pawn=>Native.Pawn;internal Pawn Patient=>Native.Target;internal Need_Mana Mana=>Native.Mana;internal Map Map=>Pawn.Map;
        internal object Archive=>Native.Archive;internal object Ledger=>Native.Ledger;internal object? Core=>Get<object?>(Archive,"PriestCore");
        internal object? Pending=>Core==null?null:Get<object?>(Core,"Pending");internal JobDriver? Driver=>Pawn.jobs.curDriver;
        internal object? Receipt(int k)=>Core==null?null:Invoke(Core,"Receipt",Kind(k));
        internal int Heals;internal Action? SetterBefore,SetterAfter;
        readonly PathGrid grid;readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;readonly object harmony;readonly string id="priest.paid.native."+Guid.NewGuid();
        readonly BodyPartRecord part;int next=700;
        internal World(ReforgeGameplayFixture.World native)
        {
            Native=native;var body=BodyDefOf.Human;var root=new BodyPartRecord{def=new BodyPartDef{defName="PaidPriestRoot",tags=[]}};body.corePart=root;body.AllParts.Clear();body.AllParts.Add(root);
            part=new BodyPartRecord{def=new BodyPartDef{defName="PaidPriestPart",tags=[]},parent=root};root.parts.Add(part);body.AllParts.Add(part);
            Set(Pawn.RaceProps,"fleshType",new FleshTypeDef{isOrganic=true});Patient.def=Pawn.def;Set(Patient,"factionInt",Pawn.Faction);
            Set(Patient,"positionInt",Pawn.Position+new IntVec3(2,0,0));Patient.kindDef??=new PawnKindDef();Patient.mindState??=new Pawn_MindState(Patient);Pawn.mindState??=new Pawn_MindState(Pawn);
            var members=(IList<Pawn>)Map.mapPawns.AllPawnsSpawned;members.Add(Pawn);members.Add(Patient);
            grid=new PathGrid(Map,new PathGridDef());var pathing=Blank<Pathing>();Set(pathing,"map",Map);Set(pathing,"normal",new PathingContext(Map,grid));Set(pathing,"fenceBlocked",new PathingContext(Map,grid));Map.pathing=pathing;
            active=this;harmony=Activator.CreateInstance(ht,id)!;Patch(typeof(HediffSet).GetMethod("DirtyCache")!,nameof(Cache));
            var setter=typeof(Need_Mana).GetProperty("CurLevel",F)!.SetMethod!;Patch(setter,nameof(Setting));Patch(setter,nameof(SetDone),true);
        }
        internal void Earn(){for(int d=0;d<44;d++)typeof(ReforgeTreeTests).GetMethod("CreditDay",F)!.Invoke(null,[Ledger,d,"Priest"]);}
        internal void Rank(string line,int rank){for(int i=0;i<rank;i++)Check.Equal(true,(bool)Invoke(Ledger,"PurchaseRank","Priest",line,true)!,"actual earned rank purchase");}
        internal Hediff_Injury Wound(Pawn? patient=null,bool scar=false)
        {
            var p=patient??Patient;var h=new Hediff_Injury{pawn=p,Part=part,loadID=next++,def=new HediffDef{defName="PaidPriestInjury",maxSeverity=10000}};
            h.comps=[new HealCallback{parent=h,props=new HediffCompProperties()}];if(scar)h.comps.Add(new HediffComp_GetsPermanent{parent=h,props=new HediffCompProperties_GetsPermanent(),IsPermanent=true});
            h.Severity=100;p.health.hediffSet.hediffs.Add(h);return h;
        }
        internal HealCallback Callback(Hediff_Injury h)=>(HealCallback)h.comps[0];
        internal bool Begin(int kind,long generation=1,long sequence=1,LocalTargetInfo? target=null)
            =>(bool)Call("PaidPriestCoreCast","Begin",Pawn,Kind(kind),target??(kind==1?new LocalTargetInfo(Patient.Position):new LocalTargetInfo(Patient)),generation,sequence)!;
        internal void Now(int tick)=>Set(Find.TickManager,"ticksGameInt",tick);
        internal void Tick(int tick){Now(tick);int seed=(int)typeof(ReforgePriestHealingCircleTests).GetMethod("Seed",F)!.Invoke(null,[12])!;Rand.PushState(seed);try{Driver?.DriverTick();Call("PriestGameplay","Tick",Pawn);}finally{Rand.PopState();}}
        internal void Finish(){var d=Driver!;StripGraphics(d);int until=Get<int>(Pending!,"StartTick")+Duration[Convert.ToInt32(Get<object>(Pending!,"Kind"))];for(int t=Find.TickManager.TicksGame+1;t<=until;t++)Tick(t);}
        void Patch(MethodBase method,string name,bool after=false){var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgePriestPaidCoreTests).GetMethod(name,F)!)!;ht.GetMethod("Patch")!.Invoke(harmony,[method,after?null:hm,after?hm:null,null,null]);}
        public void Dispose(){active=null;ht.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);grid.Dispose();Hook("BeforeDebit",null);Hook("BeforeAssignment",null);}
    }
    public sealed class Envelope:IExposable
    {
        readonly World w;Job? job;JobDriver? driver;
        public Envelope(World world){w=world;job=w.Pawn.CurJob;driver=w.Driver;}
        public void ExposeData(){Call("PawnCareerRepository","Expose",w.Pawn);w.Mana.ExposeData();Scribe_Deep.Look(ref job,"job");Scribe_Deep.Look(ref driver,"driver");
            if(Scribe.mode==LoadSaveMode.LoadingVars){Set(w.Pawn.jobs,"curJob",job);Set(w.Pawn.jobs,"curDriver",driver);if(driver!=null){driver.pawn=w.Pawn;driver.job=job!;}}ReforgePatientLifeWitnessTests.ExposePatients(w.Pawn,w.Patient,w.Map.mapPawns.AllPawnsSpawned);}
    }
    static string Save(RuntimeFixture f,World w)
    {
        string path=Path.Combine(f.WorkingDirectory,"priest-paid-save.xml");var e=new Envelope(w);
        try{Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref e,"data",w);foreach(var v in new ILoadReferenceable[]{w.Pawn,w.Patient,w.Pawn.Map})Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(v,v.GetUniqueLoadID());Scribe.saver.FinalizeSaving();}
        finally{Scribe.ForceStop();}return File.ReadAllText(path);
    }
    static void Load(RuntimeFixture f,World w,string xml)
    {
        string path=Path.Combine(f.WorkingDirectory,"priest-paid-load.xml");File.WriteAllText(path,xml);Envelope? e=null;
        try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref e,"data",w);var directory=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;
            foreach(var v in new ILoadReferenceable[]{w.Pawn,w.Patient,w.Pawn.Map})directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory,[v]);Scribe.loader.FinalizeLoading();if(w.Driver!=null)StripGraphics(w.Driver);}
        finally{Scribe.ForceStop();}
    }
}
