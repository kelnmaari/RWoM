using System.Reflection;
using System.Xml;
using RimWorld;
using RimWorld.Planet;
using TorannMagic;
using Verse;
using Verse.AI;

namespace RWoM.RegressionTests;

// Owned fixtures and native irreversible methods are real. Stable controls below
// quiet only headless health notifications; they do not replace SetDead or the
// Notify_Resurrected state mutation/hediff callbacks. No per-World lifecycle patch.
internal static class ReforgePatientLifeWitnessTests
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    const string Owner="priest.patient.life.stable",Root="TM_ReforgePatientLife",Marker="TM_ReforgePatientLifeCommitted";
    static object? harmony;
    static World? active;
    static Action<Pawn>? onResurrection,onKill,onDeath;
    static bool skipKill;
    static bool reversePatientOrder;
    static Type T(string name)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+name),name);
    static object? Call(string type,string name,params object?[] args)=>Check.NotNull(T(type).GetMethod(name,F),name).Invoke(null,args);
    static object? Invoke(object value,string name,params object?[] args)=>Check.NotNull(value.GetType().GetMethod(name,F),name).Invoke(value,args);
    static V Get<V>(object value,string name)=>(V)Check.NotNull(value.GetType().GetProperty(name,F),name).GetValue(value)!;
    static void Set(object value,string name,object? data)=>FleshStatTests.Set(value,name,data!);
    static void Near(float expected,float actual,string why)=>FleshStatTests.Near(expected,actual,why);
    static object? Life(Pawn p)=>Call("PatientLifeRepository","ReadLife",p);
    static object Observe(Pawn p)=>Check.NotNull(Call("PatientLifeRepository","ObserveLiving",p),"supported live observation");
    static bool Matches(Pawn p,object token)=>(bool)Call("PatientLifeRepository","Matches",p,token)!;
    static string Status(Pawn p)=>Get<object>(Check.NotNull(Life(p),"life status"),"Status").ToString()!;
    static object? Death(Pawn p,Corpse? corpse)=>Call("PatientLifeRepository","ReadConfirmedDeath",p,corpse);

    internal static void Initialize()
    {
        if(harmony!=null)return;
        var ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        harmony=Activator.CreateInstance(ht,Owner)!;
        foreach(string name in new[]{"FireMageAssessmentDeadPatch","FireMageAssessmentKilledPatch","PatientLifeMakeCorpsePatch","PatientLifeResurrectedPatch"})
        {
            var type=typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+name);
            if(type==null)continue; // Baseline must reach semantic old-effect RED.
            var processor=ht.GetMethod("CreateClassProcessor")!.Invoke(harmony,[type])!;
            processor.GetType().GetMethod("Patch")!.Invoke(processor,null);
        }
        Patch(typeof(Pawn_HealthTracker).GetMethod("ShouldBeDead",F)!,nameof(ShouldBeDead));
        Patch(typeof(Pawn_HealthTracker).GetMethod("Notify_HediffChanged",F)!,nameof(HealthNotification));
        Patch(typeof(Pawn_HealthTracker).GetMethod("Notify_Resurrected")!,nameof(ResurrectionCallback),true);
        Patch(typeof(Pawn_HealthTracker).GetMethod("SetDead")!,nameof(DeathCallback),true);
        Patch(typeof(Pawn).GetMethod("Kill")!,nameof(KillBoundary));
    }
    internal static bool HasInstalledLifecycleHook(Type patch)
    {
        if(harmony==null)return false;
        MethodBase original=patch.Name=="FireMageAssessmentKilledPatch"?typeof(Pawn).GetMethod("Kill")!:typeof(Pawn_HealthTracker).GetMethod("SetDead")!;
        var info=harmony.GetType().GetMethod("GetPatchInfo")!.Invoke(null,[original]);if(info==null)return false;
        var patches=((System.Collections.IEnumerable)info.GetType().GetField("Postfixes")!.GetValue(info)!).Cast<object>();
        return patches.Any(p=>string.Equals((string?)p.GetType().GetField("owner")!.GetValue(p),Owner,StringComparison.Ordinal)
            && Equals(p.GetType().GetProperty("PatchMethod")!.GetValue(p),patch.GetMethod("Postfix",F)));
    }
    static void Patch(MethodBase original,string method,bool postfix=false)
    {
        var ht=harmony!.GetType();var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgePatientLifeWitnessTests).GetMethod(method,F)!)!;
        // Controlled Kill boundary is after capture, resurrection callback before
        // producer settlement, regardless of class-processor registration order.
        hm.GetType().GetField("priority")!.SetValue(hm,postfix?400:0);
        ht.GetMethod("Patch")!.Invoke(harmony,[original,postfix?null:hm,postfix?hm:null,null,null]);
    }
    static bool ShouldBeDead(Pawn ___pawn,ref bool __result)
    {if(active?.Contains(___pawn)!=true)return true;__result=false;return false;}
    static bool HealthNotification(Pawn ___pawn)=>active?.Contains(___pawn)!=true;
    static void ResurrectionCallback(Pawn ___pawn){if(active?.Contains(___pawn)==true)onResurrection?.Invoke(___pawn);}
    // Default-priority callback follows the producer's immediate confirmation.
    // Its unresolved save/exception remains inside the actual native call.
    static void DeathCallback(Pawn ___pawn){if(active?.Contains(___pawn)==true)onDeath?.Invoke(___pawn);}
    static bool KillBoundary(Pawn __instance)
    {if(active?.Contains(__instance)!=true)return true;onKill?.Invoke(__instance);return !skipKill;}
    static void Run(RuntimeFixture fixture,Action<World> body,bool future=true)
    {
        Action<ReforgePriestPaidCoreTests.World> action=b=>{
            if(future)for(int day=44;day<100;day++)typeof(ReforgeTreeTests).GetMethod("CreditDay",F)!.Invoke(null,[b.Ledger,day,"Priest"]);
            using var w=new World(fixture,b);active=w;
            try{body(w);}finally{active=null;onKill=onResurrection=onDeath=null;skipKill=false;reversePatientOrder=false;}
        };
        typeof(ReforgePriestPaidCoreTests).GetMethod("Run",F)!.Invoke(null,[fixture,action,true,future]);
    }
    public static IEnumerable<TestCase> Cases()
    {
        // These first cases use existing APIs only. The old DLL genuinely spends
        // the old Ward after the actual dead->alive transition between visits.
        foreach(bool source in new[]{false,true})
            yield return new("ReforgePatientLife.SemanticWardDeathResurrection."+(source?"Source":"Member"),f=>Run(f,w=>{
                w.Cast(4);var tokenOwner=source?w.Pawn:w.Patient;
                Near(30,w.Pool(4),"paid original pool");w.DeathAndResurrection(tokenOwner);
                Check.Equal(false,tokenOwner.Dead,"actual native resurrection completed");
                Near(7,w.Hit(w.Patient,7).Amount,"old life cannot spend old pool before a cleanup tick");
                Near(30,w.Pool(4),"old life cannot consume shared balance");
                if(!source)Near(0,w.Hit(w.Pawn,3).Amount,"other original living member keeps its share");
                else Near(4,w.Hit(w.Pawn,4).Amount,"source death retires every member");
            }));
        yield return new("ReforgePatientLife.LegacyDeathFixtureDoesNotDuplicateProducer",f=>{
            using var scope=(IDisposable)Activator.CreateInstance(typeof(ReforgeFireMageAssessmentTests).GetNestedType("DeathBoundaryScope",F)!,true)!;
            foreach(var row in new[]{(typeof(Pawn).GetMethod("Kill")!,"FireMageAssessmentKilledPatch"),(typeof(Pawn_HealthTracker).GetMethod("SetDead")!,"FireMageAssessmentDeadPatch")})
                Check.Equal(1,Sorted(row.Item1,"Postfixes").Count(m=>m.DeclaringType==T(row.Item2)),"existing scope must reuse shared singular producer "+row.Item2);
        });
        yield return new("ReforgePatientLife.ActualKillConfirmedBeforeControlledCleanupStop",f=>Run(f,w=>{
            using var mainThread=new NativeMainThreadScope();
            var old=Observe(w.Patient);
            using var controls=(IDisposable)Activator.CreateInstance(typeof(ReforgeFireMageAssessmentTests).GetNestedType("KillSideEffectsScope",F)!,F,null,[w.Patient],null)!;
            w.Patient.Kill(null);
            var diagnostics=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
            Check.Equal(1,diagnostics.Count,"only exact controlled postdeath cleanup diagnostic");
            Check.Equal(true,diagnostics[0].StartsWith("Error while killing ") && diagnostics[0].Contains("during phase 5") && diagnostics[0].Contains("NativeKillBoundaryStop"),"original Kill reached SetDead before explicit headless stop; native diagnostic: "+diagnostics[0]);diagnostics.Clear();
            Check.Equal(1,(int)typeof(ReforgeFireMageAssessmentTests).GetField("NativeKillConfirmed",F)!.GetValue(null)!,"actual native Kill irreversible boundary ran");
            Check.Equal(true,w.Patient.Dead,"native caught cleanup exception still left confirmed death");
            Check.Equal(false,Matches(w.Patient,old),"caught native failure cannot restore life authority");
            Check.Equal<object?>(null,Death(w.Patient,null),"controlled incomplete Kill never grants body proof");
        }));
        yield return new("ReforgePatientLife.AbsentReadSaveLoadDoesNotEnroll",f=>Run(f,w=>{
            Check.Equal<object?>(null,Life(w.Patient),"untouched living patient absent");
            var xml=w.Xml();Check.Equal(0,xml.SelectNodes("//patient/"+Root)!.Count,"save does not mint root");
            Check.Equal(0,xml.SelectNodes("//patient/"+Marker)!.Count,"save does not mint null marker");
            w.Load(xml.OuterXml);Check.Equal<object?>(null,Life(w.Patient),"load stays absent");
            Check.Equal<object?>(null,Call("PawnCareerRepository","TryGet",w.Patient),"ordinary patient not a career");
        }));
        foreach(int id in new[]{0,22})yield return new("ReforgePatientLife.NativeIdentityAndRoundtrip."+id,f=>Run(f,w=>{
            w.Patient.thingIDNumber=id;var token=Observe(w.Patient);
            Check.Equal(id,Get<int>(token,"PatientId"),"native numeric identity including zero");
            Check.Equal(w.Patient.GetUniqueLoadID(),Get<string>(token,"PawnId"),"exact native load identity");
            Check.Equal(1L,Get<long>(token,"Generation"),"first actual living generation");
            Check.Equal(true,Matches(w.Patient,token),"current immutable token");
            w.Load(w.Save());Check.Equal(true,Matches(w.Patient,token),"exact valid patient save roundtrip");
            Check.Equal<object?>(null,Call("PawnCareerRepository","TryGet",w.Patient),"no career enrollment");
        }));
        yield return new("ReforgePatientLife.ReadOnlyAndDuplicateObservation",f=>Run(f,w=>{
            var token=Observe(w.Patient);long generation=Get<long>(token,"Generation"),watermark=Get<long>(token,"EventSequence");
            for(int i=0;i<8;i++){Observe(w.Patient);Life(w.Patient);Death(w.Patient,null);}
            Check.Equal(generation,Get<long>(Life(w.Patient)!,"Generation"),"read/observe no second identity");
            Check.Equal(watermark,Get<long>(Life(w.Patient)!,"EventSequence"),"read/observe no event");
            Check.Equal(0,token.GetType().GetProperties(F).Count(p=>p.SetMethod!=null),"token has no mutable setters");
            Check.Equal(0,token.GetType().GetFields(BindingFlags.Public|BindingFlags.Instance).Count(x=>!x.IsInitOnly),"no public mutable token fields");
        }));
        foreach(bool reverse in new[]{false,true})
            yield return new("ReforgePatientLife.LoadOrderAllPatientsResolved."+reverse,f=>Run(f,w=>{
                reversePatientOrder=reverse;w.Cast(4);var source=Observe(w.Pawn);var member=Observe(w.Patient);w.Load(w.Save());
                Check.Equal(true,Matches(w.Pawn,source),"source token retained through full load");Check.Equal(true,Matches(w.Patient,member),"member token retained through full load");
                w.Rebind();Near(0,w.Hit(w.Patient,7).Amount,"valid new effect survives both patient load orders");Near(23,w.Pool(4),"one existing balance");
            }));
        foreach(string missing in new[]{"container","patient"})
            yield return new("ReforgePatientLife.AbsentLoadClearsPreviousRuntime."+missing,f=>Run(f,w=>{
                var old=Observe(w.Patient);var xml=w.Xml();var node=xml.SelectSingleNode(missing=="container"?"//patientLives":"//patientLives/patient")!;node.ParentNode!.RemoveChild(node);
                w.Load(xml.OuterXml);Check.Equal<object?>(null,Life(w.Patient),"absent saved root clears prior runtime witness");Check.Equal(false,Matches(w.Patient,old),"preload reference cannot retain authority");
            }));
        yield return new("ReforgePatientLife.DefaultCampaignCannotObserve",f=>Run(f,w=>{
            Check.Equal<object?>(null,Call("PatientLifeRepository","ObserveLiving",w.Patient),"old/default campaign admission refused");
            w.Patient.health.SetDead();Check.Equal<object?>(null,Life(w.Patient),"default campaign death creates no patient");
        },false));
        yield return new("ReforgePatientLife.HistoricalDeadCannotBeObserved",f=>Run(f,w=>{
            Set(w.Patient.health,"healthState",PawnHealthState.Dead); // intentionally unsupported historical preexistence
            Check.Equal<object?>(null,Call("PatientLifeRepository","ObserveLiving",w.Patient),"dead historical corpse cannot create life");
            var corpse=w.MakeCorpse(w.Patient);Check.Equal<object?>(null,Death(w.Patient,corpse),"standalone corpse creation is no prior-life proof");
            Check.Equal<object?>(null,Life(w.Patient),"MakeCorpse does not invent life history");
        }));
        foreach(string corrupt in new[]{"null","duplicate","missingMarker","falseMarker","markerWithoutRoot","duplicateMarker","schema","unknown","duplicateScalar","negativeId","wrongLoadId","counter","phase","floor"})
            yield return new("ReforgePatientLife.StrictIndependentPayload."+corrupt,f=>Run(f,w=>{
                Observe(w.Patient);var xml=w.Xml();var p=xml.SelectSingleNode("//patient")!;var n=p[Root]!;
                switch(corrupt){
                    case "null":n.RemoveAll();n.SetAttribute("IsNull","True");break;
                    case "duplicate":p.AppendChild(n.CloneNode(true));break;
                    case "missingMarker":p.RemoveChild(p[Marker]!);break;
                    case "falseMarker":p[Marker]!.InnerText="False";break;
                    case "markerWithoutRoot":p.RemoveChild(n);break;
                    case "duplicateMarker":p.AppendChild(p[Marker]!.CloneNode(true));break;
                    case "schema":n["schema"]!.InnerText="999";break;
                    case "unknown":n.AppendChild(xml.CreateElement("futureAuthority"));break;
                    case "duplicateScalar":n.AppendChild(n["generation"]!.CloneNode(true));break;
                    case "negativeId":n["patientId"]!.InnerText="-1";break;
                    case "wrongLoadId":n["pawnId"]!.InnerText=w.Pawn.GetUniqueLoadID();break;
                    case "counter":n["eventSequence"]!.InnerText="1e3";break;
                    case "phase":n["phase"]!.InnerText="999";break;
                    case "floor":n["generationFloor"]!.InnerText="2";break;
                }
                w.Load(xml.OuterXml);Check.Equal(true,Get<bool>(w.Base.Archive,"IsValid"),"patient corruption cannot erase source career");
                Check.Equal<object?>(null,Call("PatientLifeRepository","ObserveLiving",w.Patient),"malformed patient cannot be repaired by observation");
                w.Load(w.Save());Check.Equal<object?>(null,Call("PatientLifeRepository","ObserveLiving",w.Patient),"resave retains invalidity");
            }));
        yield return new("ReforgePatientLife.CareerCorruptionDoesNotErasePatient",f=>Run(f,w=>{
            var token=Observe(w.Pawn);var xml=w.Xml();xml.SelectSingleNode("//career/TM_ReforgeCareer/schema")!.InnerText="999";
            w.Load(xml.OuterXml);Check.Equal(false,Get<bool>(w.Base.Archive,"IsValid"),"career corruption retained");
            Check.Equal(true,Matches(w.Pawn,token),"independent valid patient remains exact");
        }));
        yield return new("ReforgePatientLife.DirectNativeDeathRevokesBeforeConsumer",f=>Run(f,w=>{
            var old=Observe(w.Patient);w.Patient.health.SetDead();
            Check.Equal(true,w.Patient.Dead,"actual SetDead mutation");Check.Equal(false,Matches(w.Patient,old),"old life irrevocably revoked");
            Check.Equal("Dead",Status(w.Patient),"confirmed direct death");
            long eventId=Get<long>(Life(w.Patient)!,"EventSequence");
            w.Patient.health.SetDead();var diagnostics=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
            Check.Equal(1,diagnostics.Count,"one documented native duplicate-death diagnostic");Check.Equal(true,diagnostics[0].EndsWith(" set dead while already dead."),"exact native duplicate SetDead log");diagnostics.Clear();
            Check.Equal(eventId,Get<long>(Life(w.Patient)!,"EventSequence"),"duplicate SetDead no event");
            Check.Equal<object?>(null,Death(w.Patient,null),"death alone no ritual body proof");
        }));
        yield return new("ReforgePatientLife.NativeResurrectionAdvancesOnce",f=>Run(f,w=>{
            var old=Observe(w.Patient);w.DeathAndResurrection(w.Patient);var next=Life(w.Patient)!;
            Check.Equal(2L,Get<long>(next,"Generation"),"one dead-to-live generation");
            Check.Equal(false,Matches(w.Patient,old),"same pawn reference never restores old token");
            long watermark=Get<long>(next,"EventSequence");w.Patient.health.Notify_Resurrected(false,0f);
            Check.Equal(watermark,Get<long>(Life(w.Patient)!,"EventSequence"),"duplicate living callback no event");
            Check.Equal(true,Matches(w.Patient,next),"duplicate callback retains current generation");
        }));
        foreach(string callback in new[]{"save","throw","nestedDeath"})
            yield return new("ReforgePatientLife.ResurrectionCallbackUncertainty."+callback,f=>Run(f,w=>{
                var old=Observe(w.Patient);w.Patient.health.SetDead();string? saved=null;var failure=new InvalidOperationException("life witness callback uncertainty");
                onResurrection=p=>{onResurrection=null;Check.Equal(false,Matches(p,old),"old authority gone before callback");
                    if(callback=="save")saved=w.Save();if(callback=="throw")throw failure;if(callback=="nestedDeath")p.health.SetDead();};
                Exception? thrown=null;try{w.Patient.health.Notify_Resurrected(false,0f);}catch(Exception e){thrown=e;}
                if(callback=="throw")Check.Same(failure,thrown,"finalizer preserves original callback exception");
                if(saved!=null){w.Load(saved);Check.Equal("Terminal",Status(w.Patient),"callback-save uncertainty terminal");}
                Check.Equal(false,Matches(w.Patient,old),"failure never restores previous life");
                if(callback!="save")Check.Equal("Terminal",Status(w.Patient),"ambiguous callback terminal");
            }));
        foreach(string counter in new[]{"generation","eventSequence"})
            yield return new("ReforgePatientLife.NoCounterWrap."+counter,f=>Run(f,w=>{
                Observe(w.Patient);var xml=w.Xml();var n=xml.SelectSingleNode("//patient/"+Root)!;n[counter]!.InnerText=long.MaxValue.ToString();
                if(counter=="generation"){n["generationFloor"]!.InnerText=long.MaxValue.ToString();n["eventSequence"]!.InnerText=long.MaxValue.ToString();n["eventFloor"]!.InnerText=long.MaxValue.ToString();}
                else n["eventFloor"]!.InnerText=long.MaxValue.ToString();
                w.Load(xml.OuterXml);w.DeathAndResurrection(w.Patient);
                Check.Equal<object?>(null,Call("PatientLifeRepository","ObserveLiving",w.Patient),"overflow permanently refuses authority");
                Check.Equal("Terminal",Status(w.Patient),"counter exhaustion terminal");
                var after=w.Xml().SelectSingleNode("//patient/"+Root)!;
                Check.Equal(long.MaxValue.ToString(),after[counter]!.InnerText,"never wrap or reset floor");
            }));
        yield return new("ReforgePatientLife.ReplacementObjectDoesNotInherit",f=>Run(f,w=>{
            var token=Observe(w.Patient);var other=w.Ally(39);other.thingIDNumber=w.Patient.thingIDNumber;
            Check.Equal(false,Matches(other,token),"numeric/load identity collision cannot inherit reference");
            Check.Equal<object?>(null,Life(other),"read never binds replacement object");
        }));
        yield return new("ReforgePatientLife.KillIntentDoesNotConfirm",f=>Run(f,w=>{
            var token=Observe(w.Patient);skipKill=true;w.Patient.Kill(null);
            Check.Equal(false,w.Patient.Dead,"controlled external prefix skips actual Kill");
            Check.Equal(true,Matches(w.Patient,token),"failed intent no fake death");
            Check.Equal<object?>(null,Death(w.Patient,null),"no body receipt from skipped Kill");
        }));
        yield return new("ReforgePatientLife.KillCaptureBeforeFactionMutation",f=>Run(f,w=>{
            Observe(w.Patient);skipKill=true;Corpse? corpse=null;
            onKill=p=>{onKill=null;Set(p,"factionInt",null);p.health.SetDead();corpse=w.MakeCorpse(p);};
            w.Patient.Kill(null);var death=Check.NotNull(Death(w.Patient,corpse),"captured exact settled death");
            Check.Equal(true,Get<bool>(death,"OwnedAtDeath"),"live ownership captured before mutating later prefix");
        }));
        yield return new("ReforgePatientLife.NestedKillDoesNotSettleOuter",f=>Run(f,w=>{
            Observe(w.Patient);skipKill=true;long eventId=0;Corpse? corpse=null;bool nested=false;
            onKill=p=>{if(nested)return;nested=true;p.health.SetDead();eventId=Get<long>(Life(p)!,"EventSequence");corpse=w.MakeCorpse(p);p.Kill(null);
                Check.Equal<object?>(null,Death(p,corpse),"inner Kill cannot settle outer pending callback");};
            w.Patient.Kill(null);Check.Equal(eventId,Get<long>(Life(w.Patient)!,"EventSequence"),"one SetDead/Kill event");
            Check.NotNull(Death(w.Patient,corpse),"outer native boundary settles exact body");
        }));
        yield return new("ReforgePatientLife.DirectMakeCorpseAndConsumedBody",f=>Run(f,w=>{
            Observe(w.Patient);w.Patient.health.SetDead();var corpse=w.MakeCorpse(w.Patient);
            Check.Same(w.Patient,corpse.InnerPawn,"real native MakeCorpse InnerPawn");Check.Same(corpse,w.Patient.Corpse,"exact native parent holder");
            var death=Check.NotNull(Death(w.Patient,corpse),"direct SetDead then exact MakeCorpse");Check.Equal(true,Get<bool>(death,"Settled"),"settled exact body");
            Check.Equal(corpse.thingIDNumber,Get<int>(death,"CorpseId"),"stable corpse numeric identity");
            corpse.GetDirectlyHeldThings().Remove(w.Patient);w.Patient.health.Notify_Resurrected(false,0f);
            Check.Equal<object?>(null,Death(w.Patient,corpse),"native resurrection consumes old body authority");
        }));
        foreach(string loss in new[]{"destroyed","replaced","missingReference"})
            yield return new("ReforgePatientLife.HistoricalBodyLoss."+loss,f=>Run(f,w=>{
                Observe(w.Patient);w.Patient.health.SetDead();var corpse=w.MakeCorpse(w.Patient);Check.NotNull(Death(w.Patient,corpse),"initial witnessed body");
                if(loss=="destroyed")Set(corpse,"mapIndexOrState",(sbyte)-2);
                if(loss=="replaced"){corpse.GetDirectlyHeldThings().Remove(w.Patient);w.MakeCorpse(w.Patient);}
                if(loss=="missingReference"){string saved=w.Save();w.Corpses.Clear();w.Load(saved);var diagnostics=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
                    Check.Equal(1,diagnostics.Count,"one exact deliberately missing corpse reference");Check.Equal(true,diagnostics[0].StartsWith("Could not resolve reference to object with loadID "+corpse.GetUniqueLoadID()+" of type Verse.Corpse."),"only missing historical corpse diagnostic");diagnostics.Clear();}
                Check.Equal<object?>(null,Death(w.Patient,corpse),"lost exact body never ritual ready");
                w.Load(w.Save());Check.Equal<object?>(null,Death(w.Patient,corpse),"resave cannot repair body");
            }));
        foreach(int years in new[]{0,7,80})
            yield return new("ReforgePatientLife.HumanPatientAllAges."+years,f=>Run(f,w=>{
                Set(w.Patient.ageTracker,"ageBiologicalTicksInt",(long)years*3600000L);var token=Observe(w.Patient);
                Check.Equal(true,Matches(w.Patient,token),"patient age is independent from adult caster contract");
                w.Patient.health.SetDead();var corpse=w.MakeCorpse(w.Patient);Check.NotNull(Death(w.Patient,corpse),"ordinary witnessed native human of any age");
            }));
        foreach(string origin in new[]{"summonedComp","animalPolymorph"})
            yield return new("ReforgePatientLife.KnownOriginRefusalPersists."+origin,f=>Run(f,w=>{
                var components=(List<ThingComp>)typeof(ThingWithComps).GetField("comps",F)!.GetValue(w.Patient)!;
                ThingComp marker=origin=="summonedComp"?new CompSummoned{parent=w.Patient,Spawner=w.Pawn,Temporary=true}
                    :new CompPolymorph{parent=w.Patient,Original=new Pawn{def=new ThingDef{race=new RaceProperties{intelligence=Intelligence.Animal}}}};
                components.Add(marker);var token=Observe(w.Patient);Check.Equal(true,Matches(w.Patient,token),"life identity does not claim natural origin");
                w.Patient.health.SetDead();components.Remove(marker);var corpse=w.MakeCorpse(w.Patient);
                Check.Equal<object?>(null,Death(w.Patient,corpse),"known unsupported original cannot be cleared after death");
            }));
        foreach(string refusal in new[]{"questTags","hostedGuest","prisoner","unknownBody"})
            yield return new("ReforgePatientLife.BodyRefusalIndependentFromLife."+refusal,f=>Run(f,w=>{
                if(refusal=="questTags")w.Patient.questTags=["unexplained.subject"];
                if(refusal is "hostedGuest" or "prisoner"){w.Patient.guest=new Pawn_GuestTracker(w.Patient);Set(w.Patient.guest,"hostFactionInt",w.Pawn.Faction);Set(w.Patient.guest,"guestStatusInt",refusal=="prisoner"?GuestStatus.Prisoner:GuestStatus.Guest);}
                if(refusal=="unknownBody"){var definition=new ThingDef{defName="UnadaptedPatient",thingClass=typeof(Pawn),race=w.Patient.def.race,modContentPack=w.Patient.def.modContentPack};w.Patient.def=definition;}
                var token=Observe(w.Patient);Check.Equal(true,Matches(w.Patient,token),"ordinary life continuity still available");
                w.Patient.health.SetDead();var corpse=w.MakeCorpse(w.Patient);
                Check.Equal<object?>(null,Death(w.Patient,corpse),"unsupported body/quest cannot grant resurrection authority");
                w.Patient.questTags=null;Check.Equal<object?>(null,Death(w.Patient,corpse),"removing marker cannot erase refusal at death");
            }));
        foreach(int kind in new[]{1,3,5})foreach(bool source in new[]{false,true})
            yield return new($"ReforgePatientLife.OwnedEffectLifetime.{kind}.{(source?"Source":"Member")}",f=>Run(f,w=>{
                var wound=w.Wound();w.Cast(kind);float before=wound.Severity;
                w.DeathAndResurrection(source?w.Pawn:w.Patient);
                if(kind==3)Near(w.RawBleed(w.Patient),w.Patient.health.hediffSet.BleedRateTotal,"old marker loses authority immediately");
                if(kind==5)Near(9,w.Hit(w.Patient,9).Amount,"old Vigil pool has no life authority");
                w.Tick(kind==1?640:kind==5?460:161);
                Near(before,wound.Severity,"old Circle/Vigil pulse cannot heal resurrected life");
                Check.Equal(true,Get<bool>(w.Base.Archive,"IsValid"),"life retirement preserves career");
                Check.Equal("Completed",Get<object>(w.Receipt(kind)!,"Status").ToString(),"paid receipt survives life retirement");
            }));
        foreach(int kind in new[]{0,2})foreach(bool source in new[]{false,true})
            yield return new($"ReforgePatientLife.InstantCallbackLifetime.{kind}.{(source?"Source":"Target")}",f=>Run(f,w=>{
                var first=w.Wound(scar:kind==2);var second=w.Wound(scar:kind==2);first.Severity=kind==0?5:100;second.Severity=kind==0?4:90;float untouched=second.Severity;
                w.Base.Callback(first).After=()=>{w.Base.Callback(first).After=null;w.DeathAndResurrection(source?w.Pawn:w.Patient);};
                w.Cast(kind,false);Check.Equal(1,w.Base.Heals,"exactly one native operation before old life revoked");
                Near(untouched,second.Severity,"remaining old-life operation refused");
                Check.Equal("Faulted",Get<object>(w.Receipt(kind)!,"Status").ToString(),"uncertain remaining cast terminal");
            }));
        foreach(int kind in new[]{1,3,4,5})
            yield return new("ReforgePatientLife.OwnedTokensPersistAndLegacyRetires."+kind,f=>Run(f,w=>{
                w.Wound();w.Cast(kind);string paid=w.Save();var effect=w.Effect(kind)!;int cooldown=Get<int>(w.Receipt(kind)!,"CooldownUntil");
                w.Load(paid);w.Rebind();Check.Equal(false,Get<bool>(w.Effect(kind)!,"Ended"),"current exact life tokens survive saved load");
                var xml=w.Xml();string slot=kind==1?"circle":kind==3?"triageEffect":kind==4?"wardEffect":"vigilEffect";
                var node=xml.SelectSingleNode("//priestCore/"+slot)!;Check.Equal("2",node["schema"]!.InnerText,"owned wrapper upgraded explicitly");
                node.RemoveChild(node["life"]!);node["schema"]!.InnerText="1";w.Load(xml.OuterXml);w.Rebind();
                Check.Equal(true,Get<bool>(w.Effect(kind)!,"Ended"),"legacy active effect never reattaches to current life");
                Check.Equal(true,Get<bool>(w.Base.Archive,"IsValid"),"legacy retirement leaves career valid");
                Check.Equal(cooldown,Get<int>(w.Receipt(kind)!,"CooldownUntil"),"paid cooldown preserved");
                Check.Equal("1",w.Xml().SelectSingleNode("//priestCore/"+slot+"/schema")!.InnerText,"legacy wire stays legacy");
            }));
        yield return new("ReforgePatientLife.NoClinicalXpPaymentOrRelease",f=>Run(f,w=>{
            float mana=w.Base.Mana.CurLevel;
            var xmlBefore=w.Xml().SelectSingleNode("//TM_ReforgeCareer")!.OuterXml;
            Observe(w.Patient);w.DeathAndResurrection(w.Patient);for(int i=0;i<4;i++){Life(w.Patient);Death(w.Patient,null);}
            Near(mana,w.Base.Mana.CurLevel,"observation has no cost or new balance");
            Check.Equal(xmlBefore,w.Xml().SelectSingleNode("//TM_ReforgeCareer")!.OuterXml,"patient observation creates no progress/XP/receipts");
            // Identity-only unadmitted Game; constructing native History requires
            // the complete gameplay DefMap database and is outside this control.
            var unadmitted=(Game)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Game));
            Check.Equal(false,(bool)T("PriestGameplay").GetMethod("CampaignPermitted",F)!.Invoke(null,[unadmitted])!,"unadmitted game remains dormant");
        }));
        yield return new("ReforgePatientLife.InstalledProducerAndMutatorPriorityMetadata",f=>{
            var kill=Sorted(typeof(Pawn).GetMethod("Kill")!,"Prefixes");
            var capture=T("FireMageAssessmentKilledPatch").GetMethod("Prefix",F)!;
            Check.Equal(true,kill.Contains(capture),"actual installed Kill capture");
            foreach(var method in kill.Where(m=>m!=capture && m.DeclaringType?.Assembly==typeof(MagicAbility).Assembly))
                Check.Equal(true,Array.IndexOf(kill,capture)<Array.IndexOf(kill,method),"capture before actual same-owner mutator "+method.DeclaringType!.Name);
            var dead=Sorted(typeof(Pawn_HealthTracker).GetMethod("SetDead")!,"Postfixes");
            Check.Equal(true,dead.Any(m=>m.DeclaringType==T("FireMageAssessmentDeadPatch")),"singular actual SetDead producer installed");
            Check.Equal(1,dead.Count(m=>m.DeclaringType==T("FireMageAssessmentDeadPatch")),"no competing death allocator patch");
            foreach(var type in new[]{T("CrownDeathPatch"),T("InnerFireSourceKillPatch"),typeof(TorannMagicMod.KillPossessed_Patch),typeof(TorannMagicMod.Undead_Kill_Prefix)}){
                var prefix=type.GetMethod("Prefix",F)!;
                int priority=(int?)(prefix.CustomAttributes.FirstOrDefault(a=>a.AttributeType.Name=="HarmonyPriority")?.ConstructorArguments.First().Value)??400;
                var capturePriority=(int)capture.CustomAttributes.Single(a=>a.AttributeType.Name=="HarmonyPriority").ConstructorArguments[0].Value!;
                Check.Equal(true,capturePriority>priority,"explicit capture priority precedes same-owner native mutator metadata "+type.Name);
            }
        });
        yield return new("ReforgePatientLife.AbsentLoadFreshObservationCannotReviveOldToken",f=>Run(f,w=>{
            var old=Observe(w.Patient);var xml=w.Xml();var node=xml.SelectSingleNode("//patientLives/patient")!;node.ParentNode!.RemoveChild(node);
            w.Load(xml.OuterXml);Check.Equal<object?>(null,Life(w.Patient),"absent patient root clears previous runtime evidence");
            var fresh=Observe(w.Patient);
            Check.Equal(Get<long>(old,"Generation"),Get<long>(fresh,"Generation"),"both independent first observations may use generation one");
            Check.Equal(false,Matches(w.Patient,old),"fresh legitimate observation never revives an old persisted effect token");
            Check.Equal(true,Matches(w.Patient,fresh),"fresh exact token authorizes only its new lifeline");
            w.Load(w.Save());Check.Equal(false,Matches(w.Patient,old),"valid roundtrip cannot reconnect old lifeline");
            Check.Equal(true,Matches(w.Patient,fresh),"fresh lifeline survives valid roundtrip");
        }));
        foreach(string variant in new[]{"ordinary","unregisteredFlesh","unregisteredBody","foreignCorpseClass"})
            yield return new("ReforgePatientLife.OfficialAnimalBoundedCoverage."+variant,f=>Run(f,w=>{
                w.Animal();if(variant=="unregisteredFlesh")Set(w.Patient.RaceProps,"fleshType",new FleshTypeDef{defName="Normal",isOrganic=true,modContentPack=w.Pawn.def.modContentPack});
                if(variant=="unregisteredBody"){var old=w.Patient.RaceProps.body;var unregistered=new BodyDef{defName=old.defName,corePart=new BodyPartRecord{def=old.corePart.def},modContentPack=old.modContentPack};unregistered.ResolveReferences();w.Patient.RaceProps.body=unregistered;}
                if(variant=="foreignCorpseClass")w.Patient.RaceProps.corpseDef.thingClass=typeof(UnnaturalCorpse);
                var life=Observe(w.Patient);Check.Equal(true,Matches(w.Patient,life),"biological continuity independent from exact resurrection body coverage");
                w.Patient.health.SetDead();if(variant=="foreignCorpseClass")w.Patient.RaceProps.corpseDef.thingClass=typeof(Corpse);
                var corpse=w.MakeCorpse(w.Patient);Check.Equal(variant=="ordinary",Death(w.Patient,corpse)!=null,"official loaded anatomy/flesh/corpse identities required");
            }));
        foreach(string context in new[]{"reserved","visibleTarget","throwingAdapter"})
            yield return new("ReforgePatientLife.NativeQuestCoverage."+context,f=>Run(f,w=>{
                var quest=new Quest();QuestPart part=context=="reserved"?new QuestPart_ReservePawns{pawns=[w.Patient]}:
                    context=="visibleTarget"?new QuestPart_LookTargets{targets=[new GlobalTargetInfo(w.Patient)]}:new ThrowingQuestPart();
                quest.AddPart(part);Find.QuestManager.QuestsListForReading.Add(quest);Find.QuestManager.ActiveQuestsListForReading.Add(quest);
                if(context=="reserved")Check.Equal(true,QuestUtility.IsReservedByQuestOrQuestBeingGenerated(w.Patient),"actual native reservation");
                if(context=="visibleTarget")Check.Equal(false,QuestUtility.IsReservedByQuestOrQuestBeingGenerated(w.Patient),"visible native target is distinct from reservation");
                var token=Observe(w.Patient);w.Patient.health.SetDead();Check.Equal(true,w.Patient.Dead,"policy uncertainty cannot block native SetDead");
                Check.Equal(false,Matches(w.Patient,token),"native death still revokes prior life");
                Find.QuestManager.QuestsListForReading.Remove(quest);Find.QuestManager.ActiveQuestsListForReading.Remove(quest);
                Check.Equal<object?>(null,Death(w.Patient,w.MakeCorpse(w.Patient)),"unsupported at death cannot clear when quest disappears");
            }));
        yield return new("ReforgePatientLife.ActualInstalledSameOwnerMutatorOrder",f=>{
            var types=new[]{T("CrownDeathPatch"),T("InnerFireSourceKillPatch"),typeof(TorannMagicMod.KillPossessed_Patch),typeof(TorannMagicMod.Undead_Kill_Prefix)};
            var methods=types.Select(t=>t.GetMethod("Prefix",F)!).ToArray();var original=typeof(Pawn).GetMethod("Kill")!;var ht=harmony!.GetType();
            try{
                foreach(var type in types){var processor=ht.GetMethod("CreateClassProcessor")!.Invoke(harmony,[type])!;processor.GetType().GetMethod("Patch")!.Invoke(processor,null);}
                var sorted=Sorted(original,"Prefixes");var capture=T("FireMageAssessmentKilledPatch").GetMethod("Prefix",F)!;
                var info=ht.GetMethod("GetPatchInfo")!.Invoke(null,[original])!;var installed=((System.Collections.IEnumerable)info.GetType().GetField("Prefixes")!.GetValue(info)!).Cast<object>().ToArray();
                foreach(var method in methods){Check.Equal(1,sorted.Count(m=>m==method),"one actual installed mutator");Check.Equal(true,Array.IndexOf(sorted,capture)<Array.IndexOf(sorted,method),"actual installed capture precedes "+method.DeclaringType!.Name);
                    var patch=installed.Single(p=>Equals(p.GetType().GetProperty("PatchMethod")!.GetValue(p),method));Check.Equal(Owner,(string)patch.GetType().GetField("owner")!.GetValue(patch)!,"same owner cannot resolve individual order");}
            }finally{foreach(var method in methods)ht.GetMethod("Unpatch",[typeof(MethodBase),typeof(MethodInfo)])!.Invoke(harmony,[original,method]);}
            Check.Equal(true,HasInstalledLifecycleHook(T("FireMageAssessmentKilledPatch")),"scoped mutators leave single startup producer installed");
        });
        yield return new("ReforgePatientLife.ExistingSaveDispatchWithoutCareer",f=>Run(f,w=>{
            var token=Observe(w.Patient);string path=Path.Combine(f.WorkingDirectory,"patient-existing-dispatch.xml");PatientDispatch? carrier=new(w.Patient);
            try{Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref carrier,"data",w.Patient);Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(w.Patient,w.Patient.GetUniqueLoadID());Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}
            var xml=new XmlDocument();xml.Load(path);Check.Equal(1,xml.SelectNodes("//"+Root)!.Count,"existing dispatch saves independent patient root");Check.Equal(0,xml.SelectNodes("//TM_ReforgeCareer")!.Count,"absent career stays absent");
            carrier=null;try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref carrier,"data",w.Patient);var directory=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;
                directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory,[w.Patient]);Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}
            Check.Equal(true,Matches(w.Patient,token),"same existing dispatch loads exact patient independent of career early return");
        }));
        yield return new("ReforgePatientLife.KillCandidateCallbackSaveLoadsTerminal",f=>Run(f,w=>{
            var old=Observe(w.Patient);string? saved=null;skipKill=true;onKill=p=>saved=w.Save();w.Patient.Kill(null);onKill=null;
            Check.Equal(true,Matches(w.Patient,old),"skipped native Kill does not invent a death");w.Load(Check.NotNull(saved,"candidate callback saved"));
            Check.Equal("Terminal",Status(w.Patient),"saved unresolved candidate is terminal despite currently living pawn");
            Check.Equal(false,Matches(w.Patient,old),"load never infers callback success or restores old proof");
        }));
        yield return new("ReforgePatientLife.MissingPlayerContextDoesNotLogOrBlockDeath",f=>Run(f,w=>{
            var old=Observe(w.Patient);w.RemovePlayerContext();
            Check.Equal<Faction?>(null,Faction.OfPlayerSilentFail,"native missing-player context control");
            w.Patient.health.SetDead();Check.Equal(true,w.Patient.Dead,"missing ownership context cannot block native death");
            Check.Equal(false,Matches(w.Patient,old),"confirmed death revokes old life despite missing ownership context");
            var death=Check.NotNull(Call("PatientLifeRepository","ReadLatestDeath",w.Patient),"confirmed historical event survives refused ownership");
            Check.Equal(false,Get<bool>(death,"OwnedAtDeath"),"missing player context grants no owned death proof");
            RuntimeLog.AssertClean();
        }));
        yield return new("ReforgePatientLife.DirectDeathCallbackSaveLoadsTerminal",f=>Run(f,w=>{
            var old=Observe(w.Patient);string? saved=null;
            onDeath=p=>{onDeath=null;Check.Equal(true,p.Dead,"real native death before default-priority callback");Check.Equal("Dead",Status(p),"producer confirmed event before downstream save callback");
                Check.Equal(false,Matches(p,old),"immediate old-life revocation before callback save");saved=w.Save();};
            w.Patient.health.SetDead();Check.Equal(true,w.Patient.Dead,"native SetDead completes normally");
            w.Load(Check.NotNull(saved,"saved inside actual direct SetDead callback"));
            Check.Equal("Terminal",Status(w.Patient),"saved outstanding direct-death callback remains uncertain on load");
            Check.Equal(false,Matches(w.Patient,old),"loaded callback uncertainty cannot restore old life");
            w.Patient.health.Notify_Resurrected(false,0f);
            Check.Equal<object?>(null,Call("PatientLifeRepository","ObserveLiving",w.Patient),"later native resurrection cannot repair uncertain loaded witness");
        }));
        yield return new("ReforgePatientLife.DirectDeathCallbackExceptionPreservedAndTerminal",f=>Run(f,w=>{
            var old=Observe(w.Patient);var failure=new InvalidOperationException("controlled direct-death downstream callback");Exception? thrown=null;
            onDeath=p=>{onDeath=null;Check.Equal(true,p.Dead,"native irreversible death happened before callback exception");Check.Equal("Dead",Status(p),"producer confirmed event before downstream throwing callback");
                Check.Equal(false,Matches(p,old),"old life already revoked before callback exception");throw failure;};
            try{w.Patient.health.SetDead();}catch(Exception error){thrown=error;}
            Check.Same(failure,thrown,"death finalizer returns exact original downstream exception object");
            Check.Equal(true,w.Patient.Dead,"observer never rolls back actual native death");
            Check.Equal("Terminal",Status(w.Patient),"late direct-death callback exception terminally refuses authority");
            Check.Equal(false,Matches(w.Patient,old),"exception cannot revive previous authority");
        }));
        yield return new("ReforgePatientLife.NestedCorpseCannotCloseDirectDeathCallback",f=>Run(f,w=>{
            var old=Observe(w.Patient);string? saved=null;object? insideDeath=null;
            onDeath=p=>{onDeath=null;Check.Equal(true,p.Dead,"native death before nested corpse callback");Check.Equal("Dead",Status(p),"producer confirmed event before downstream corpse callback");
                Check.Equal(false,Matches(p,old),"old life revoked before nested native MakeCorpse");
                var corpse=w.MakeCorpse(p);insideDeath=Death(p,corpse);saved=w.Save();};
            w.Patient.health.SetDead();w.Load(Check.NotNull(saved,"save after nested MakeCorpse before outer SetDead return"));
            Check.Equal("Terminal",Status(w.Patient),"nested MakeCorpse cannot erase outer unresolved direct-death boundary");
            Check.Equal<object?>(null,insideDeath,"nested corpse cannot certify settled death while outer callback remains");
            Check.Equal(false,Matches(w.Patient,old),"nested callback load retains prior-life revocation");
        }));
        yield return new("ReforgePatientLife.ValidExhaustedLivingCounterBoundary",f=>Run(f,w=>{
            Observe(w.Patient);var xml=w.Xml();var node=xml.SelectSingleNode("//patient/"+Root)!;
            long generation=long.MaxValue/2+1;
            node["generation"]!.InnerText=node["generationFloor"]!.InnerText=generation.ToString();
            node["eventSequence"]!.InnerText=node["eventFloor"]!.InnerText=long.MaxValue.ToString();
            w.Load(xml.OuterXml);var exhausted=Check.NotNull(Life(w.Patient),"loaded structurally valid exhausted living token");
            Check.Equal(true,Matches(w.Patient,exhausted),"valid chronology authorizes current life before exhausted native transition");
            Check.Equal("Living",Status(w.Patient),"fixture reaches live counter exhaustion rather than malformed rejection");
            w.Patient.health.SetDead();Check.Equal(true,w.Patient.Dead,"exhaustion cannot block irreversible native death");
            Check.Equal("Terminal",Status(w.Patient),"exhausted next event refuses future authority");
            Check.Equal(false,Matches(w.Patient,exhausted),"exhausted prior token revoked");
            var after=w.Xml().SelectSingleNode("//patient/"+Root)!;
            foreach(string field in new[]{"generation","generationFloor"})Check.Equal(generation.ToString(),after[field]!.InnerText,"generation never wraps or resets: "+field);
            foreach(string field in new[]{"eventSequence","eventFloor"})Check.Equal(long.MaxValue.ToString(),after[field]!.InnerText,"event never wraps or resets: "+field);
            w.Patient.health.Notify_Resurrected(false,0f);
            Check.Equal<object?>(null,Call("PatientLifeRepository","ObserveLiving",w.Patient),"native resurrection cannot reset exhausted lifeline");
        }));
        foreach(string corrupt in new[]{"missing","duplicate","nonInteger","negative","overBound"})
            yield return new("ReforgePatientLife.StrictDirectDeathDepth."+corrupt,f=>Run(f,w=>{
                var old=Observe(w.Patient);var xml=w.Xml();var node=xml.SelectSingleNode("//patient/"+Root)!;
                Check.Equal("2",node["schema"]!.InnerText,"explicit required-depth patient schema");
                var depth=Check.NotNull(node["deathDepth"],"required direct-death depth scalar");
                if(corrupt=="missing")node.RemoveChild(depth);else if(corrupt=="duplicate")node.AppendChild(depth.CloneNode(true));
                else depth.InnerText=corrupt=="nonInteger"?"1e0":corrupt=="negative"?"-1":"33";
                w.Load(xml.OuterXml);Check.Equal("Terminal",Status(w.Patient),"malformed required depth cannot silently default");
                Check.Equal(false,Matches(w.Patient,old),"malformed depth revokes old runtime witness");
                Check.Equal<object?>(null,Call("PatientLifeRepository","ObserveLiving",w.Patient),"malformed depth cannot be repaired by observation");
            }));
        yield return new("ReforgePatientLife.PersistedDirectDeathDepthLoadsTerminal",f=>Run(f,w=>{
            var old=Observe(w.Patient);var xml=w.Xml();var node=xml.SelectSingleNode("//patient/"+Root)!;
            node["deathDepth"]!.InnerText="1";Check.Equal("False",node["transitionCommitted"]!.InnerText,"independent latch fixture starts clear");
            w.Load(xml.OuterXml);Check.Equal("Terminal",Status(w.Patient),"persisted direct boundary is uncertain even with clear other latches");
            Check.Equal(false,Matches(w.Patient,old),"independent direct boundary cannot restore pre-load authority");
        }));
        foreach(bool dead in new[]{false,true})
            yield return new("ReforgePatientLife.LegacyPatientSchemaPreservesTerminalHistory."+(dead?"Dead":"Living"),f=>Run(f,w=>{
                Observe(w.Patient);if(dead)w.Patient.health.SetDead();var xml=w.Xml();var node=xml.SelectSingleNode("//patient/"+Root)!;
                var fields=new[]{"patientId","pawnId","lifelineId","generation","eventSequence","generationFloor","eventFloor","deathCommitted","deathGeneration","deathEvent","ownedAtDeath","resurrectionRefusal"};
                var before=fields.ToDictionary(name=>name,name=>node[name]!.InnerText);
                node["schema"]!.InnerText="1";node.RemoveChild(node["deathDepth"]!);w.Load(xml.OuterXml);
                Check.Equal("Terminal",Status(w.Patient),"legacy callback completion cannot be inferred from missing depth");
                var migrated=w.Xml().SelectSingleNode("//patient/"+Root)!;Check.Equal("2",migrated["schema"]!.InnerText,"explicit terminal schema migration");
                foreach(string field in fields)Check.Equal(before[field],migrated[field]!.InnerText,"legacy identity/history scalar retained: "+field);
                Check.Equal(true,Get<bool>(w.Base.Archive,"IsValid"),"legacy patient uncertainty does not invalidate unrelated career");
                if(dead)w.Patient.health.Notify_Resurrected(false,0f);
                Check.Equal<object?>(null,Call("PatientLifeRepository","ObserveLiving",w.Patient),"legacy terminal record never resets or mints another lifeline");
            }));
    }
    sealed class NativeMainThreadScope:IDisposable
    {
        // Native MapPawns checks the actual game-thread identity. No getter or
        // Kill code is replaced, and no Unity assets/settings are initialized.
        readonly FieldInfo field=typeof(UnityData).GetField("mainThreadId",F)!;readonly object? previous;
        internal NativeMainThreadScope(){previous=field.GetValue(null);field.SetValue(null,System.Threading.Thread.CurrentThread.ManagedThreadId);Check.Equal(true,UnityData.IsInMainThread,"native game-thread identity for actual Kill");}
        public void Dispose()=>field.SetValue(null,previous);
    }
    public sealed class PatientDispatch:IExposable
    {readonly Pawn patient;public PatientDispatch(Pawn patient){this.patient=patient;}public void ExposeData()=>Call("PawnCareerSavePatch","Postfix",patient);}
    public sealed class ThrowingQuestPart:QuestPart
    {public override IEnumerable<GlobalTargetInfo> QuestLookTargets=>throw new InvalidOperationException("controlled unsupported quest adapter");}
    // One fixture-only carrier shared by accepted paid/defensive/Vigil envelopes.
    // Real Pawn.ExposeData serializes each repository beside that pawn's career.
    // This focused carrier calls the SAME repository for exact known references.
    // Missing carrier/child during LoadingVars must behave like an absent Pawn
    // root, including clearing pre-load CWT state; it must never preserve proof.
    internal static void ExposePatients(Pawn source,Pawn patient,IEnumerable<Pawn> cohort)
    {
        var repository=typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge.PatientLifeRepository");
        if(repository==null)return; // Accepted old DLL emits no additional wire.
        var expose=Check.NotNull(repository.GetMethod("Expose",F),"patient persistence dispatcher");
        var pawns=new[]{source,patient}.Concat(cohort).Where(p=>p!=null).Distinct().ToArray();
        Check.Equal(pawns.Length,pawns.Select(p=>p.thingIDNumber).Distinct().Count(),"fixture stable native IDs unique");
        var ordered=pawns.OrderBy(p=>p==source?0:p==patient?1:2).ThenBy(p=>p.thingIDNumber).ToArray();
        if(reversePatientOrder)Array.Reverse(ordered);
        bool entered=Scribe.EnterNode("patientLives");
        try{
            foreach(var pawn in ordered){
                string label=pawn==source?"source":pawn==patient?"patient":"other"+pawn.thingIDNumber;
                bool child=entered && Scribe.EnterNode(label);
                try{
                    if(Scribe.mode==LoadSaveMode.LoadingVars && !child){
                        var prior=Scribe.loader.curXmlParent;var empty=new XmlDocument();empty.LoadXml("<absentPatient/>");
                        try{Scribe.loader.curXmlParent=empty.DocumentElement;expose.Invoke(null,[pawn]);}
                        finally{Scribe.loader.curXmlParent=prior;}
                    }else expose.Invoke(null,[pawn]);
                }finally{if(child)Scribe.ExitNode();}
            }
        }finally{if(entered)Scribe.ExitNode();}
    }
    static MethodInfo[] Sorted(MethodBase original,string group)
    {
        var ht=harmony!.GetType();var info=ht.GetMethod("GetPatchInfo")!.Invoke(null,[original])!;
        var patches=info.GetType().GetField(group)!.GetValue(info)!;
        var list=((System.Collections.IEnumerable)patches).Cast<object>().ToArray();var patchType=ht.Assembly.GetType("HarmonyLib.Patch")!;
        var array=Array.CreateInstance(patchType,list.Length);for(int i=0;i<list.Length;i++)array.SetValue(list[i],i);
        var processor=ht.Assembly.GetType("HarmonyLib.PatchProcessor")!;
        var sorted=processor.GetMethod("GetSortedPatchMethods",[typeof(MethodBase),array.GetType()])!;
        return ((IEnumerable<MethodInfo>)sorted.Invoke(null,[original,array])!).ToArray();
    }
    sealed class World:IDisposable
    {
        internal readonly ReforgePriestPaidCoreTests.World Base;
        readonly RuntimeFixture fixture;readonly object defense;
        readonly BodyDef[] previousBodies=DefDatabase<BodyDef>.AllDefsListForReading.ToArray();
        readonly FleshTypeDef[] previousFlesh=DefDatabase<FleshTypeDef>.AllDefsListForReading.ToArray();
        readonly FactionManager factionManager=Find.FactionManager;
        readonly Faction[] previousFactions=Find.FactionManager.AllFactionsListForReading.ToArray();
        readonly Faction? previousPlayer=Find.FactionManager.OfPlayer;
        readonly StatDef? previousMaxHitPoints=StatDefOf.MaxHitPoints;
        internal readonly List<Corpse> Corpses=[];
        internal Pawn Pawn=>Base.Pawn;internal Pawn Patient=>Base.Patient;
        internal object Core=>Base.Core!;
        internal World(RuntimeFixture fixture,ReforgePriestPaidCoreTests.World core)
        {this.fixture=fixture;Base=core;defense=Activator.CreateInstance(typeof(ReforgePriestDefensiveIntegrationTests).GetNestedType("World",F)!,F,null,[fixture,core],null)!;
            // Construct the native manager state without Add's unrelated map
            // event notifications; the existing exact pawn faction is retained.
            factionManager.AllFactionsListForReading.RemoveAll(f=>f.IsPlayer);factionManager.AllFactionsListForReading.Add(Pawn.Faction);Set(factionManager,"ofPlayer",Pawn.Faction);
            Check.Same(Pawn.Faction,Faction.OfPlayer,"real native player faction before death capture");
            StatDefOf.MaxHitPoints=new StatDef{defName="MaxHitPoints",workerClass=typeof(StatWorker),defaultBaseValue=100,minValue=1,maxValue=100000,cacheable=false};
            Check.NotNull(Find.UniqueIDsManager,"native corpse ID allocator from shared paid fixture");
            Pawn.def.thingClass=typeof(Pawn);Pawn.def.stackLimit=1;Pawn.RaceProps.body.modContentPack=Pawn.def.modContentPack;
            if(typeof(ThingWithComps).GetField("comps",F)!.GetValue(Patient)==null)Set(Patient,"comps",new List<ThingComp>());
            DefDatabase<BodyDef>.Clear();DefDatabase<BodyDef>.Add(Pawn.RaceProps.body);
            var flesh=Pawn.RaceProps.FleshType;flesh.defName="Normal";flesh.modContentPack=Pawn.def.modContentPack;DefDatabase<FleshTypeDef>.Clear();DefDatabase<FleshTypeDef>.Add(flesh);
            var corpse=new ThingDef{defName="Corpse_Human",thingClass=typeof(Corpse),category=ThingCategory.Item,modContentPack=Pawn.def.modContentPack,comps=[]};DefDatabase<ThingDef>.Add(corpse);Pawn.RaceProps.corpseDef=corpse;
        }
        internal void Animal()
        {
            var body=new BodyDef{defName="LifeWitnessAnimalBody",modContentPack=Pawn.def.modContentPack,corePart=new BodyPartRecord{def=new BodyPartDef{defName="AnimalTorso",tags=[]}}};body.ResolveReferences();
            DefDatabase<BodyDef>.Add(body);var definition=new ThingDef{defName="LifeWitnessAnimal",thingClass=typeof(Pawn),category=ThingCategory.Pawn,modContentPack=Pawn.def.modContentPack,
                race=new RaceProperties{intelligence=Intelligence.Animal,body=body,corpseDef=Pawn.RaceProps.corpseDef}};
            Set(definition.race,"fleshType",Pawn.RaceProps.FleshType);DefDatabase<ThingDef>.Add(definition);Patient.def=definition;
            Check.Equal(true,Patient.RaceProps.Animal && Patient.RaceProps.IsFlesh && body.AllParts.Contains(body.corePart),"native organic animal with resolved anatomy");
        }
        internal void RemovePlayerContext(){factionManager.AllFactionsListForReading.RemoveAll(f=>f.IsPlayer);Set(factionManager,"ofPlayer",null);}
        internal IEnumerable<Pawn> Patients=>(IEnumerable<Pawn>)defense.GetType().GetField("Patients",F)!.GetValue(defense)!;
        internal bool Contains(Pawn p)=>Patients.Contains(p);
        internal Pawn Ally(int id)=>(Pawn)Invoke(defense,"Ally",id,3,0)!;
        internal Hediff_Injury Wound(bool scar=false)
        {var h=Base.Wound(scar:scar);h.def.injuryProps=new InjuryProps{bleedRate=0};h.def.everCurableByItem=false;return h;}
        internal float RawBleed(Pawn p)=>(float)Invoke(defense,"RawBleed",p)!;
        internal object? Effect(int kind)=>Get<object?>(Core,kind==1?"Circle":kind==3?"TriageEffect":kind==4?"WardEffect":"VigilEffect");
        internal object? Receipt(int kind)=>CallOnCore("ReceiptOrdinary",Enum.ToObject(T("PriestCastKind"),kind));
        object? CallOnCore(string name,params object?[] args)=>Invoke(Core,name,args);
        internal float Pool(int kind)=>Get<float>(Get<object>(Effect(kind)!,"Pool"),"Remaining");
        internal DamageInfo Hit(Pawn p,float amount)=>(DamageInfo)Invoke(defense,"Hit",p,amount,false)!;
        internal void Tick(int tick)=>Base.Tick(tick);
        internal void Rebind()=>Check.Equal(true,(bool)Call("PriestGameplay","Rebind",Pawn)!,"actual owner rebind");
        internal void Cast(int kind,bool complete=true)
        {
            if(kind==3){Invoke(defense,"Rank",3,1);var bleed=(Hediff_Injury)Invoke(defense,"Bleed",Patient,1f)!;bleed.def.everCurableByItem=false;float actual=Patient.health.hediffSet.BleedRateTotal;Check.Equal(true,float.IsFinite(actual) && actual>0,"actual finite positive native bleed before Triage admission");}
            if(kind==4)Invoke(defense,"Rank",4,1);
            if(kind==5){typeof(ReforgeTreeTests).GetMethod("Prerequisites",F)!.Invoke(null,[Base.Ledger,"Priest"]);typeof(ReforgeTreeTests).GetMethod("Receipts",F)!.Invoke(null,[Base.Ledger,"Priest"]);Base.Rank("Ultimate",1);}
            var target=kind is 1 or 5?new LocalTargetInfo(Patient.Position):new LocalTargetInfo(Patient);
            Check.Equal(true,(bool)Call("PaidPriestCoreCast","BeginOrdinary",Pawn,Enum.ToObject(T("PriestCastKind"),kind),target,1L,1L)!,"real paid admission");
            Strip();int until=Get<int>(Base.Pending!,"StartTick")+Get<int>(Base.Pending!,"Duration");for(int tick=Find.TickManager.TicksGame+1;tick<=until;tick++)Tick(tick);
            if(complete)Check.Equal("Completed",Get<object>(Receipt(kind)!,"Status").ToString(),"real completed paid effect");
        }
        void Strip(){if(Base.Driver!=null)foreach(var t in (List<Toil>)typeof(JobDriver).GetField("toils",F)!.GetValue(Base.Driver)!){t.preTickActions?.Clear();t.preTickIntervalActions?.Clear();}}
        internal void DeathAndResurrection(Pawn p)
        {p.health.SetDead();Check.Equal(true,p.Dead,"actual native irreversible SetDead");p.health.Notify_Resurrected(false,0f);Check.Equal(false,p.Dead,"actual native Notify_Resurrected");}
        internal Corpse MakeCorpse(Pawn p)
        {
            if(p.RaceProps.corpseDef==null){var d=new ThingDef{defName="LifeWitnessCorpse",thingClass=typeof(Corpse),category=ThingCategory.Item,modContentPack=p.def.modContentPack,comps=[]};DefDatabase<ThingDef>.Add(d);p.RaceProps.corpseDef=d;}
            Check.Equal(true,p.stackCount>0 && p.def.stackLimit>=p.stackCount,"native pawn stack fits one corpse container");
            Check.Equal<ThingOwner?>(null,p.holdingOwner,"native MakeCorpse starts with no prior holder");
            Set(p,"mapIndexOrState",(sbyte)-1); // Direct SetDead does not perform Kill's normal despawn.
            var corpse=Check.NotNull(p.MakeCorpse(null,false,0f),"actual native MakeCorpse");
            Check.Same(p,corpse.InnerPawn,"native returned corpse holds exact patient");Check.Same(corpse,p.Corpse,"native patient parent is exact returned corpse");
            Check.Same(corpse.GetDirectlyHeldThings(),p.holdingOwner,"native ThingOwner accepted exact patient");Corpses.Add(corpse);return corpse;
        }
        IEnumerable<ILoadReferenceable> References()=>Patients.Cast<ILoadReferenceable>().Concat(Corpses).Append(Pawn.Map);
        internal string Save()
        {
            string path=Path.Combine(fixture.WorkingDirectory,"patient-life-save.xml");var envelope=new Envelope(this);
            try{Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref envelope,"data",this);foreach(var v in References())Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(v,v.GetUniqueLoadID());Scribe.saver.FinalizeSaving();}
            finally{Scribe.ForceStop();}return File.ReadAllText(path);
        }
        internal XmlDocument Xml(){var xml=new XmlDocument();xml.LoadXml(Save());return xml;}
        internal void Load(string xml)
        {
            string path=Path.Combine(fixture.WorkingDirectory,"patient-life-load.xml");File.WriteAllText(path,xml);Envelope? envelope=null;
            try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref envelope,"data",this);var directory=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;
                foreach(var v in References())directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory,[v]);Scribe.loader.FinalizeLoading();Strip();}
            finally{Scribe.ForceStop();}
        }
        public void Dispose(){try{((IDisposable)defense).Dispose();}finally{factionManager.AllFactionsListForReading.Clear();factionManager.AllFactionsListForReading.AddRange(previousFactions);Set(factionManager,"ofPlayer",previousPlayer);StatDefOf.MaxHitPoints=previousMaxHitPoints;DefDatabase<BodyDef>.Clear();foreach(var d in previousBodies)DefDatabase<BodyDef>.Add(d);DefDatabase<FleshTypeDef>.Clear();foreach(var d in previousFlesh)DefDatabase<FleshTypeDef>.Add(d);}}
    }
    sealed class Envelope:IExposable
    {
        readonly World world;readonly IExposable defenseEnvelope;
        public Envelope(World world)
        {this.world=world;var d=world.GetType().GetField("defense",F)!.GetValue(world);defenseEnvelope=(IExposable)Activator.CreateInstance(typeof(ReforgePriestDefensiveIntegrationTests).GetNestedType("Envelope",F)!,F,null,[d],null)!;}
        public void ExposeData()
        {
            Scribe.EnterNode("career");try{defenseEnvelope.ExposeData();}finally{Scribe.ExitNode();}
        }
    }
}
