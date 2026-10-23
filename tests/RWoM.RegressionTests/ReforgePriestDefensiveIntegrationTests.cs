using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI;

namespace RWoM.RegressionTests;

// Uses the accepted future-Game/readiness fixture. The owner, ledger, resource
// resolution, native job, debit, AddHediff, cached bleeding and Scribe are real.
internal static class ReforgePriestDefensiveIntegrationTests
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    const string Marker="TM_ReforgePriestTriageV1";
    static readonly int[] Durations=[150,240,360,60,90,300];
    static readonly int[] Cooldowns=[480,3600,36000,1800,2700,120000];
    static readonly float[] Costs=[.28f,.60f,.80f,.20f,.25f,.60f];
    const string StableHookOwner="priest.defense.native.stable";
    static object? stableHarmony;
    // Match production startup: install before native consumers are compiled and
    // keep these production hooks while Worlds scope only controlled fixture data.
    internal static void Initialize()
    {
        if(stableHarmony!=null)return;
        var names=new[]{"PriestTriageBleedPatch","PriestDefensiveDamagePatch"};
        var types=names.Select(n=>typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n)).ToArray();
        if(types.All(t=>t==null))return; // Older DLLs retain ordinary per-case missing-feature RED.
        if(types.Any(t=>t==null))throw new InvalidOperationException("Incomplete defensive native hook types: "+string.Join(", ",names.Where((_,i)=>types[i]==null)));
        var ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;var harmony=Activator.CreateInstance(ht,StableHookOwner)!;
        try{
            foreach(var type in types){var processor=ht.GetMethod("CreateClassProcessor")!.Invoke(harmony,[type])!;processor.GetType().GetMethod("Patch")!.Invoke(processor,null);}
            stableHarmony=harmony;
        }catch{
            ht.GetMethod("UnpatchAll")!.Invoke(harmony,[StableHookOwner]);throw;
        }
    }
    static Type T(string n)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Call(string t,string m,params object?[] a)=>Check.NotNull(T(t).GetMethod(m,F),m).Invoke(null,a);
    static object? Invoke(object o,string m,params object?[] a)=>Check.NotNull(o.GetType().GetMethod(m,F),m).Invoke(o,a);
    static V Get<V>(object o,string n)=>(V)Check.NotNull(o.GetType().GetProperty(n,F),n).GetValue(o)!;
    static void Set(object o,string n,object? v)=>FleshStatTests.Set(o,n,v!);
    static object Kind(int k)=>Enum.ToObject(T("PriestCastKind"),k);
    static void Near(float e,float a,string why)=>FleshStatTests.Near(e,a,why);
    static void Hook(string n,Action? a)=>typeof(ReforgeInnerFireSourceTests).GetField(n,F)!.SetValue(null,a);
    static void Strip(JobDriver d){foreach(var t in (List<Toil>)typeof(JobDriver).GetField("toils",F)!.GetValue(d)!){t.preTickActions?.Clear();t.preTickIntervalActions?.Clear();}}
    static Action<Hediff>? onAdd;
    static void Added(Hediff __instance){if(__instance.def.defName==Marker)onAdd?.Invoke(__instance);}
    static void Run(RuntimeFixture f,Action<World> body,bool future=true)
    {
        T("PriestOwnedCastPolicy");T("PriestDefensiveState");
        Action<ReforgePriestPaidCoreTests.World> a=core=>{
            if(future)for(int day=44;day<100;day++)typeof(ReforgeTreeTests).GetMethod("CreditDay",F)!.Invoke(null,[core.Ledger,day,"Priest"]);
            using var w=new World(f,core);body(w);
        };
        typeof(ReforgePriestPaidCoreTests).GetMethod("Run",F)!.Invoke(null,[f,a,true,future]);
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgePriestDefenses.ClosedMetadataAndCoreCompatibility",f=>Run(f,w=>{
            Check.Equal("AdvancedHeal,HealingCircle,Purify,Triage,Ward,Vigil",string.Join(",",Enum.GetNames(T("PriestCastKind"))),"closed six owned kinds");
            Check.Equal("AdvancedHeal,HealingCircle,Purify",string.Join(",",Enum.GetNames(T("PriestCoreKind"))),"accepted core wire remains three");
            for(int k=0;k<=6;k++){
                object?[] args=[Kind(k),null];bool valid=(bool)Call("PriestOwnedCastPolicy","TryGet",args)!;
                Check.Equal(k<6,valid,"closed metadata kind "+k);
                if(valid){Near(Costs[k],Get<float>(args[1]!,"ManaFraction"),"authored cost");Check.Equal(Durations[k],Get<int>(args[1]!,"PreparationTicks"),"authored duration");Check.Equal(Cooldowns[k],Get<int>(args[1]!,"CooldownTicks"),"authored cooldown");}
                if(k>=3)Check.Equal<object?>(null,Call("PriestCorePolicy","Create",Enum.ToObject(T("PriestCoreKind"),k),0,0,1f),"core policy rejects general kind");
            }
            object?[] price=["Priest.Triage",0f,0];Check.Equal(true,(bool)Call("PriestCastPolicy","TryGet",price)!,"one existing payment price table");Near(.20f,(float)price[1]!,"fixed Triage price");
            price=["Priest.Ward",0f,0];Check.Equal(true,(bool)Call("PriestCastPolicy","TryGet",price)!,"Ward authored ID");Near(.25f,(float)price[1]!,"fixed Ward price");
            foreach(string id in new[]{"Priest.Resurrection","Priest.Ward.0.01","Ward"}){price=[id,0f,0];Check.Equal(false,(bool)Call("PriestCastPolicy","TryGet",price)!,"no arbitrary/future pricing");}
        }));
        foreach(int k in new[]{3,4})foreach(bool startTick in new[]{false,true})
            yield return new($"ReforgePriestDefenses.NativeDelay.{k}.{startTick}",f=>Run(f,w=>{
                w.Rank(k,1);var wound=w.Bleed();float raw=w.Patient.health.hediffSet.BleedRateTotal;Check.Equal(true,raw>0,"actual native bleed baseline");
                Check.Equal(true,w.Begin(k),"real shared native driver");var driver=w.Driver;Check.Equal(Durations[k],driver.ticksLeftThisToil,"exact wait");Strip(driver);
                for(int tick=startTick?100:101;tick<100+Durations[k];tick++)w.Tick(tick);
                Near(1,w.Mana.CurLevel,"no early debit");Near(raw,w.Patient.health.hediffSet.BleedRateTotal,"no early suppression");Check.Equal<object?>(null,w.Effect(k),"no early finite effect");
                w.Tick(100+Durations[k]);Near(1-Costs[k],w.Mana.CurLevel,"one native debit");w.Completed(k);
                Check.Equal(100+Durations[k]+Cooldowns[k],Get<int>(w.Receipt(k)!,"CooldownUntil"),"independent cooldown");
                Check.Equal(1L,Get<long>(w.Core,"EffectSequence"),"one common ID");Near(100,wound.Severity,"defense produces no HP");
                if(k==3){Near(0,w.Patient.health.hediffSet.BleedRateTotal,"real cached getter suppression");Check.Equal(1,w.Markers(w.Patient).Count,"one marker");}
                else Near(30,w.PoolRemaining,"one rank1 pool");
                Invoke(driver,"Complete");Near(1-Costs[k],w.Mana.CurLevel,"duplicate completion never pays");
            }));
        foreach(int k in new[]{3,4})yield return new($"ReforgePriestDefenses.ActualPurchasedRank.{k}",f=>{Run(f,w=>{
            w.Bleed();Check.Equal(false,w.Begin(k),"no free defensive rank0");w.Rank(k,1);Check.Equal(true,w.Begin(k),"actual earned purchase grants action");w.Finish();w.Completed(k);
            Check.Equal(1,Get<int>(w.Receipt(k)!,"Rank"),"snapshot actual rank");
        });PatientZeroVectors(f,k);});
        foreach(int k in new[]{3,4})yield return new($"ReforgePriestDefenses.NegativeNativePotencyDoesNotGateDefense.{k}",f=>Run(f,w=>{
            w.Rank(k,1);w.Bleed();w.Base.Native.EquipBonus(-2f);w.Base.Native.Comp.ResolveEnchantments();Check.Equal(true,w.Base.Native.Comp.arcaneDmg<0,"real negative native potency");
            Check.Equal(true,w.Begin(k),"unused native A is not defensive admission");w.Finish();w.Completed(k);Near(1-Costs[k],w.Mana.CurLevel,"same actual resource payment");
        }));
        yield return new("ReforgePriestDefenses.DefaultDormant",f=>Run(f,w=>{
            foreach(int k in new[]{3,4})Check.Equal(false,w.Begin(k),"unreleased owner cannot cast");Near(1,w.Mana.CurLevel,"no dormant debit");
        },false));
        foreach(int k in new[]{3,4})yield return new($"ReforgePriestDefenses.StrictGeometryAndPrimary.{k}",f=>Run(f,w=>{
            w.Rank(k,1);w.Bleed();var pos=w.Patient.Position;Set(w.Patient,"positionInt",w.Pawn.Position+new IntVec3(20,0,0));
            Check.Equal(false,w.Begin(k),"strict boundary");Set(w.Patient,"positionInt",pos);Check.Equal(false,w.Begin(k,target:new LocalTargetInfo(pos)),"single Pawn input only");
            w.Fog(true);Check.Equal(false,w.Begin(k),"actual native nonfog requirement");w.Fog(false);w.Block(10000);Check.Equal(false,w.Begin(k),"actual native walkability requirement");w.Block(0);
            var faction=w.Patient.Faction;Set(w.Patient,"factionInt",null);Check.Equal(false,w.Begin(k),"neutral is not defensive ally");Set(w.Patient,"factionInt",faction);
            Set(w.Patient.health,"healthState",PawnHealthState.Dead);Check.Equal(false,w.Begin(k),"dead primary refuses");Set(w.Patient.health,"healthState",PawnHealthState.Mobile);
            w.Wall();Check.Equal(false,w.Begin(k),"native full-wall shoot line refuses");
            w.Bleed(w.Pawn);Check.Equal(true,w.Begin(k,target:new LocalTargetInfo(w.Pawn)),"self bypasses targeting geometry");w.Finish();w.Completed(k);
        }));
        foreach(int rank in new[]{1,2,3})yield return new($"ReforgePriestDefenses.TriageFixedCohort.{rank}",f=>Run(f,w=>{
            w.Rank(3,rank);w.Bleed();var a=w.Ally(31,3,0);var b=w.Ally(30,0,3);var farther=w.Ally(29,4,0);w.Bleed(a,2);w.Bleed(b,2);w.Bleed(farther,2);
            Check.Equal(true,w.Begin(3),"Triage primary");w.Finish();w.Completed(3);
            int[] expected=new[]{w.Patient.thingIDNumber,30,31}.Take(rank).ToArray();Check.Equal(true,expected.SequenceEqual(w.Cohort(3)),"primary then bleed/distance/native ID ordering");
            var late=w.Ally(28,1,0);w.Bleed(late,20);w.Tick(161);Check.Equal(0,w.Markers(late).Count,"no late admission");
            Check.Equal(160+720,Get<int>(w.Effect(3)!,"ExpiryTick"),"fixed twelve seconds");
        }));
        foreach(int rank in new[]{1,2,3})yield return new($"ReforgePriestDefenses.WardFixedCohortAndCapacity.{rank}",f=>Run(f,w=>{
            w.Rank(4,rank);var a=w.Ally(31,3,0);var b=w.Ally(30,0,3);var c=w.Ally(29,4,0);w.Base.Wound(a).Severity=10;w.Base.Wound(b).Severity=10;w.Base.Wound(c).Severity=10;
            Check.Equal(true,w.Begin(4),"healthy proactive primary");w.Finish();w.Completed(4);
            Check.Equal(true,new[]{w.Patient.thingIDNumber,30,31}.SequenceEqual(w.Cohort(4)),"fixed primary then deficit/distance/native ID");Near(15+15*rank,w.PoolRemaining,"rank authored shared capacity");
        }));
        foreach(int k in new[]{3,4})yield return new($"ReforgePriestDefenses.Doctrine.{k}",f=>Run(f,w=>{
            w.Rank(k,1);w.Base.Rank(k==3?"DoctrineA":"DoctrineB",3);w.Bleed();
            if(k==3){Set(w.Patient,"positionInt",w.Pawn.Position+new IntVec3(29,0,0));Check.Equal(false,w.Begin(k),"strict maximum doctrine boundary");Set(w.Patient,"positionInt",w.Pawn.Position+new IntVec3(28,0,0));}
            Check.Equal(true,w.Begin(k),"actual doctrine");w.Finish();w.Completed(k);Check.Equal(3,Get<int>(w.Receipt(k)!,"DoctrineRank"),"actual doctrine snapshot");
            Check.Equal(100+Durations[k]+(k==3?720:1260),Get<int>(w.Effect(k)!,"ExpiryTick"),"authored duration");
        }));
        yield return new("ReforgePriestDefenses.SingleLaneAndInterleavedIds",f=>Run(f,w=>{
            w.Rank(3,1);w.Rank(4,1);w.Bleed();w.Base.Wound(scar:true);
            int[] order=[0,4,1,3,2];for(int i=0;i<order.Length;i++){
                int k=order[i];w.Mana.CurLevel=1;Check.Equal(true,w.Begin(k,i+1,1),"shared ordinary admission");
                foreach(int other in Enumerable.Range(0,5))Check.Equal(false,w.Begin(other,i+2,1),"one pending across five kinds");
                w.Finish();w.Completed(k);Check.Equal((long)i+1,Get<long>(w.Core,"EffectSequence"),"shared monotonic ID");Check.Equal((long)i+1,Get<long>(w.Receipt(k)!,"EffectIdentity"),"receipt owns common identity");Check.Equal(1L,Get<long>(w.Receipt(k)!,"Sequence"),"kind-local first receipt");
            }
            Check.Equal(false,Get<bool>(Get<object>(w.Core,"Circle"),"Ended"),"later kinds do not orphan Circle");Near(0,w.Patient.health.hediffSet.BleedRateTotal,"later Purify preserves Triage");Near(30,w.PoolRemaining,"later kinds preserve Ward");
        }));
        yield return new("ReforgePriestDefenses.Version1RoundtripAndExplicitUpgrade",f=>Run(f,w=>{
            w.Bleed();Check.Equal(true,w.Begin(0),"core only");w.Finish();var old=w.Xml();var node=old.SelectSingleNode("//priestCore")!;Check.Equal("1",node["schema"]!.InnerText,"original schema");
            string exact=node.OuterXml;w.Load(old.OuterXml);w.Rebind();Check.Equal(exact,w.Xml().SelectSingleNode("//priestCore")!.OuterXml,"v1 exact roundtrip without migration");
            var receipt=w.Receipt(0);w.Rank(4,1);w.Mana.CurLevel=1;Check.Equal(true,w.Begin(4,2),"first admitted defense");Check.Same(receipt!,w.Receipt(0),"upgrade preserves exact existing receipt");
            Check.Equal("2",w.Xml().SelectSingleNode("//priestCore/schema")!.InnerText,"explicit envelope v2");w.Finish();w.Completed(4);
            Check.Equal(2L,Get<long>(w.Core,"EffectSequence"),"no alternate allocator");
        }));
        foreach(int k in new[]{3,4})foreach(string failure in new[]{"secondary","primary","class","need"})
            yield return new($"ReforgePriestDefenses.FinalPlanRevalidation.{k}.{failure}",f=>Run(f,w=>{
                w.Rank(k,3);w.Bleed();var second=w.Ally(30,3,0);w.Bleed(second);var replacement=w.Ally(31,4,0);w.Bleed(replacement);
                Check.Equal(true,w.Begin(k),"prepare");Hook("OnPayment",()=>{if(new System.Diagnostics.StackTrace().GetFrames()!.Select(x=>x.GetMethod()).FirstOrDefault(m=>m?.DeclaringType==T("PaidPriestCoreCast"))?.Name!="Complete")return;Hook("OnPayment",null);
                    if(failure=="secondary")Set(second,"mapIndexOrState",(sbyte)-1);if(failure=="primary")Set(w.Patient,"mapIndexOrState",(sbyte)-1);
                    if(failure=="class")w.Pawn.story.traits.allTraits.Clear();if(failure=="need")w.Pawn.needs.AllNeeds.Remove(w.Mana);
                });w.Finish();Near(1,w.Mana.CurLevel,"final native callback invalidation remains free");Check.Equal(0L,Get<long>(w.Core,"EffectSequence"),"no claim after invalidation");Check.Equal(0,w.Markers(replacement).Count,"never replaces lost selected slot");
            }));
        foreach(int k in new[]{3,4})foreach(string boundary in new[]{"claimSave","setterBefore","setterAfter","throw","reentry"})
            yield return new($"ReforgePriestDefenses.PaymentBoundary.{k}.{boundary}",f=>Run(f,w=>{
                w.Rank(k,1);w.Bleed();string? saved=null;Check.Equal(true,w.Begin(k),"prepare");var driver=w.Driver;
                Hook("BeforeDebit",()=>{Hook("BeforeDebit",null);Check.Equal("Claimed",Get<object>(w.Receipt(k)!,"Status").ToString(),"receipt claimed before debit");Check.Equal("Dispatching",Get<object>(w.Base.Pending!,"Status").ToString(),"single pending latch");Check.Equal(true,Get<bool>(driver,"DispatchLatched"),"driver latch before setter");Check.Equal(true,Get<bool>(w.Base.Archive,"IsValid"),"claim/no-payload structurally valid");
                    if(boundary=="claimSave")saved=w.Save();if(boundary=="throw")throw new InvalidOperationException("defense native debit uncertainty");if(boundary=="reentry")Invoke(driver,"Complete");});
                if(boundary=="setterBefore")w.Base.SetterBefore=()=>saved=w.Save();if(boundary=="setterAfter")w.Base.SetterAfter=()=>saved=w.Save();w.Finish();w.Base.SetterBefore=w.Base.SetterAfter=null;
                Near(boundary=="throw"?1:1-Costs[k],w.Mana.CurLevel,"single actual debit");Check.Equal(boundary=="throw"?"Faulted":"Completed",Get<object>(w.Receipt(k)!,"Status").ToString(),"postclaim no retry");
                if(saved!=null){w.Load(saved);w.Rebind();Check.Equal("Faulted",Get<object>(w.Receipt(k)!,"Status").ToString(),"unresolved saved dispatch terminal");float mana=w.Mana.CurLevel;w.Tick(100+Durations[k]+1);Near(mana,w.Mana.CurLevel,"load never repeats/refunds payment");Near(w.RawBleed(w.Patient),w.Patient.health.hediffSet.BleedRateTotal,"uncertain load authorizes no suppression");}
            }));
        foreach(string callback in new[]{"save","throw","remove","replace","reentry"})
            yield return new("ReforgePriestDefenses.TriageAttachment."+callback,f=>Run(f,w=>{
                w.Rank(3,1);w.Bleed();string? saved=null;int additions=0;Check.Equal(true,w.Begin(3),"prepare");var driver=w.Driver;
                onAdd=h=>{additions++;Check.Equal("Paid",Get<object>(w.Receipt(3)!,"Status").ToString(),"paid before native AddHediff callback");Check.Equal(true,Get<bool>(w.Base.Archive,"IsValid"),"paid/attaching shape valid during callback");Near(.8f,w.Mana.CurLevel,"debit already observed");
                    if(callback=="save")saved=w.Save();if(callback=="throw")throw new InvalidOperationException("native marker uncertainty");if(callback=="remove")h.pawn.health.hediffSet.hediffs.Remove(h);
                    if(callback=="replace"){h.pawn.health.hediffSet.hediffs.Remove(h);h.pawn.health.hediffSet.hediffs.Add(new Hediff{pawn=h.pawn,def=h.def,loadID=h.loadID});}if(callback=="reentry")Invoke(driver,"Complete");};
                w.Finish();onAdd=null;Check.Equal(1,additions,"one native AddHediff operation");Near(.8f,w.Mana.CurLevel,"no retry/refund");
                if(callback is "throw" or "remove" or "replace"){Check.Equal("Faulted",Get<object>(w.Receipt(3)!,"Status").ToString(),"uncertain attachment terminal");Near(w.RawBleed(w.Patient),w.Patient.health.hediffSet.BleedRateTotal,"untrusted marker harmless");}
                if(saved!=null){w.Load(saved);w.Rebind();w.Tick(161);Check.Equal("Faulted",Get<object>(w.Receipt(3)!,"Status").ToString(),"saved attaching state cannot recreate marker");Near(w.RawBleed(w.Patient),w.Patient.health.hediffSet.BleedRateTotal,"loaded uncertain marker neutral");}
            }));
        foreach(string loss in new[]{"expiry","removal","owner","duplicate","clone","map"})
            yield return new("ReforgePriestDefenses.TriageImmediateAuthentication."+loss,f=>Run(f,w=>{
                w.Rank(3,1);var wound=w.Bleed();float raw=w.Patient.health.hediffSet.BleedRateTotal;Check.Equal(true,w.Begin(3),"prepare");w.Finish();Near(0,w.Patient.health.hediffSet.BleedRateTotal,"active suppression");var marker=w.Markers(w.Patient).Single();
                Near(1,marker.CurStage?.totalBleedFactor??1,"neutral native stage");
                if(loss=="expiry")w.Base.Now(880);if(loss=="removal")w.Patient.health.hediffSet.hediffs.Remove(marker);if(loss=="owner")w.Pawn.story.traits.allTraits.Clear();
                if(loss=="duplicate")w.Patient.health.hediffSet.hediffs.Add(new Hediff{pawn=w.Patient,def=marker.def,loadID=marker.loadID});
                if(loss=="clone")Set(w.Core,"triageEffect",Invoke(w.Effect(3)!,"MemberwiseClone"));if(loss=="map")Set(w.Pawn,"mapIndexOrState",(sbyte)-1);
                Near(raw,w.Patient.health.hediffSet.BleedRateTotal,"ordinary cached bleeding immediately, before cleanup tick");Near(100,wound.Severity,"no healing/aging/tending");
            }));
        yield return new("ReforgePriestDefenses.TriageActualFreshMissingPartAndSeal",f=>Run(f,w=>{
            w.Rank(3,1);var wound=w.Bleed();var missing=new Hediff_MissingPart{pawn=w.Patient,Part=wound.Part,loadID=981,def=new HediffDef{defName="DefenseMissing",hediffClass=typeof(Hediff_MissingPart),injuryProps=new InjuryProps{bleedRate=.01f}}};Set(missing,"isFreshInt",true);w.Patient.health.hediffSet.hediffs.Add(missing);w.InvalidateBleed(w.Patient);
            Check.Equal(true,missing.BleedRate>0,"real fresh missing-part bleeding");Check.Equal(true,w.Begin(3),"prepare");w.Finish();Check.Equal(true,missing.IsFresh,"Triage never seals");Near(0,w.Patient.health.hediffSet.BleedRateTotal,"suppresses native whole bleeding");
            w.Mana.CurLevel=1;Check.Equal(true,w.Begin(0,2),"genuine paid AH during Triage");w.Finish();Check.Equal(false,missing.IsFresh,"AH seal genuine");w.InvalidateBleed(w.Patient);float raw=w.RawBleed(w.Patient);w.Base.Now(880);Near(raw,w.Patient.health.hediffSet.BleedRateTotal,"expiry preserves genuine heal/seal");Check.Equal(false,missing.IsFresh,"no snapshot restoration");
        }));
        foreach(int k in new[]{3,4})yield return new($"ReforgePriestDefenses.CompletedSaveRebind.{k}",f=>Run(f,w=>{
            w.Rank(k,1);w.Bleed();Check.Equal(true,w.Begin(k),"prepare");w.Finish();if(k==4)w.Hit(w.Patient,11);
            w.Load(w.Save());w.Rebind();w.Completed(k);Check.Equal(true,Get<bool>(w.Base.Archive,"IsValid"),"strict completed reference roundtrip");
            if(k==3)Near(0,w.Patient.health.hediffSet.BleedRateTotal,"exact loaded marker resumes");else Near(19,w.PoolRemaining,"spent pool persists");
            w.Tick(101+Durations[k]);if(k==3)Check.Equal(1,w.Markers(w.Patient).Count,"no second AddHediff");else Near(19,w.PoolRemaining,"tick no refill");
        }));
        foreach(string malformed in new[]{"unknown","duplicate","null","foreign","receiptKind","sum","duplicateId","missingEffect","futureKind","pendingVersion"})
            yield return new("ReforgePriestDefenses.StrictV2."+malformed,f=>Run(f,w=>{
                w.Rank(4,1);Check.Equal(true,w.Begin(4),"prepare");w.Finish();var xml=w.Xml();var e=xml.SelectSingleNode("//priestCore")!;
                switch(malformed){case "unknown":e.AppendChild(xml.CreateElement("other"));break;case "duplicate":e.AppendChild(e["ward"]!.CloneNode(true));break;case "null":e["wardEffect"]!.RemoveAll();((XmlElement)e["wardEffect"]!).SetAttribute("IsNull","True");break;
                    case "foreign":e["familyId"]!.InnerText="InnerFire";break;case "receiptKind":e["ward"]!["kind"]!.InnerText="3";break;case "sum":e["effectSequence"]!.InnerText="2";break;
                    case "duplicateId":var clone=e["ward"]!.CloneNode(true);var triage=xml.CreateElement("triage");triage.InnerXml=clone.InnerXml;triage["kind"]!.InnerText="3";e.AppendChild(triage);break;
                    case "missingEffect":e.RemoveChild(e["wardEffect"]!);break;case "futureKind":e["pending"]!["kind"]!.InnerText="5";break;case "pendingVersion":e["pending"]!["schema"]!.InnerText="1";break;}
                w.Load(xml.OuterXml);Check.Equal(false,Get<bool>(w.Base.Archive,"IsValid"),"strict malformed v2 cannot authorize");Check.Equal(false,w.TryRebind(),"malformed rebind refused");w.Load(w.Save());Check.Equal(false,Get<bool>(w.Base.Archive,"IsValid"),"resave cannot launder corruption");
            }));
        yield return new("ReforgePriestDefenses.WardRealRefDamageSharedPool",f=>Run(f,w=>{
            w.Rank(4,1);var second=w.Ally(30,3,0);Check.Equal(true,w.Begin(4),"prepare");w.Finish();
            var first=w.Hit(w.Patient,11);Near(0,first.Amount,"first native hit fully absorbed");Near(19,w.PoolRemaining,"one shared debit");
            var next=w.Hit(second,12);Near(0,next.Amount,"second patient same pool");Near(7,w.PoolRemaining,"shared balance across cohort");
            var remainder=w.Hit(w.Pawn,10);Near(3,remainder.Amount,"one propagated ref remainder");Near(0,w.PoolRemaining,"shared pool exhausted");Near(8,w.Hit(w.Patient,8).Amount,"never refill or stack after exhaustion");
            w.Base.Now(Get<int>(w.Receipt(4)!,"CooldownUntil"));w.Mana.CurLevel=1;Check.Equal(true,w.Begin(4,2,2),"lawful next paid Ward after cooldown");w.Finish();w.Completed(4);Near(.75f,w.Mana.CurLevel,"next Ward pays native mana");Near(30,w.PoolRemaining,"new receipt owns new pool");
            var packetDef=new DamageDef{defName="DefenseNativeDoubleDamage",harmsHealth=true};
            var multiplier=new HediffDef{defName="DefenseNativeDamageFactor",stages=[new HediffStage{damageFactors=[new DamageFactor{damageDef=packetDef,factor=2f}]}]};
            w.Patient.health.hediffSet.hediffs.Add(new Hediff{def=multiplier,pawn=w.Patient});var packet=new DamageInfo(packetDef,20);
            Near(2,w.Patient.health.FactorForDamage(packet),"actual native health factor from exact stage/packet def");Near(20,packet.Amount,"unscaled input packet");
            w.Patient.PreApplyDamage(ref packet,out bool absorbed);Near(10,packet.Amount,"native factor2 makes40 before Ward30 leaves10");Check.Equal(false,absorbed,"nonzero native remainder propagates");Near(0,w.PoolRemaining,"owned pool spends30 after actual nonunit multiplier");
        }));
        foreach(string mode in new[]{"full","partial","skip","throw","nested"})
            yield return new("ReforgePriestDefenses.WardNativeOrdering."+mode,f=>Run(f,w=>{
                w.Rank(4,1);Check.Equal(true,w.Begin(4),"prepare");w.Finish();w.ShieldMode=mode;
                if(mode=="throw"){Exception? actual=null;try{w.Hit(w.Patient,40);}catch(Exception e){actual=e;}Check.Same(w.NativeException,actual,"native exception preserved");Near(30,w.PoolRemaining,"exception cannot spend");w.ShieldMode="none";Near(0,w.Hit(w.Patient,5).Amount,"next independent hit scope recovers");Near(25,w.PoolRemaining,"next hit spends once");}
                // Controlled partial prefix halves 40 to 20; spending 20 from 30 leaves 10.
                else {var hit=w.Hit(w.Patient,40);Near(mode is "full" or "skip"?30:mode=="partial"?10:0,w.PoolRemaining,"existing full/suppressed hit skips owned pool; partial uses one pool");Near(mode is "full" or "skip"?0:mode=="partial"?0:10,hit.Amount,"native ref remainder ordering");}
            }));
        foreach(string loss in new[]{"owner","map","clone","expiry","helpful"})
            yield return new("ReforgePriestDefenses.WardNativeAuthentication."+loss,f=>Run(f,w=>{
                w.Rank(4,1);Check.Equal(true,w.Begin(4),"prepare");w.Finish();
                if(loss=="owner")w.Pawn.story.traits.allTraits.Clear();if(loss=="map")Set(w.Pawn,"mapIndexOrState",(sbyte)-1);if(loss=="clone")Set(w.Core,"wardEffect",Invoke(w.Effect(4)!,"MemberwiseClone"));if(loss=="expiry")w.Base.Now(1090);
                Near(7,w.Hit(w.Patient,7,loss=="helpful").Amount,"unauthorized or helpful hit never consumes pool");Near(30,w.PoolRemaining,"no nominal/refilled protection");
            }));
        foreach(bool full in new[]{true,false})yield return new("ReforgePriestDefenses.ActualClassicFortitude."+full,f=>Run(f,w=>{
            RuntimeHelpers.RunClassConstructor(typeof(NeedDefOf).TypeHandle);var diagnostics=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
            if(diagnostics.Any(p=>p.StartsWith("Tried to use an uninitialized DefOf of type NeedDefOf.")))RuntimeLog.AcceptHeadlessDefOfInitialization("NeedDefOf");
            w.Rank(4,1);Check.Equal(true,w.Begin(4),"prepare");w.Finish();var previous=TorannMagicDefOf.TM_HediffFortitude;
            try{
                TorannMagicDefOf.TM_HediffFortitude=new HediffDef{defName="DefenseClassicFortitude"};w.Patient.health.hediffSet.hediffs.Add(new Hediff{pawn=w.Patient,def=TorannMagicDefOf.TM_HediffFortitude});
                w.Patient.needs=new Pawn_NeedsTracker(w.Patient);var comp=new CompAbilityUserMight{parent=w.Patient};Set(w.Patient,"comps",new List<ThingComp>{comp});TM_Calc.InvalidateCompCache(w.Patient);
                var data=new MightData();Set(comp,"mightData",data);Set(comp,"initializedIsMightUser",true);Set(comp,"isMightUser",false);data.MightPowerSkill_Fortitude.Single(s=>s.label=="TM_Fortitude_pwr").level=2;
                w.InstallClassic();var attacker=w.Ally(901,4,0);var packet=new DamageInfo(new DamageDef{defName="DefenseClassicHit",harmsHealth=true},full?3:40,instigator:attacker);
                w.Patient.PreApplyDamage(ref packet,out bool absorbed);Near(full?0:3,packet.Amount,"actual Classic flat7 before one owned pool");Check.Equal(full,absorbed,"actual ref absorbed flag");Near(full?30:0,w.PoolRemaining,"existing full absorption skips Ward; partial spends exact remainder");
            }finally{TorannMagicDefOf.TM_HediffFortitude=previous;}
        }));
        yield return new("ReforgePriestDefenses.ActualNativeApparelAbsorption",f=>Run(f,w=>{
            w.Rank(4,1);Check.Equal(true,w.Begin(4),"prepare");w.Finish();w.ShieldMode="nativeApparel";
            w.Pawn.Map.events=new MapEvents(w.Pawn.Map);w.Pawn.Map.lordManager=new Verse.AI.Group.LordManager(w.Pawn.Map);w.Patient.jobs=new Pawn_JobTracker(w.Patient);w.Patient.stances=new Pawn_StanceTracker(w.Patient);w.Patient.apparel=new Pawn_ApparelTracker(w.Patient);
            var apparel=new AbsorbingApparel{def=new ThingDef{defName="DefenseApparel",apparel=new ApparelProperties()}};w.Patient.apparel.WornApparel.Add(apparel);
            var packet=new DamageInfo(new DamageDef{defName="DefenseApparelHit",harmsHealth=true},40);w.Patient.PreApplyDamage(ref packet,out bool absorbed);
            Check.Equal(1,apparel.Calls,"actual native health invokes equipped apparel once");Check.Equal(true,absorbed,"actual apparel absorption preserved");Near(30,w.PoolRemaining,"apparel fully absorbed hit never spends Ward");
        }));
        foreach(int k in new[]{3,4})yield return new($"ReforgePriestDefenses.PreparationScribeResume.{k}",f=>Run(f,w=>{
            w.Rank(k,1);w.Bleed();Check.Equal(true,w.Begin(k),"prepare");Strip(w.Driver);for(int tick=101;tick<=125;tick++)w.Tick(tick);
            Check.Equal(Durations[k]-25,w.Driver.ticksLeftThisToil,"25 real native ticks before save");w.Load(w.Save());w.Rebind();Check.NotNull(w.Base.Driver,"loaded matching preparation retains driver");w.Finish();w.Completed(k);Near(1-Costs[k],w.Mana.CurLevel,"resumed same native wait/debit");
        }));
        foreach(string loss in new[]{"missing","duplicate"})yield return new("ReforgePriestDefenses.LoadedTriageMarkerAmbiguity."+loss,f=>Run(f,w=>{
            w.Rank(3,1);w.Bleed();Check.Equal(true,w.Begin(3),"prepare");w.Finish();var marker=w.Markers(w.Patient).Single();
            if(loss=="missing")w.Patient.health.hediffSet.hediffs.Remove(marker);else w.Patient.health.hediffSet.hediffs.Add(new Hediff{def=marker.def,pawn=w.Patient,loadID=marker.loadID+1});
            w.Load(w.Save());
            if(loss=="missing"){
                var diagnostics=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
                string expected="Could not resolve reference to object with loadID "+marker.GetUniqueLoadID()+" of type TorannMagic.Reforge.Hediff_PriestTriage. Was it compressed away, destroyed, had no ID number, or not saved/loaded right? curParent=TorannMagic.Reforge.PriestDefensiveState+Member curPathRelToParent=";
                Check.Equal(1,diagnostics.Count,"exactly one native missing marker diagnostic");Check.Equal(expected,diagnostics[0],"only deliberately missing marker reference");diagnostics.RemoveAt(0);
            }
            w.Rebind();Near(w.RawBleed(w.Patient),w.Patient.health.hediffSet.BleedRateTotal,"uncertain loaded marker membership retired");w.Tick(161);Near(w.RawBleed(w.Patient),w.Patient.health.hediffSet.BleedRateTotal,"cleanup never recreates marker");
        }));
        foreach(int k in new[]{3,4})yield return new($"ReforgePriestDefenses.OverflowBeforeMutation.{k}",f=>Run(f,w=>{
            w.Rank(k,1);w.Bleed();w.Base.Now(int.MaxValue-Durations[k]-Cooldowns[k]+1);Check.Equal(false,w.Begin(k),"authored deadline overflow refused");Near(1,w.Mana.CurLevel,"overflow no payment");Check.Equal<object?>(null,w.Base.Core,"overflow no envelope admission");
        }));
        yield return new("ReforgePriestDefenses.StableNativeHookLifecycle",f=>{
            Run(f,w=>{
                w.Rank(3,1);w.Rank(4,1);w.Bleed();Check.Equal(true,w.Begin(3),"real Triage preparation");w.Finish();
                Near(0,w.Patient.health.hediffSet.BleedRateTotal,"real native Triage suppression before disposal");
                Check.Equal(true,w.Begin(4,2),"real Ward preparation");w.Finish();Near(0,w.Hit(w.Patient,11).Amount,"real native Ward absorption before disposal");Near(19,w.PoolRemaining,"one native Ward debit");
            });
            Check.Equal(true,active==null,"world clears its captured active scope");
            AssertStableHooks(); // Semantic RED: current per-world disposal removes these actual callbacks.
            typeof(ReforgePriestDefensiveIntegrationTests).GetMethod("Initialize",F)?.Invoke(null,null);
            AssertStableHooks(); // Later initialization must not duplicate the process-lifetime hooks.
        });
    }

    static void AssertStableHooks()
    {
        var ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        var rows=new[]{
            (Target:(MethodBase)typeof(HediffSet).GetProperty("BleedRateTotal")!.GetMethod!,Kind:"Postfixes",Callback:T("PriestTriageBleedPatch").GetMethod("Postfix",F)!),
            (Target:(MethodBase)typeof(Pawn).GetMethod("PreApplyDamage")!,Kind:"Prefixes",Callback:T("PriestDefensiveDamagePatch").GetMethod("Prefix",F)!),
            (Target:(MethodBase)typeof(Pawn).GetMethod("PreApplyDamage")!,Kind:"Postfixes",Callback:T("PriestDefensiveDamagePatch").GetMethod("Postfix",F)!),
            (Target:(MethodBase)typeof(Pawn).GetMethod("PreApplyDamage")!,Kind:"Finalizers",Callback:T("PriestDefensiveDamagePatch").GetMethod("Finalizer",F)!)};
        var counts=rows.Select(row=>{
            var info=ht.GetMethod("GetPatchInfo")!.Invoke(null,[row.Target]);
            var patches=info==null?Array.Empty<object>():((System.Collections.IEnumerable)info.GetType().GetField(row.Kind)!.GetValue(info)!).Cast<object>();
            return patches.Count(p=>(MethodInfo)p.GetType().GetProperty("PatchMethod")!.GetValue(p)! == row.Callback);
        }).ToArray();
        Check.Equal("1,1,1,1",string.Join(",",counts),"exact Triage postfix and damage prefix/postfix/finalizer remain registered once after world disposal");
    }

    static void PatientZeroVectors(RuntimeFixture f,int k)
    {
        var failures=new List<string>();
        foreach(bool primaryZero in new[]{true,false}){
            string vector=$"kind={k}, "+(primaryZero?"primary-zero/load":"unrelated-unclaimed-zero");
            try{Run(f,w=>{
                Check.Equal(true,w.Pawn.thingIDNumber>0,"caster identity remains positive");
                if(primaryZero)w.Patient.thingIDNumber=0;else{var unrelated=w.Ally(0,10,0);Set(unrelated,"factionInt",null);}
                w.Rank(k,1);w.Bleed();Check.Equal(true,w.Begin(k),"native zero vector admitted");w.Finish();w.Completed(k);
                Near(1-Costs[k],w.Mana.CurLevel,"native zero vector pays once");Check.Equal(w.Patient.thingIDNumber,w.Cohort(k)[0],"exact primary retained");
                if(!primaryZero)Check.Equal(false,w.Cohort(k).Contains(0),"unrelated unclaimed pawn never joins cohort");
                if(k==3)Near(0,w.Patient.health.hediffSet.BleedRateTotal,"native zero vector suppression");else{Near(0,w.Hit(w.Patient,11).Amount,"native zero vector absorption");Near(19,w.PoolRemaining,"native zero vector exact debit");}
                if(primaryZero){w.Load(w.Save());w.Rebind();w.Completed(k);Check.Equal(true,Get<bool>(w.Base.Archive,"IsValid"),"native patient zero survives strict Scribe");
                    if(k==3){Near(0,w.Patient.health.hediffSet.BleedRateTotal,"loaded patient zero marker");Check.Same(w.Patient,w.Markers(w.Patient).Single().pawn,"exact loaded native marker container");}
                    else{Near(19,w.PoolRemaining,"loaded patient zero spent pool");Near(0,w.Hit(w.Patient,3).Amount,"loaded patient zero remains protected");Near(16,w.PoolRemaining,"loaded patient zero spends once");}}
            });Console.WriteLine("PATIENT ZERO PASS "+vector);}
            catch(Exception e){string failure=vector+": "+e.GetBaseException().Message;failures.Add(failure);Console.WriteLine("PATIENT ZERO FAIL "+failure);}
        }
        Check.Equal(0,failures.Count,"native patient-zero contract: "+string.Join(" | ",failures));
    }

    public sealed class AbsorbingApparel:Apparel
    {internal int Calls;public override bool CheckPreAbsorbDamage(DamageInfo dinfo){Calls++;return true;}}

    sealed class World:IDisposable
    {
        internal readonly ReforgePriestPaidCoreTests.World Base;readonly RuntimeFixture fixture;
        internal Pawn Pawn=>Base.Pawn;internal Pawn Patient=>Base.Patient;internal Need_Mana Mana=>Base.Mana;internal object Core=>Base.Core!;internal JobDriver Driver=>Base.Driver!;
        internal readonly List<Pawn> Patients=[];internal string ShieldMode="none";internal readonly Exception NativeException=new InvalidOperationException("defense-native-hit-exception");bool nested;
        readonly ProgramState previousProgram=Current.ProgramState;
        readonly FleshStatTests.ProductionPatches production=new();readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;readonly object harmony;readonly string id="priest.defense.tests."+Guid.NewGuid();
        internal World(RuntimeFixture f,ReforgePriestPaidCoreTests.World b){fixture=f;Base=b;Patients.AddRange([Pawn,Patient]);active=this;Current.Game.Scenario=new Scenario();
            Current.ProgramState=ProgramState.MapInitializing;Set(Pawn.RaceProps,"bloodDef",new ThingDef{defName="DefenseBlood"});Pawn.RaceProps.lifeStageAges=[new LifeStageAge{minAge=0,def=new LifeStageDef{healthScaleFactor=1}}];
            foreach(var p in Patients)NativeBody(p);
            harmony=Activator.CreateInstance(ht,id)!;Patch(typeof(Hediff).GetMethod("PostAdd")!,nameof(Added),true);Patch(typeof(Pawn_HealthTracker).GetMethod("PreApplyDamage")!,nameof(HealthBoundary));Patch(typeof(Pawn).GetMethod("PreApplyDamage")!,nameof(ExistingShield));}
        internal void InstallClassic()=>production.Add(typeof(TorannMagicMod.Pawn_PreApplyDamage));
        internal void Fog(bool value){var a=typeof(FogGrid).GetField("fogGrid",F)!.GetValue(Pawn.Map.fogGrid)!;a.GetType().GetMethod("Set",[typeof(int),typeof(bool)])!.Invoke(a,[Pawn.Map.cellIndices.CellToIndex(Patient.Position),value]);}
        internal void Block(int cost){var grid=typeof(ReforgePriestPaidCoreTests.World).GetField("grid",F)!.GetValue(Base)!;var a=typeof(PathGrid).GetField("pathGrid",F)!.GetValue(grid)!;a.GetType().GetProperty("Item")!.SetValue(a,cost,[Pawn.Map.cellIndices.CellToIndex(Patient.Position)]);}
        internal void Wall(){var def=(ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));def.defName="DefenseWall";def.size=new(1,1);def.fillPercent=1;def.blockLight=true;def.category=ThingCategory.Building;for(int z=0;z<Pawn.Map.Size.z;z++){var wall=new Building{def=def};Set(wall,"positionInt",new IntVec3(Pawn.Position.x+1,0,z));Set(wall,"mapIndexOrState",(sbyte)0);Pawn.Map.edificeGrid.Register(wall);}}
        internal void Rank(int k,int rank)=>Base.Rank(k==3?"ActiveA":"ActiveB",rank);
        internal object? Receipt(int k)=>k<3?Base.Receipt(k):Invoke(Core,"ReceiptOrdinary",Kind(k));
        internal object? Effect(int k)=>Base.Core==null?null:Get<object?>(Core,k==3?"TriageEffect":"WardEffect");
        internal float PoolRemaining=>Get<float>(Get<object>(Effect(4)!,"Pool"),"Remaining");
        internal int[] Cohort(int k)=>((IEnumerable<int>)Get<object>(Effect(k)!,"CohortIds")).ToArray();
        internal List<Hediff> Markers(Pawn p)=>p.health.hediffSet.hediffs.Where(h=>h.def.defName==Marker).ToList();
        internal bool Begin(int k,long generation=1,long sequence=1,LocalTargetInfo? target=null)=>(bool)Call("PaidPriestCoreCast","BeginOrdinary",Pawn,Kind(k),target??(k==1?new LocalTargetInfo(Patient.Position):new LocalTargetInfo(Patient)),generation,sequence)!;
        internal void Finish(){Strip(Driver);int until=Get<int>(Base.Pending!,"StartTick")+Get<int>(Base.Pending!,"Duration");for(int tick=Find.TickManager.TicksGame+1;tick<=until;tick++)Tick(tick);}
        internal void Tick(int tick)=>Base.Tick(tick);
        internal void Completed(int k)=>Check.Equal("Completed",Get<object>(Check.NotNull(Receipt(k),"paid receipt"),"Status").ToString(),"completed ordinary effect");
        static void NativeBody(Pawn p){p.ageTracker??=new Pawn_AgeTracker(p);Set(p.ageTracker,"cachedLifeStageIndex",0);var drawer=(Pawn_DrawTracker)RuntimeHelpers.GetUninitializedObject(typeof(Pawn_DrawTracker));drawer.renderer=(PawnRenderer)RuntimeHelpers.GetUninitializedObject(typeof(PawnRenderer));Set(drawer.renderer,"woundOverlays",new PawnWoundDrawer(p));Set(p,"drawer",drawer);}
        internal Pawn Ally(int id,int dx,int dz){var p=Base.Native.Native.W.W.W.Pawn(id,Pawn.Faction,Pawn.Position+new IntVec3(dx,0,dz));p.def=Pawn.def;p.kindDef=new PawnKindDef();p.mindState=new Pawn_MindState(p);p.apparel=new Pawn_ApparelTracker(p);Set(p,"comps",new List<ThingComp>{new CompForbiddable{parent=p}});NativeBody(p);((IList<Pawn>)Pawn.Map.mapPawns.AllPawnsSpawned).Add(p);Patients.Add(p);return p;}
        internal Hediff_Injury Bleed(Pawn? p=null,float factor=1){p??=Patient;var h=Base.Wound(p);h.def.injuryProps=new InjuryProps{bleedRate=.01f*factor};h.Part.def.bleedRate=1;h.Part.def.hitPoints=1000;InvalidateBleed(p);return h;}
        internal void InvalidateBleed(Pawn p)=>Set(p.health.hediffSet,"cachedBleedRate",-1f);
        internal float RawBleed(Pawn p)=>(float)typeof(HediffSet).GetMethod("CalculateBleedRate",F)!.Invoke(p.health.hediffSet,null)!;
        internal DamageInfo Hit(Pawn p,float amount,bool helpful=false){var def=new DamageDef{defName="DefenseHit",harmsHealth=true,consideredHelpful=helpful};var info=new DamageInfo(def,amount);p.PreApplyDamage(ref info,out bool absorbed);Check.Equal(info.Amount==0,absorbed,"native absorbed result agrees with remainder");return info;}
        internal string Save(){string path=Path.Combine(fixture.WorkingDirectory,"priest-defenses-save.xml");var e=new Envelope(this);try{Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref e,"data",this);foreach(var v in Patients.Cast<ILoadReferenceable>().Append(Pawn.Map))Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(v,v.GetUniqueLoadID());Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}return File.ReadAllText(path);}
        internal XmlDocument Xml(){var d=new XmlDocument();d.LoadXml(Save());return d;}
        internal void Load(string xml){string path=Path.Combine(fixture.WorkingDirectory,"priest-defenses-load.xml");File.WriteAllText(path,xml);Envelope? e=null;try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref e,"data",this);var directory=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;foreach(var v in Patients.Cast<ILoadReferenceable>().Append(Pawn.Map))directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory,[v]);Scribe.loader.FinalizeLoading();if(Base.Driver!=null)Strip(Base.Driver);}finally{Scribe.ForceStop();}}
        internal bool TryRebind()=>(bool)Call("PriestGameplay","Rebind",Pawn)!;internal void Rebind()=>Check.Equal(true,TryRebind(),"actual owner rebind");
        void Patch(MethodBase m,string method,bool after=false){var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgePriestDefensiveIntegrationTests).GetMethod(method,F)!)!;ht.GetMethod("Patch")!.Invoke(harmony,[m,after?null:hm,after?hm:null,null,null]);}
        internal bool Existing(ref DamageInfo dinfo,out bool absorbed){absorbed=false;if(ShieldMode is "full" or "skip"){absorbed=true;dinfo.SetAmount(0);return false;}if(ShieldMode=="partial")dinfo.SetAmount(dinfo.Amount*.5f);if(ShieldMode=="throw")throw NativeException;
            if(ShieldMode=="nested"&&!nested){nested=true;try{Hit(Patient,40);}finally{nested=false;}}return true;}
        public void Dispose(){onAdd=null;active=null;Current.ProgramState=previousProgram;production.Dispose();ht.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);}
    }
    static World? active;
    // Explicit headless notification boundary: the actual Pawn ref method and native
    // gene/health multipliers run. Its downstream by-value health callback is quiet.
    // Separate controlled existing-shield prefixes exercise skip/ref/exception order.
    static bool HealthBoundary(out bool absorbed){absorbed=false;return active?.ShieldMode=="nativeApparel";}
    static bool ExistingShield(ref DamageInfo dinfo,out bool absorbed){if(active!=null)return active.Existing(ref dinfo,out absorbed);absorbed=false;return true;}
    sealed class Envelope:IExposable
    {
        readonly World w;readonly ReforgePriestPaidCoreTests.Envelope core;List<Hediff> markers;List<int> markerOwners;
        public Envelope(World world){w=world;core=new(w.Base);markers=w.Patients.SelectMany(w.Markers).ToList();markerOwners=markers.Select(h=>h.pawn.thingIDNumber).ToList();}
        public void ExposeData(){
            core.ExposeData();Scribe_Collections.Look(ref markers,"defenseMarkers",LookMode.Deep);Scribe_Collections.Look(ref markerOwners,"defenseMarkerOwners",LookMode.Value);
            if(Scribe.mode==LoadSaveMode.LoadingVars){
                // Hediff does not serialize pawn. Restore the exact saved fixture health
                // container before reference/readiness checks, as native HediffSet does.
                Check.Equal(markers.Count,markerOwners.Count,"one exact fixture owner per saved marker");
                foreach(var p in w.Patients)p.health.hediffSet.hediffs.RemoveAll(h=>h.def.defName==Marker);
                for(int i=0;i<markers.Count;i++){var owner=w.Patients.Single(p=>p.thingIDNumber==markerOwners[i]);markers[i].pawn=owner;owner.health.hediffSet.hediffs.Add(markers[i]);}
            }
        }
    }
}
