using System.Reflection;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI;

namespace RWoM.RegressionTests;

// Actual earned owner, native wait/job, Need, injury healing, ref damage and Scribe.
// Reuses accepted fixture controls: future campaign/readiness, headless graphics/
// health notification, and explicit existing-shield prefixes. No Vigil mock.
internal static class ReforgePriestVigilTests
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    static Type T(string n)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Call(string t,string m,params object?[] a)=>Check.NotNull(T(t).GetMethod(m,F),m).Invoke(null,a);
    static object? Invoke(object o,string m,params object?[] a)=>Check.NotNull(o.GetType().GetMethod(m,F),m).Invoke(o,a);
    static V Get<V>(object o,string n)=>(V)Check.NotNull(o.GetType().GetProperty(n,F),n).GetValue(o)!;
    static void Set(object o,string n,object? v)=>FleshStatTests.Set(o,n,v!);
    static object Kind(int k)=>Enum.ToObject(T("PriestCastKind"),k);
    static void Near(float e,float a,string why)=>FleshStatTests.Near(e,a,why);
    static void Hook(string n,Action? a)=>typeof(ReforgeInnerFireSourceTests).GetField(n,F)!.SetValue(null,a);
    static void Strip(JobDriver d){foreach(var t in (List<Toil>)typeof(JobDriver).GetField("toils",F)!.GetValue(d)!){t.preTickActions?.Clear();t.preTickIntervalActions?.Clear();}}
    static void Run(RuntimeFixture f,Action<World> body,bool future=true)
    {
        Action<ReforgePriestPaidCoreTests.World> action=b=>{
            if(future)for(int day=44;day<100;day++)typeof(ReforgeTreeTests).GetMethod("CreditDay",F)!.Invoke(null,[b.Ledger,day,"Priest"]);
            using var w=new World(f,b);body(w);
        };
        typeof(ReforgePriestPaidCoreTests).GetMethod("Run",F)!.Invoke(null,[f,action,true,future]);
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgePriestVigil.EarnedUltimateNoFreeRank",f=>Run(f,w=>{
            w.Wound();Check.Equal(false,w.Begin(),"rank0 is unavailable");w.EarnUltimate();Check.Equal(true,w.Begin(),"actual earned Ultimate admits cell ritual");
            Near(1,w.Mana.CurLevel,"begin only reserves metadata");w.Finish();Near(.4f,w.Mana.CurLevel,"one actual full payment");Check.Equal(1,Get<int>(w.Receipt!,"Rank"),"earned rank snapshotted");
        }));
        yield return new("ReforgePriestVigil.DefaultDormant",f=>Run(f,w=>{
            Check.Equal(false,w.Begin(),"campaign remains dormant");Near(1,w.Mana.CurLevel,"no implicit debit");Check.Equal<object?>(null,Call("PawnCareerRepository","TryGet",w.Pawn),"no implicit archive");
        },false));
        foreach(bool includeStart in new[]{false,true})yield return new("ReforgePriestVigil.Native300NoEarlyEffect."+includeStart,f=>Run(f,w=>{
            w.EarnUltimate();var h=w.Wound();w.Start();var driver=w.Driver;Check.Equal(300,driver.ticksLeftThisToil,"real wait duration");
            for(int tick=includeStart?100:101;tick<400;tick++)w.Tick(tick);
            Near(1,w.Mana.CurLevel,"no early payment");Near(100,h.Severity,"no early heal");Check.Equal<object?>(null,w.Effect,"no early pool");
            w.Tick(400);Near(.4f,w.Mana.CurLevel,"exact elapsed payment");Near(100,h.Severity,"no pulse zero");Check.Same(driver,w.Driver,"same driver enters channel");Check.Equal(2,driver.CurToilIndex,"active third toil");
            Check.Equal(120400,Get<int>(w.Receipt!,"CooldownUntil"),"independent success cooldown");Invoke(driver,"Complete");Near(.4f,w.Mana.CurLevel,"dispatch reentry never repays");
        }));
        foreach(string geometry in new[]{"pawn","outside","fog","walk","los"})yield return new("ReforgePriestVigil.CellGeometry."+geometry,f=>Run(f,w=>{
            w.EarnUltimate();LocalTargetInfo target=new(w.Patient.Position);
            if(geometry=="pawn")target=new(w.Patient);if(geometry=="outside")target=new(w.Pawn.Position+new IntVec3(6,0,0));
            if(geometry=="fog")Invoke(w.Defense,"Fog",true);if(geometry=="walk")Invoke(w.Defense,"Block",10000);if(geometry=="los")Invoke(w.Defense,"Wall");
            Check.Equal(false,w.Begin(target:target),"invalid cell geometry refuses before publication");Near(1,w.Mana.CurLevel,"unpublished refusal free");Check.Equal<object?>(null,w.Base.Core,"no generation consumed");
        }));
        yield return new("ReforgePriestVigil.CohortDeficitCenterDistanceIdNoForcedCaster",f=>Run(f,w=>{
            w.EarnUltimate();var a=w.Ally(31,3,0);var b=w.Ally(30,2,1);var c=w.Ally(29,4,0);var d=w.Ally(28,1,0);
            w.Wound().Severity=20;w.Wound(a).Severity=50;w.Wound(b).Severity=50;w.Wound(c).Severity=70;w.Wound(d).Severity=10;
            w.Start();w.Finish();Check.Equal(true,new[]{29,30,31,w.Patient.thingIDNumber}.SequenceEqual(w.Cohort),"deficit then center distance then native ID");
            Check.Equal(false,w.Cohort.Contains(w.Pawn.thingIDNumber),"healthy caster gets no forced slot");var late=w.Ally(27,2,0);var h=w.Wound(late);w.Tick(460);Near(100,h.Severity,"no late replacement");
        }));
        yield return new("ReforgePriestVigil.HealthyProactiveAndNativeZero",f=>Run(f,w=>{
            w.EarnUltimate();w.Patient.thingIDNumber=0;w.Start();w.Finish();Check.Equal(true,w.Cohort.Contains(0),"healthy native ID0 eligible");Near(100,w.Pool,"one proactive pool");
            var h=w.Wound();w.Tick(460);Near(98.8f,h.Severity,"later wound on fixed healthy ally eligible");w.Load(w.Save());w.Rebind();Check.Equal(true,w.Cohort.Contains(0),"native zero survives strict references");
        }));
        foreach(string loss in new[]{"radius","map","faction","dead"})yield return new("ReforgePriestVigil.TerminalMember."+loss,f=>Run(f,w=>{
            w.EarnUltimate();var h=w.Wound();w.Start();w.Finish();var pos=w.Patient.Position;var faction=w.Patient.Faction;
            if(loss=="radius")Set(w.Patient,"positionInt",w.Pawn.Position+new IntVec3(8,0,0));if(loss=="map")Set(w.Patient,"mapIndexOrState",(sbyte)-1);
            if(loss=="faction")Set(w.Patient,"factionInt",null);if(loss=="dead")Set(w.Patient.health,"healthState",PawnHealthState.Dead);
            w.Tick(460);Set(w.Patient,"positionInt",pos);Set(w.Patient,"mapIndexOrState",(sbyte)0);Set(w.Patient,"factionInt",faction);Set(w.Patient.health,"healthState",PawnHealthState.Mobile);
            w.Tick(520);Near(100,h.Severity,"exit is terminal even after return");Near(7,w.Hit(w.Patient,7).Amount,"terminal patient has no pool access");
        }));
        yield return new("ReforgePriestVigil.Slices25FinalTickHalfOpenBarrier",f=>Run(f,w=>{
            w.EarnUltimate();var h=w.Wound();w.Start();w.Finish();w.Tick(459);Near(100,h.Severity,"first slice waits60");
            for(int i=1;i<=24;i++){w.Tick(400+60*i);Near(100-1.2f*i,h.Severity,"exact scheduled allowance");w.Tick(400+60*i);Near(100-1.2f*i,h.Severity,"duplicate tick cannot replay");}
            w.Base.Now(1900);Near(5,w.Hit(w.Patient,5).Amount,"barrier half-open at expiry");w.Tick(1900);Near(70,h.Severity,"25th heal executes at1500");Check.Equal(true,w.Ended,"then terminal");w.Tick(1960);Near(70,h.Severity,"30 lifetime cap");
        }));
        yield return new("ReforgePriestVigil.SkippedAndUnusedSlicesExpire",f=>Run(f,w=>{
            w.EarnUltimate();w.Start();w.Finish();w.Tick(460);var h=w.Wound();w.Tick(581);Near(100,h.Severity,"missed due tick does not catch up");w.Tick(640);Near(98.8f,h.Severity,"one current allowance only");w.Tick(1901);Near(98.8f,h.Severity,"past final due cannot catch up");
        }));
        yield return new("ReforgePriestVigil.FourNativeOperationsAndDeterministicInjuryOrder",f=>Run(f,w=>{
            w.EarnUltimate();var injuries=Enumerable.Range(0,6).Select(_=>w.Wound()).ToArray();foreach(var h in injuries)h.Severity=.2f;
            w.Patient.health.hediffSet.hediffs.Reverse();w.Start();w.Finish();w.Tick(460);
            Check.Equal(4,w.Base.Heals,"at most four actual wound callbacks per patient slice");Near(.2f,injuries[4].Severity,"fifth exact native ID not touched");Near(.2f,injuries[5].Severity,"sixth exact native ID not touched");
        }));
        yield return new("ReforgePriestVigil.NoHandsArcaneScarOrExternalHealAmplification",f=>Run(f,w=>{
            w.EarnUltimate();var wound=w.Wound();var scar=w.Base.Wound(scar:true);w.Base.Native.EquipBonus(4f);w.Base.Native.Comp.ResolveEnchantments();w.Start();w.Finish();
            wound.Heal(10);w.Tick(460);Near(88.8f,wound.Severity,"independent other heal plus fixed1.2");Near(100,scar.Severity,"permanent scar untouched despite Hands5");Near(.4f,w.Mana.CurLevel,"fixed nominal cost");
        }));
        foreach(string callback in new[]{"save","throw","remove","replace","part","reentry"})yield return new("ReforgePriestVigil.SliceCallback."+callback,f=>Run(f,w=>{
            w.EarnUltimate();var h=w.Wound();w.Start();w.Finish();string? saved=null;var originalPart=h.Part;
            w.Base.Callback(h).After=()=>{w.Base.Callback(h).After=null;
                if(callback=="save")saved=w.Save();if(callback=="throw")throw new InvalidOperationException("Vigil native Heal uncertainty");
                if(callback=="remove")w.Patient.health.hediffSet.hediffs.Remove(h);
                if(callback=="replace"){w.Patient.health.hediffSet.hediffs.Remove(h);var replacement=w.Wound();replacement.loadID=h.loadID;}
                if(callback=="part")h.Part=originalPart.parent;if(callback=="reentry")Call("PriestGameplay","Tick",w.Pawn);
            };
            w.Tick(460);Check.Equal(1,w.Base.Heals,"slice claimed before native callback");
            if(saved!=null){w.Load(saved);w.Rebind();Check.Equal(true,w.Ended,"in-flight saved healing terminal");}
            if(callback!="reentry"){w.Tick(520);Check.Equal(1,w.Base.Heals,"uncertain observation stops later operations");}
            else {w.Tick(520);Check.Equal(2,w.Base.Heals,"next genuine due slice remains lawful");Near(97.6f,h.Severity,"no nested pulse");}
            Near(.4f,w.Mana.CurLevel,"no second payment or refund");
        }));
        yield return new("ReforgePriestVigil.SharedWardVigilOnePoolAndExhaustion",f=>Run(f,w=>{
            w.EarnUltimate();w.Base.Rank("ActiveB",1);Check.Equal(true,w.Begin(4),"Ward first");w.Finish();w.Mana.CurLevel=1;Check.Equal(true,w.Begin(5,2),"Vigil after Ward");w.Finish();
            Near(0,w.Hit(w.Patient,40).Amount,"larger original Vigil pool selected");Near(60,w.Pool,"one shared Vigil balance");Near(30,w.WardPool,"Ward untouched");
            Near(10,w.Hit(w.Patient,70).Amount,"one pool only despite Ward remainder capacity");Near(30,w.WardPool,"never second-pool remainder pass");
            var h=w.Wound();w.Tick(550);Near(98.8f,h.Severity,"pool exhaustion does not end healing");Near(0,w.Hit(w.Patient,10).Amount,"later independent hit may choose Ward");Near(20,w.WardPool,"shared index Ward debit");
        }));
        foreach(string mode in new[]{"none","full","skip","throw","nested"})yield return new("ReforgePriestVigil.OriginalHarmfulPressure."+mode,f=>Run(f,w=>{
            w.EarnUltimate();var h=w.Wound();w.Start();w.Finish();Set(w.Defense,"ShieldMode",mode);var exception=(Exception)w.Defense.GetType().GetField("NativeException",F)!.GetValue(w.Defense)!;
            if(mode=="throw"){Exception? actual=null;try{w.Hit(w.Pawn,10);}catch(Exception e){actual=e.GetBaseException();}Check.Same(exception,actual,"original native exception preserved");}
            else w.Hit(w.Pawn,10);
            Near(mode is "none" or "nested"?90:100,w.Pool,"triggering pool may spend10; nested patient cannot spend while pressure pending");Check.Equal(true,w.Ended,"positive original no-instigator pressure closes channel");Set(w.Defense,"ShieldMode","none");w.Tick(460);Near(100,h.Severity,"no pulse after pressure");Near(5,w.Hit(w.Patient,5).Amount,"no later barrier");Near(.4f,w.Mana.CurLevel,"active stop no second fee");
        }));
        yield return new("ReforgePriestVigil.HelpfulPressureAndReadOnlyMedicalGetter",f=>Run(f,w=>{
            using var medical=(IDisposable)Activator.CreateInstance(typeof(ReforgePriestMedicalPassivesTests).GetNestedType("World",F)!,F,null,[w.Base],null)!;
            w.EarnUltimate();var h=w.Wound();w.Start();w.Finish();w.Hit(w.Pawn,7,true);
            Near(1,(float)typeof(ReforgePriestMedicalPassivesTests).GetMethod("Speed",F)!.Invoke(null,[w.Pawn,StatDefOf.MedicalTendQuality,10000])!,"real native getter through accepted medical patch fixture");
            Check.Equal(false,w.Ended,"helpful hit and getter are not performed medical action");w.Tick(460);Near(98.8f,h.Severity,"channel continues");
        }));
        foreach(string loss in new[]{"move","down","dead","despawn","owner","need","job"})yield return new("ReforgePriestVigil.ActiveInterruption."+loss,f=>Run(f,w=>{
            w.EarnUltimate();var h=w.Wound();w.Start();w.Finish();
            if(loss=="move")Set(w.Pawn,"positionInt",w.Pawn.Position+new IntVec3(1,0,0));if(loss=="down")Set(w.Pawn.health,"healthState",PawnHealthState.Down);
            if(loss=="dead")Set(w.Pawn.health,"healthState",PawnHealthState.Dead);if(loss=="despawn")Set(w.Pawn,"mapIndexOrState",(sbyte)-1);
            if(loss=="owner")w.Pawn.story.traits.allTraits.Clear();if(loss=="need")w.Pawn.needs.AllNeeds.Remove(w.Mana);if(loss=="job")w.Driver.EndJobWith(JobCondition.InterruptForced);
            w.Tick(460);Near(100,h.Severity,"lost channel does not heal");Near(.4f,w.Mana.CurLevel,"no active fee/refund");Check.Equal(true,w.Ended,"permanent active termination");
        }));
        yield return new("ReforgePriestVigil.OwnedAttemptRefusesAndNativeJobEndsBeforeReplacement",f=>Run(f,w=>{
            w.EarnUltimate();var h=w.Wound();w.Start();w.Finish();w.Mana.CurLevel=1;
            Check.Equal(false,w.Begin(0,2),"owned Begin attempt refuses during channel");Check.Equal(false,w.Ended,"refused preview does not destroy paid channel");w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);Check.Equal(true,w.Ended,"actual native job interruption ends channel");
            Check.Equal(true,w.Begin(0,2),"new owned job after actual interruption");Near(100,h.Severity,"replacement still prepares");w.Finish();Check.Equal(true,h.Severity<100,"replacement genuine healing executes");Near(.72f,w.Mana.CurLevel,"replacement only charges its own cost");
        }));
        yield return new("ReforgePriestVigil.CircleMutualExclusionAndSingleLane",f=>Run(f,w=>{
            w.EarnUltimate();w.Wound();Check.Equal(true,w.Begin(1),"Circle");w.Finish();w.Mana.CurLevel=1;Check.Equal(false,w.Begin(5,2),"active own Circle refuses Vigil");
            Invoke(Get<object>(w.Core,"Circle"),"Retire");Check.Equal(true,w.Begin(5,2),"retired Circle frees ritual");foreach(int kind in Enumerable.Range(0,6))Check.Equal(false,w.Begin(kind,3),"one pending lane across all six");
        }));
        foreach(string cancellation in new[]{"move","job","owner"})yield return new("ReforgePriestVigil.PreparationFeeOnce."+cancellation,f=>Run(f,w=>{
            w.EarnUltimate();w.Wound();w.Start();var driver=w.Driver;w.Base.Now(150);
            if(cancellation=="move")Set(w.Pawn,"positionInt",w.Pawn.Position+new IntVec3(1,0,0));if(cancellation=="job")driver.EndJobWith(JobCondition.InterruptForced);if(cancellation=="owner")w.Pawn.story.traits.allTraits.Clear();
            w.Tick(150);Near(.94f,w.Mana.CurLevel,"published hold interruption pays6percent");Check.Equal(1L,Get<long>(w.Core,"EffectSequence"),"fee uses common global ID");Check.Equal(6150,Get<int>(w.Receipt!,"CooldownUntil"),"6000 interruption lockout");
            Invoke(driver,"Complete");Call("PaidPriestCoreCast","Cancel",driver);w.Tick(151);Near(.94f,w.Mana.CurLevel,"repeat finish cannot settle twice");Check.Equal<object?>(null,w.Effect,"fee creates no effect");
        }));
        yield return new("ReforgePriestVigil.HoldExcludesOrdinarySameFractionPayment",f=>Run(f,w=>{
            w.EarnUltimate();object?[] before=[w.Pawn,"Priest.HealingCircle",null];Check.Equal(true,(bool)Call("NativeManaPayment","TryPrepareFor",before)!,"old no-hold payment snapshot");w.Start();
            object?[] circle=[w.Pawn,"Priest.HealingCircle",null];Check.Equal(false,(bool)Call("NativeManaPayment","TryPrepareFor",circle)!,"same .60 fraction cannot consume Vigil hold");
            Check.Equal(false,(bool)Invoke(before[2]!,"TryDebit")!,"pre-hold snapshot stale");object?[] ordinary=[w.Pawn,"Priest.AdvancedHeal",null];Check.Equal(true,(bool)Call("NativeManaPayment","TryPrepareFor",ordinary)!,"unheld .40 may pay .28");
            Check.Equal(true,(bool)Invoke(ordinary[2]!,"TryDebit")!,"native ordinary debit");Near(.72f,w.Mana.CurLevel,"one amount");w.Finish();Near(.12f,w.Mana.CurLevel,"fullcommit alone consumes own selected hold");
        }));
        yield return new("ReforgePriestVigil.FeeThenFullInterleavesCommonIds",f=>Run(f,w=>{
            w.EarnUltimate();w.Wound();w.Start();w.Base.Now(150);w.Driver.EndJobWith(JobCondition.InterruptForced);Near(.94f,w.Mana.CurLevel,"first fee");
            Check.Equal(false,w.Begin(5,2,2),"interruption lockout enforced");w.Base.Now(6150);w.Mana.CurLevel=1;Check.Equal(true,w.Begin(0,2),"independent ordinary kind after fee");w.Finish();
            w.Mana.CurLevel=1;Check.Equal(true,w.Begin(5,3,2),"next same-kind sequence after fee");w.Finish();Check.Equal(3L,Get<long>(w.Core,"EffectSequence"),"fee ordinary full share allocator");Check.Equal(2L,Get<long>(w.Receipt!,"Sequence"),"fee and full share Vigil local sequence");Near(.4f,w.Mana.CurLevel,"full price after earlier fee");
        }));
        foreach(string seam in new[]{"setter","UseMagicPower"})yield return new("ReforgePriestVigil.UnavoidableReductionFeeOrdering."+seam,f=>Run(f,w=>{
            w.EarnUltimate();w.Mana.CurLevel=.7f;w.Start();w.Base.Now(150);if(seam=="setter")w.Mana.CurLevel=.55f;else w.Mana.UseMagicPower(.15f);
            Near(.49f,w.Mana.CurLevel,"fee .06 then original .15 delta exactly once");Check.Equal(1L,Get<long>(w.Core,"EffectSequence"),"single claimed fee despite setter double entry");w.Tick(151);Near(.49f,w.Mana.CurLevel,"finish no second debit");
        }));
        yield return new("ReforgePriestVigil.HoldAllowsRecoveryAndNeutralRefresh",f=>Run(f,w=>{
            w.EarnUltimate();w.Start();w.Mana.CurLevel=1.2f;w.Base.Native.Comp.ResolveEnchantments();Near(1.2f,w.Mana.CurLevel,"positive gain and neutral refresh remain real");Check.Equal("Preparing",Get<object>(w.Base.Pending!,"Status").ToString(),"neutral frame preserves hold");w.Finish();Near(.6f,w.Mana.CurLevel,"nominal .60 debit without gain suppression");
        }));
        yield return new("ReforgePriestVigil.CapacitySaturatedFeeBeforeFrameRecapture",f=>Run(f,w=>{
            w.EarnUltimate();w.Mana.CurLevel=2;w.Start();w.Base.Rank("ResourceDiscipline",1);w.Base.Native.Comp.ResolveEnchantments();Near(1.94f,w.Mana.CurLevel,"old frame .06 fee recaptured, no refill");Near(1.02f,w.Mana.MaxLevel,"new native capacity after settlement");Check.Equal(1L,Get<long>(w.Core,"EffectSequence"),"capacity change claims one fee");w.Base.Native.Comp.ResolveEnchantments();Near(1.94f,w.Mana.CurLevel,"repeat neutral refresh no second fee");
        }));
        yield return new("ReforgePriestVigil.NativeNeedReplacementNeverCharged",f=>Run(f,w=>{
            w.EarnUltimate();w.Start();var replacement=new Need_Mana(w.Pawn);w.Pawn.needs.AllNeeds.Remove(w.Mana);w.Pawn.needs.AllNeeds.Add(replacement);replacement.CurLevel=.9f;w.Tick(150);
            Near(.9f,replacement.CurLevel,"never debit foreign replacement");Near(1,w.Mana.CurLevel,"lost original exact authority not invented");Check.Equal("Faulted",Get<object>(w.Receipt!,"Status").ToString(),"terminal uncertain fee, no debt/retry");
        }));
        yield return new("ReforgePriestVigil.LoadPreparationSavedNativeFrameFeeOnce",f=>Run(f,w=>{
            w.EarnUltimate();w.Base.Rank("ResourceDiscipline",1);w.Base.Native.Comp.ResolveEnchantments();w.Mana.CurLevel=2.04f;w.Start();for(int tick=101;tick<=125;tick++)w.Tick(tick);
            Check.Equal("Preparing",Get<object>(w.Base.Pending!,"Status").ToString(),"uninterrupted actual native preparation before save");Near(2.04f,w.Mana.CurLevel,"no pre-save interruption fee");Check.Equal(275,w.Driver.ticksLeftThisToil,"25 actual native ticks before save");string saved=w.Save();
            w.Load(saved);Near(2.04f,w.Mana.CurLevel,"LoadingVars cleanup never charges old or loaded frame");Near(1.02f,w.Base.Native.Comp.maxMP,"actual saved comp frame restored before rebind");w.Rebind();Near(1.9788f,w.Mana.CurLevel,"6percent frozen1.02 before resource reconstruction");
            Check.Equal(1L,Get<long>(w.Core,"EffectSequence"),"loaded interruption same allocator");w.Load(w.Save());w.Rebind();w.Tick(500);Near(1.9788f,w.Mana.CurLevel,"roundtrip and tick never retry/refund");Check.Equal<object?>(null,w.Effect,"load prep cannot manufacture active effect");
        }));
        foreach(string frame in new[]{"missing","mismatch","invalid"})yield return new("ReforgePriestVigil.LoadFrameRefusal."+frame,f=>Run(f,w=>{
            w.EarnUltimate();w.Start();var xml=w.Xml();var native=xml.SelectSingleNode("//nativeMaxMP")!;if(frame=="missing")native.ParentNode!.RemoveChild(native);else native.InnerText=frame=="mismatch"?"0.5":"NaN";
            w.Load(xml.OuterXml);float amount=w.Mana.CurLevel;Call("PriestGameplay","Rebind",w.Pawn);Near(amount,w.Mana.CurLevel,"invalid saved frame must not debit or refill");Check.Equal("Faulted",Get<object>(w.Receipt!,"Status").ToString(),"unsettleable held preparation terminal");
        }));
        foreach(string callback in new[]{"claimSave","setterBefore","setterAfter","throw","reentry"})yield return new("ReforgePriestVigil.FullPaymentCallback."+callback,f=>Run(f,w=>{
            w.EarnUltimate();w.Start();var driver=w.Driver;string? saved=null;
            Hook("BeforeDebit",()=>{Hook("BeforeDebit",null);Check.Equal("Claimed",Get<object>(w.Receipt!,"Status").ToString(),"durable claim precedes callback");if(callback=="claimSave")saved=w.Save();if(callback=="throw")throw new InvalidOperationException("Vigil debit uncertainty");if(callback=="reentry")Invoke(driver,"Complete");});
            if(callback=="setterBefore")w.Base.SetterBefore=()=>saved=w.Save();if(callback=="setterAfter")w.Base.SetterAfter=()=>saved=w.Save();w.Finish();w.Base.SetterBefore=w.Base.SetterAfter=null;
            Near(callback=="throw"?1:.4f,w.Mana.CurLevel,"single full payment");if(saved!=null){w.Load(saved);w.Rebind();Check.Equal("Faulted",Get<object>(w.Receipt!,"Status").ToString(),"in-flight full claim terminal on load");float amount=w.Mana.CurLevel;w.Tick(500);Near(amount,w.Mana.CurLevel,"no replay/refund");}
        }));
        yield return new("ReforgePriestVigil.ActiveSaveExactJobAndCursor",f=>Run(f,w=>{
            w.EarnUltimate();var h=w.Wound();w.Start();w.Finish();w.Tick(460);w.Load(w.Save());w.Rebind();w.Tick(460);Near(98.8f,h.Severity,"loaded claimed cursor not replayed");w.Tick(520);Near(97.6f,h.Severity,"exact loaded active job resumes next slice");Near(.4f,w.Mana.CurLevel,"no second full payment");
        }));
        yield return new("ReforgePriestVigil.ActiveLoadMissingJobConservativeEnd",f=>Run(f,w=>{
            w.EarnUltimate();var h=w.Wound();w.Start();w.Finish();w.Load(w.Save());Set(w.Pawn.jobs,"curJob",null);Set(w.Pawn.jobs,"curDriver",null);w.Rebind();w.Tick(460);Near(100,h.Severity,"missing exact channel job does not resume");Near(.4f,w.Mana.CurLevel,"no refund or interruption fee");Check.Equal(true,w.Ended,"loaded channel terminal");
        }));
        foreach(int version in new[]{1,2})yield return new("ReforgePriestVigil.ExplicitV3UpgradePreservesOldWire."+version,f=>Run(f,w=>{
            w.EarnUltimate();w.Wound();if(version==2)w.Base.Rank("ActiveB",1);Check.Equal(true,w.Begin(version==1?0:4),"old ordinary kind");w.Finish();var old=w.Xml().SelectSingleNode("//priestCore")!;Check.Equal(version.ToString(),old["schema"]!.InnerText,"old wire version");string exact=old.OuterXml;
            w.Load(w.Save());w.Rebind();Check.Equal(exact,w.Xml().SelectSingleNode("//priestCore")!.OuterXml,"no automatic upgrade on load/resave");w.Mana.CurLevel=1;Check.Equal(true,w.Begin(5,2),"first admitted Vigil upgrades");Check.Equal("3",w.Xml().SelectSingleNode("//priestCore/schema")!.InnerText,"explicit v3 envelope");w.Finish();Check.Equal(2L,Get<long>(w.Core,"EffectSequence"),"shared ID after upgrade");
        }));
        yield return new("ReforgePriestVigil.LaterDefenseNeverDowngradesV3",f=>Run(f,w=>{
            w.EarnUltimate();w.Base.Rank("ActiveB",1);w.Start();w.Finish();w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);w.Mana.CurLevel=1;Check.Equal(true,w.Begin(4,2),"later Ward after channel");w.Finish();Check.Equal("3",w.Xml().SelectSingleNode("//priestCore/schema")!.InnerText,"monotonic envelope upgrade");Check.Equal(2L,Get<long>(w.Core,"EffectSequence"),"shared later Ward ID");w.Load(w.Save());w.Rebind();Check.Equal(true,Get<bool>(w.Base.Archive,"IsValid"),"v3 retained Vigil history and Ward validates");
        }));
        foreach(string malformed in new[]{"unknown","duplicate","null","foreign","kind6","sum","missingEffect","pendingVersion","overflow"})yield return new("ReforgePriestVigil.StrictV3."+malformed,f=>Run(f,w=>{
            w.EarnUltimate();w.Start();w.Finish();var xml=w.Xml();var core=xml.SelectSingleNode("//priestCore")!;
            switch(malformed){case "unknown":core.AppendChild(xml.CreateElement("other"));break;case "duplicate":core.AppendChild(core["vigil"]!.CloneNode(true));break;
                case "null":core["vigilEffect"]!.RemoveAll();((XmlElement)core["vigilEffect"]!).SetAttribute("IsNull","True");break;case "foreign":core["familyId"]!.InnerText="InnerFire";break;
                case "kind6":core["vigil"]!["kind"]!.InnerText="6";break;case "sum":core["effectSequence"]!.InnerText="2";break;case "missingEffect":core.RemoveChild(core["vigilEffect"]!);break;
                case "pendingVersion":core["pending"]!["schema"]!.InnerText="2";break;case "overflow":core["effectSequence"]!.InnerText="9223372036854775808";break;}
            w.Load(xml.OuterXml);Check.Equal(false,Get<bool>(w.Base.Archive,"IsValid"),"malformed closed v3 fails");Check.Equal(false,(bool)Call("PriestGameplay","Rebind",w.Pawn)!,"no malformed authority");w.Load(w.Save());Check.Equal(false,Get<bool>(w.Base.Archive,"IsValid"),"resave cannot repair");
        }));
        yield return new("ReforgePriestVigil.ReviewFix.HarmfulPressureCallbackSaveCannotResume",f=>Run(f,w=>{
            w.EarnUltimate();var wound=w.Wound();w.Start();w.Finish();string? saved=null;bool captured=false;
            using(var hook=new PressureSaveHook(p=>{
                if(p!=w.Pawn)return;
                captured=Get<object?>(w.Effect!,"Pressure")!=null;
                Check.Equal(true,captured,"actual native prefix follows captured original harmful pressure");
                Check.Equal(false,w.Ended,"triggering pool remains eligible until hit settlement");saved=w.Save();
            }))w.Hit(w.Pawn,10);
            Check.Equal(true,captured,"native harmful-hit callback executed");Check.Equal(true,w.Ended,"original finalizer closes live channel");
            w.Load(Check.NotNull(saved,"saved inside actual native harmful hit"));w.Rebind();Check.Equal(true,w.Ended,"loaded observed harmful pressure remains terminal");
            w.Tick(460);Near(100,wound.Severity,"no post-load pulse from interrupted channel");Near(7,w.Hit(w.Patient,7).Amount,"no restored interrupted barrier");Near(.4f,w.Mana.CurLevel,"no fee refund or replay");
        }));
        yield return new("ReforgePriestVigil.ReviewFix.UnpaidCanceledPreparationRejected",f=>Run(f,w=>{
            w.EarnUltimate();w.Start();var xml=w.Xml();xml.SelectSingleNode("//priestCore/pending/status")!.InnerText="4";
            w.Load(xml.OuterXml);Check.Equal(false,Get<bool>(w.Base.Archive,"IsValid"),"Vigil cannot have ordinary free-cancellation status without receipt");
            Check.Equal(false,(bool)Call("PriestGameplay","Rebind",w.Pawn)!,"forged unpaid cancellation cannot authorize new owner work");
            w.Load(w.Save());Check.Equal(false,Get<bool>(w.Base.Archive,"IsValid"),"resave cannot launder free cancellation");Near(1,w.Mana.CurLevel,"corrupt archive never charges or repairs");
        }));
    }

    static Action<Pawn>? pressureSave;
    static void SaveInsidePressure(Pawn __instance)=>pressureSave?.Invoke(__instance);
    sealed class PressureSaveHook:IDisposable
    {
        readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;readonly object harmony;readonly string id="priest.vigil.pressure.save."+Guid.NewGuid();
        internal PressureSaveHook(Action<Pawn> callback)
        {
            pressureSave=callback;harmony=Activator.CreateInstance(ht,id)!;
            var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgePriestVigilTests).GetMethod(nameof(SaveInsidePressure),F)!)!;
            // Production pressure capture uses First(800); this observational native
            // prefix uses Last(0), before original/postfix/finalizer. It never skips
            // the native call or edits damage/absorbed state.
            hm.GetType().GetField("priority")!.SetValue(hm,0);
            ht.GetMethod("Patch")!.Invoke(harmony,[typeof(Pawn).GetMethod("PreApplyDamage")!,hm,null,null,null]);
        }
        public void Dispose(){pressureSave=null;ht.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);}
    }

    sealed class World:IDisposable
    {
        internal readonly ReforgePriestPaidCoreTests.World Base;internal readonly object Defense;readonly RuntimeFixture fixture;
        internal Pawn Pawn=>Base.Pawn;internal Pawn Patient=>Base.Patient;internal Need_Mana Mana=>Base.Mana;internal object Core=>Base.Core!;internal JobDriver Driver=>Base.Driver!;
        internal object? Receipt=>Base.Core==null?null:Invoke(Core,"ReceiptOrdinary",Kind(5));internal object? Effect=>Base.Core==null?null:Get<object?>(Core,"VigilEffect");
        internal bool Ended=>Get<bool>(Effect!,"Ended");internal float Pool=>Get<float>(Get<object>(Effect!,"Pool"),"Remaining");internal float WardPool=>Get<float>(Get<object>(Get<object>(Core,"WardEffect"),"Pool"),"Remaining");
        internal int[] Cohort=>((IEnumerable<int>)Get<object>(Effect!,"CohortIds")).ToArray();
        internal World(RuntimeFixture f,ReforgePriestPaidCoreTests.World b){fixture=f;Base=b;Defense=Activator.CreateInstance(typeof(ReforgePriestDefensiveIntegrationTests).GetNestedType("World",F)!,F,null,[f,b],null)!;}
        internal void EarnUltimate(){typeof(ReforgeTreeTests).GetMethod("Prerequisites",F)!.Invoke(null,[Base.Ledger,"Priest"]);typeof(ReforgeTreeTests).GetMethod("Receipts",F)!.Invoke(null,[Base.Ledger,"Priest"]);Base.Rank("Ultimate",1);}
        internal Pawn Ally(int id,int dx,int dz)=>(Pawn)Invoke(Defense,"Ally",id,dx,dz)!;
        internal Hediff_Injury Wound(Pawn? p=null)=>Base.Wound(p);
        internal bool Begin(int k=5,long generation=1,long sequence=1,LocalTargetInfo? target=null)=>(bool)Call("PaidPriestCoreCast","BeginOrdinary",Pawn,Kind(k),target??(k is 1 or 5?new LocalTargetInfo(Patient.Position):new LocalTargetInfo(Patient)),generation,sequence)!;
        internal void Start(){Check.Equal(true,Begin(),"earned Vigil BeginOrdinary(kind5) admitted");Strip(Driver);}
        internal void Finish(){Strip(Driver);int until=Get<int>(Base.Pending!,"StartTick")+Get<int>(Base.Pending!,"Duration");for(int tick=Find.TickManager.TicksGame+1;tick<=until;tick++)Tick(tick);}
        internal void Tick(int tick)=>Base.Tick(tick);
        internal DamageInfo Hit(Pawn p,float amount,bool helpful=false)=>(DamageInfo)Invoke(Defense,"Hit",p,amount,helpful)!;
        internal void Rebind()=>Check.Equal(true,(bool)Call("PriestGameplay","Rebind",Pawn)!,"actual production rebind");
        IEnumerable<ILoadReferenceable> References()=>((IEnumerable<Pawn>)Defense.GetType().GetField("Patients",F)!.GetValue(Defense)!).Cast<ILoadReferenceable>().Append(Pawn.Map);
        internal string Save(){string path=Path.Combine(fixture.WorkingDirectory,"priest-vigil-save.xml");var e=new Envelope(this);try{Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref e,"data",this);foreach(var v in References())Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(v,v.GetUniqueLoadID());Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}return File.ReadAllText(path);}
        internal XmlDocument Xml(){var xml=new XmlDocument();xml.LoadXml(Save());return xml;}
        internal void Load(string xml){string path=Path.Combine(fixture.WorkingDirectory,"priest-vigil-load.xml");File.WriteAllText(path,xml);Envelope? e=null;try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref e,"data",this);var directory=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;foreach(var v in References())directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory,[v]);Scribe.loader.FinalizeLoading();if(Base.Driver!=null)Strip(Base.Driver);}finally{Scribe.ForceStop();}}
        public void Dispose(){Hook("OnPayment",null);Hook("BeforeDebit",null);Base.SetterBefore=Base.SetterAfter=null;((IDisposable)Defense).Dispose();}
    }
    sealed class Envelope:IExposable
    {
        readonly World world;readonly ReforgePriestPaidCoreTests.Envelope core;
        public Envelope(World w){world=w;core=new(w.Base);}
        public void ExposeData(){core.ExposeData();
            // CompAbilityUserMagic.ExposeData saves maxMP in native full-pawn saves.
            // This focused envelope includes that real field; absence loads NaN so
            // an incomplete native frame cannot be mistaken for a valid fixture.
            Scribe_Values.Look(ref world.Base.Native.Comp.maxMP,"nativeMaxMP",float.NaN,true);
        }
    }
}
