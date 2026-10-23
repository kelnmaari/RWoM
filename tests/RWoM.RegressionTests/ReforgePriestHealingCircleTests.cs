using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI;
namespace RWoM.RegressionTests;

internal static class ReforgePriestHealingCircleTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static Type T(string name) => Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + name), "owned Circle " + name);
    static object? Static(string type, string method, params object?[] a) => T(type).GetMethod(method, F)!.Invoke(null, a);
    static object? Call(object o, string method, params object?[] a) => o.GetType().GetMethod(method, F)!.Invoke(o, a);
    static V Get<V>(object o, string name) => (V)o.GetType().GetProperty(name, F)!.GetValue(o)!;
    static void Set(object o, string name, object value) => FleshStatTests.Set(o, name, value);
    static V Blank<V>() => (V)RuntimeHelpers.GetUninitializedObject(typeof(V));
    static object Binding(string family="Priest", string lineage="circle-lineage", string registration="circle-registration", string provider="circle-provider", string version="v1")
        => Activator.CreateInstance(T("CareerProviderBinding"), F, null, [1,lineage,registration,family,provider,version,true], null)!;
    static object Policy(int rank=3, int hands=0, float arcane=1, int kind=1)
        => Static("PriestCorePolicy","Create",Enum.ToObject(T("PriestCoreKind"),kind),rank,hands,arcane)!;
    static object? Create(World w, object? policy=null, object? binding=null, long identity=7, int start=100, IntVec3? center=null)
        => Static("PriestHealingCircle","Create",w.Caster,w.Map,center??w.Center,policy??Policy(),identity,binding??w.Binding,start);
    static object Ready(World w, object? policy=null) => Check.NotNull(Create(w,policy),"closed Circle created");
    static float Visit(World w, object circle, int tick, Func<bool>? guard=null, object? binding=null, long identity=7, string profile="Priest.tree.v1")
    { Set(Find.TickManager,"ticksGameInt",tick); return (float)Call(circle,"Visit",w.Caster,w.Map,identity,binding??w.Binding,profile,tick,guard??(()=>true))!; }
    static void Near(float a,float b,string why) => FleshStatTests.Near(a,b,why);
    static int Seed(int count=4)
    { for(int seed=1;;seed++){Rand.PushState(seed);bool yes=true;try{for(int i=0;i<count;i++)yes&=Rand.Chance(.8f);}finally{Rand.PopState();}if(yes)return seed;} }
    static float Success(World w, object circle, int tick, Func<bool>? guard=null)
    { Rand.PushState(Seed(12));try{return Visit(w,circle,tick,guard);}finally{Rand.PopState();} }
    public static IEnumerable<TestCase> Cases() => Core().Select(t=>new TestCase(t.Name,f=>{T("PriestHealingCircle");t.Body(f);}));
    static IEnumerable<TestCase> Core()
    {
        yield return new("ReforgePriestHealingCircle.FixedThreeTriageCenterAndTieOrder",_=>{
            using(var exact=new World()){
                var stronger=exact.Add(60,exact.Center);var top1=exact.Add(61,exact.Center);var top2=exact.Add(62,exact.Center);
                void Large(Pawn patient,float amount){var injury=exact.Wound(patient,1);injury.def.maxSeverity=float.MaxValue;injury.Severity=amount;}
                Large(exact.Patient,33554432);exact.Wound(exact.Patient,1);Large(stronger,33554432);exact.Wound(stronger,2);Large(top1,100000000);Large(top2,100000000);
                Check.Equal("61,62,60",string.Join(',',Get<IEnumerable<int>>(Ready(exact),"CohortIds")),"exact summed HP orders totals differing below float precision before ID tie-break");
            }
            using var w=new World();var far=w.Add(60,new(26,0,20));var near=w.Add(59,w.Center);var tie=w.Add(58,w.Center);var fourth=w.Add(57,w.Center);var outside=w.Add(55,new(28,0,20));
            foreach(var p in new[]{far,near,tie,fourth})w.Wound(p,20);w.Wound(outside,100);var c=Ready(w);
            Check.Equal("57,58,59",string.Join(',',Get<IEnumerable<int>>(c,"CohortIds")),"fixed at most three, severity/distance/ID, center included");
            var late=w.Add(56,w.Center);w.Wound(late,100);Near(54,Success(w,c,100),"three original native patients only");Near(100,late.health.hediffSet.hediffs[0].Severity,"late arrival excluded");Near(20,far.health.hediffSet.hediffs[0].Severity,"fourth cohort excluded");
        });
        yield return new("ReforgePriestHealingCircle.NativeCenterGeometryAndClosedInputs",_=>{
            using var w=new World();w.Wound(w.Patient,10);Check.NotNull(Create(w),"native clear shoot line");
            Check.Equal<object?>(null,Create(w,center:new(55,0,10)),"strict45 range");w.Position(w.Patient,w.Caster.Position);Check.NotNull(Create(w,center:w.Caster.Position),"native self center with injured patient");w.Position(w.Patient,w.Center);
            Check.Equal<object?>(null,Create(w,center:new(-1,0,0)),"native inbounds");w.Block(w.Center);Check.Equal<object?>(null,Create(w),"native path-grid walkability");w.Unblock(w.Center);
            w.Fog(w.Center,true);Check.Equal<object?>(null,Create(w),"native fog");w.Fog(w.Center,false);w.Wall();Check.Equal<object?>(null,Create(w),"actual full wall blocks native shoot line including lean sources");
            Check.Equal<object?>(null,Create(w,identity:0),"positive durable identity required");Check.Equal<object?>(null,Create(w,binding:Binding(family:"InnerFire")),"Priest family only");Check.Equal<object?>(null,Create(w,policy:Policy(kind:0)),"Circle policy only");Check.Equal<object?>(null,Create(w,start:int.MaxValue-2000),"checked expiry");
        });
        yield return new("ReforgePriestHealingCircle.FourOriginalWoundsNativeChanceAndStableOrder",_=>{
            using var w=new World();for(int i=0;i<6;i++)w.Wound(w.Patient,10,id:106-i);var c=Ready(w);Rand.PushState(784);
            bool[] rolls;try{rolls=Enumerable.Range(0,4).Select(_=>Rand.Chance(.8f)).ToArray();}finally{Rand.PopState();}
            w.Rolls=0;Rand.PushState(784);try{Near(Math.Min(36,10*rolls.Count(x=>x)),Visit(w,c,100),"native80 percent sequence");}finally{Rand.PopState();}
            Check.Equal(string.Join(',',Enumerable.Range(0,4).Where(i=>rolls[i]).Select(i=>101+i)),string.Join(',',w.HealOrder),"four selected highest severity/nativeID originals");Check.Equal(4,w.Rolls,"one actual native roll per selected wound");
            Near(0,Visit(w,c,100),"same pulse never retries failed rolls");Check.Equal(4,w.Rolls,"replay no draws");
        });
        yield return new("ReforgePriestHealingCircle.FiniteLifetimeCapHighArcaneAndHands",_=>{
            using var w=new World();var h=w.Wound(w.Patient,500);var c=Ready(w,Policy(hands:5,arcane:100));float restored=0;
            for(int n=0;n<9;n++)restored+=Success(w,c,100+n*300);Near(39.6f,restored,"arcane cannot amplify lifetime cap");Near(460.4f,h.Severity,"actual native delta bounded");Near(0,Visit(w,c,2560),"expiry");Check.Equal(true,Get<bool>(c,"Ended"),"expires terminal");
        });
        yield return new("ReforgePriestHealingCircle.NinePulsesSkippedClockNoCatchup",_=>{
            using var w=new World();w.Wound(w.Patient,500);var c=Ready(w,Policy(arcane:.01f));float total=0;
            for(int n=0;n<9;n++){total+=Success(w,c,100+n*300);Near(0,Visit(w,c,100+n*300),"no duplicate pulse");}
            Near(1.62f,total,"exact nine scheduled operations");Check.Equal(9,w.HealOrder.Count,"nine actual native calls");Near(0,Visit(w,c,2559),"after final pulse before expiry");
            var jump=Ready(w,Policy(arcane:.01f));Near(.18f,Success(w,jump,1300),"only latest newly due pulse");Check.Equal(5,Get<int>(jump,"NextPulse"),"older four expire");Near(0,Visit(w,jump,1299),"backward clock refused");Check.Equal(true,Get<bool>(jump,"Ended"),"rollback permanently stops");
        });
        yield return new("ReforgePriestHealingCircle.RadiusDepartureReturnAndCasterMovement",_=>{
            using var w=new World();var h=w.Wound(w.Patient,100);var c=Ready(w);w.Position(w.Caster,new(90,0,90));Near(18,Success(w,c,100),"autonomous patient has no caster distance gate");
            w.Position(w.Patient,new(28,0,20));Near(0,Success(w,c,400),"outside radius skips");w.Position(w.Patient,w.Center);Near(18,Success(w,c,700),"return retains remaining budget");Near(0,Success(w,c,1000),"no refill after return");Near(64,h.Severity,"finite original patient budget");
        });
        yield return new("ReforgePriestHealingCircle.RelationshipSkipAndObservedDeathTerminal",f=>{
            foreach(bool reload in new[]{false,true})
            {
                using var probe=new World();var original=probe.Wound(probe.Patient,100);var effect=Ready(probe);Near(18,Success(probe,effect,100),"first pulse spends18from fixed patient");
                Set(probe.Patient.health,"healthState",PawnHealthState.Dead);string? observedDeadSave=null;int nativeBefore=probe.HealOrder.Count;int rollsBefore=probe.Rolls;
                Near(0,Visit(probe,effect,101,()=>{observedDeadSave=Save(f,probe,effect);return true;}),"dead observation between pulses performs no heal");
                Check.Equal(1,Get<int>(effect,"NextPulse"),"non-due death visit does not consume next pulse");Check.Equal(rollsBefore,probe.Rolls,"non-due observation makes no RNG call");
                Set(probe.Patient.health,"healthState",PawnHealthState.Mobile);var replacement=probe.Add(53,probe.Center);var replacementWound=probe.Wound(replacement,500);
                var activeEffect=reload?Load(f,probe,observedDeadSave!):effect;Rand.PushState(Seed(12));int beforeDueRolls=probe.Rolls;
                try{Near(0,Visit(probe,activeEffect,400),"observed dead slot cannot revive before next due pulse, including a callback save/reload");}finally{Rand.PopState();}
                Check.Equal(beforeDueRolls,probe.Rolls,"retired patient draws no native chance even on a due pulse");Check.Equal(nativeBefore,probe.HealOrder.Count,"retired patient and late replacement invoke no further native Heal");
                Near(82,original.Severity,"no revived original healing");Near(500,replacementWound.Severity,"late patient never replaces historical slot");Check.Equal("52",string.Join(',',Get<IEnumerable<int>>(activeEffect,"CohortIds")),"same historical member ID retained");
                var saved=new XmlDocument();saved.LoadXml(observedDeadSave!);Check.Equal("True",saved.SelectSingleNode("//cohort/li/terminal")!.InnerText,"retirement persisted before authority callback save");Near(18,float.Parse(saved.SelectSingleNode("//cohort/li/remainingBudget")!.InnerText,System.Globalization.CultureInfo.InvariantCulture),"terminal slot keeps remaining lifetime budget");
                var resaved=Save(f,probe,activeEffect);var reloaded=Load(f,probe,resaved);var persisted=new XmlDocument();persisted.LoadXml(Save(f,probe,reloaded));Check.Equal("True",persisted.SelectSingleNode("//cohort/li/terminal")!.InnerText,"terminal marker survives resave");Near(18,float.Parse(persisted.SelectSingleNode("//cohort/li/remainingBudget")!.InnerText,System.Globalization.CultureInfo.InvariantCulture),"resave never refills or reassigns remaining allowance");Near(0,Visit(probe,reloaded,700),"resaved slot stays terminal");
            }
            using var w=new World();var h=w.Wound(w.Patient,100);var c=Ready(w);w.Hostile(true);Near(0,Success(w,c,100),"invalid current relationship skips pulse");w.Hostile(false);Near(18,Success(w,c,400),"lawful relationship returns without budget refill");
            Set(w.Patient.health,"healthState",PawnHealthState.Dead);Near(0,Success(w,c,700),"observed death retires slot");Set(w.Patient.health,"healthState",PawnHealthState.Mobile);var loaded=Load(f,w,Save(f,w,c));Near(0,Success(w,loaded,1000),"revival cannot reactivate observed terminal patient");Near(82,h.Severity,"terminal slot never restored");
        });
        yield return new("ReforgePriestHealingCircle.StaleOriginalAndReentrantPulseClaim",f=>{
            foreach(bool uncertain in new[]{false,true})
            {
                using var capped=new World();var initial=capped.Wound(capped.Patient,100);var later=capped.Wound(capped.Patient,80);var effect=Ready(capped);
                capped.Callback(initial).After=()=>{if(uncertain)initial.def=new HediffDef{defName="CircleNatural",maxSeverity=10000};else initial.Severity=100;};
                Near(uncertain?0:18,Success(capped,effect,100),"untrusted postnative identity cannot refill patient allowance; trusted net-noop refunds");
                Near(uncertain?82:100,initial.Severity,"actual initial native Heal before post-Def swap/net-noop");Near(uncertain?80:62,later.Severity,"uncertainty stops later wounds");
                Check.Equal(uncertain,Get<bool>(effect,"Ended"),"untrusted observation terminal; trusted noop remains active");
                if(uncertain){var loaded=Load(f,capped,Save(f,capped,effect));Near(0,Success(capped,loaded,400),"reload cannot revive uncertain native Circle");Check.Equal(1,capped.HealOrder.Count,"no replay or later pulse after uncertainty");}
            }
            using var w=new World();var first=w.Wound(w.Patient,20,id:100);var stale=w.Wound(w.Patient,10,id:101);var c=Ready(w);w.Callback(first).After=()=>{Near(0,Visit(w,c,100),"native reentry sees claimed pulse");stale.Severity=15;w.Wound(w.Patient,100,id:102);};
            Near(18,Success(w,c,100),"only unchanged original");Near(15,stale.Severity,"stale skipped while context valid");Check.Equal(false,Get<bool>(c,"Ended"),"stale wound alone does not terminate");Check.Equal(1,w.HealOrder.Count,"new callback injury never admitted this pulse");
        });
        yield return new("ReforgePriestHealingCircle.SaveDuringHealConservativelySpendsRequestAndPulse",f=>{
            using var w=new World();var h=w.Wound(w.Patient,100);w.Wound(w.Patient,80);var c=Ready(w);string? saved=null;w.Callback(h).After=()=>{saved=Save(f,w,c);};Near(36,Success(w,c,100),"original completes two native operations");
            var loaded=Load(f,w,saved!);int before=w.HealOrder.Count;Near(0,Visit(w,loaded,100),"midcallback save cannot retry pending pulse");Check.Equal(before,w.HealOrder.Count,"no replayed native call");Near(18,Success(w,loaded,400),"unresolved18 reservation stays consumed in saved remaining36 budget");Near(0,Success(w,loaded,700),"conservative total remains finite");
        });
        yield return new("ReforgePriestHealingCircle.PrepareDenialStickyAndPersisted",f=>{
            foreach(bool deny in new[]{false,true}){using var w=new World();var h=w.Wound(w.Patient,100);var c=Ready(w);bool refused=false;int after=0;
                bool Guard(){if(refused){after++;return true;}if(deny&&new System.Diagnostics.StackTrace().GetFrames().Any(x=>x.GetMethod()?.DeclaringType?.Name=="PreparedWoundHealing")){refused=true;return false;}return true;}
                Near(deny?0:18,Success(w,c,100,Guard),"Prepare refusal permanently ends Circle");Check.Equal(0,after,"never reevaluate denied current context");Check.Equal(deny,Get<bool>(c,"Ended"),"terminal persisted before callbacks");
                var loaded=Load(f,w,Save(f,w,c));Near(deny?0:18,Success(w,loaded,400),"reload cannot revive refusal; control progresses");Near(deny?100:64,h.Severity,"actual native control/denial");}
        });
        yield return new("ReforgePriestHealingCircle.ExactCurrentContextAndOwnershipLoss",_=>{
            using(var structural=new World()){
                var injury=structural.Wound(structural.Patient,10);var effect=Ready(structural);structural.Caster.thingIDNumber=99;
                Near(0,Visit(structural,effect,100),"first observed invalid native owner ID refuses");structural.Caster.thingIDNumber=51;
                Check.Equal(false,Get<bool>(effect,"IsValid"),"observed structural invalidity permanently latched");Near(0,Success(structural,effect,400),"repair cannot revive invalid owner identity");Near(10,injury.Severity,"structural mismatch never heals");
            }
            foreach(string mismatch in new[]{"lineage","registration","provider","version","cast","profile","authority","map","caster"}){using var w=new World();var h=w.Wound(w.Patient,10);var c=Ready(w);
                object b=mismatch=="lineage"?Binding(lineage:"other"):mismatch=="registration"?Binding(registration:"other"):mismatch=="provider"?Binding(provider:"other"):mismatch=="version"?Binding(version:"other"):w.Binding;
                if(mismatch=="map")((List<Map>)typeof(Game).GetField("maps",F)!.GetValue(Current.Game)!).Clear();if(mismatch=="caster")Set(w.Caster.health,"healthState",PawnHealthState.Dead);
                Near(0,Visit(w,c,100,()=>mismatch!="authority",b,mismatch=="cast"?8:7,mismatch=="profile"?"Priest.tree.v2":"Priest.tree.v1"),"exact current trusted context required");Check.Equal(true,Get<bool>(c,"Ended"),"loss terminal "+mismatch);Near(10,h.Severity,"no native healing after mismatch");}
        });
        yield return new("ReforgePriestHealingCircle.NativeExceptionCannotReplayReservation",f=>{
            using var w=new World();var h=w.Wound(w.Patient,100);var c=Ready(w);string? saved=null;w.Callback(h).After=()=>{saved=Save(f,w,c);throw new InvalidOperationException("Circle native callback uncertain");};
            try{Success(w,c,100);throw new Exception("native exception swallowed");}catch(TargetInvocationException e)when(e.InnerException is InvalidOperationException){}
            w.Callback(h).After=null;Near(0,Success(w,c,400),"exception terminal");var loaded=Load(f,w,saved!);Near(0,Visit(w,loaded,100),"save before thrown completion consumes pulse");Near(18,Success(w,loaded,400),"saved uncertain request stays consumed");
        });
        yield return new("ReforgePriestHealingCircle.ActualScribeResumeAndMissingHistoricalReference",f=>{
            using var w=new World();w.Wound(w.Patient,100);var c=Ready(w);Near(18,Success(w,c,100),"first native pulse");var loaded=Load(f,w,Save(f,w,c));Near(0,Visit(w,loaded,100),"saved pulse cursor");Near(18,Success(w,loaded,400),"explicit exact rebind allows later pulse");
            string xml=Save(f,w,c);var d=new XmlDocument();d.LoadXml(xml);d.SelectSingleNode("//cohort/li/patient")!.Attributes!.Append(d.CreateAttribute("IsNull")).Value="True";d.SelectSingleNode("//cohort/li/patient")!.InnerText="";
            var missing=Load(f,w,d.OuterXml);Check.Equal(true,Get<bool>(missing,"IsValid"),"missing historical recipient becomes terminal, never replacement");Near(0,Success(w,missing,700),"missing fixed member cannot heal");Check.Equal("52",string.Join(',',Get<IEnumerable<int>>(missing,"CohortIds")),"historical ID preserved");
        });
        yield return new("ReforgePriestHealingCircle.ClosedScribeCorruptionPermanentAfterResave",f=>{
            using var w=new World();w.Wound(w.Patient,100);var c=Ready(w);string original=Save(f,w,c);
            foreach(var v in new[]{("schema","2"),("invalid","True"),("castIdentity","0"),("casterId","99"),("mapId","99"),("rank","4"),("handsRank","6"),("arcane","NaN"),("startTick","2147483647"),("expiryTick","2561"),("lastVisitTick","101"),("nextPulse","10"),("profile","foreign"),("originalBudget","99"),("remainingBudget","-1"),("patientId","51")}){
                var d=new XmlDocument();d.LoadXml(original);d.SelectSingleNode("//"+v.Item1)!.InnerText=v.Item2;var bad=Load(f,w,d.OuterXml);Check.Equal(false,Get<bool>(bad,"IsValid"),"reject contradictory saved "+v.Item1);Near(0,Visit(w,bad,100),"invalid never executes");var again=Load(f,w,Save(f,w,bad));Check.Equal(false,Get<bool>(again,"IsValid"),"invalidity preserved after resave "+v.Item1);
            }
            foreach(bool terminal in new[]{true,false}){
                var d=new XmlDocument();d.LoadXml(original);d.SelectSingleNode("//lastVisitTick")!.InnerText="2560";d.SelectSingleNode("//nextPulse")!.InnerText="9";d.SelectSingleNode("//ended")!.InnerText=terminal?"True":"False";Set(Find.TickManager,"ticksGameInt",2560);
                var expired=Load(f,w,d.OuterXml);Check.Equal(terminal,Get<bool>(expired,"IsValid"),"expired visited cursor requires persisted terminal marker");if(!terminal)Check.Equal(false,Get<bool>(Load(f,w,Save(f,w,expired)),"IsValid"),"forged nonterminal expired payload stays invalid");
            }
            foreach(string shape in new[]{"unknown","duplicate","missing","nullcohort","duplicatepatient","missingcaster","missingmap","nullscalar"}){
                var d=new XmlDocument();d.LoadXml(original);var state=d.SelectSingleNode("/root/data")!;
                if(shape=="unknown")state.AppendChild(d.CreateElement("foreign"));if(shape=="duplicate")state.AppendChild(state["schema"]!.CloneNode(true));if(shape=="missing")state.RemoveChild(state["rank"]!);
                if(shape=="duplicatepatient")state["cohort"]!.AppendChild(state["cohort"]!.FirstChild!.CloneNode(true));
                string? nil=shape=="nullcohort"?"cohort":shape=="missingcaster"?"caster":shape=="missingmap"?"map":shape=="nullscalar"?"rank":null;
                if(nil!=null){state[nil]!.RemoveAll();state[nil]!.Attributes!.Append(d.CreateAttribute("IsNull")).Value="True";}
                var bad=Load(f,w,d.OuterXml);Check.Equal(false,Get<bool>(bad,"IsValid"),"reject schema envelope "+shape);Check.Equal(false,Get<bool>(Load(f,w,Save(f,w,bad)),"IsValid"),"envelope invalidity survives resave");
            }
        });
        yield return new("ReforgePriestHealingCircle.DuplicateNativeCohortAndWoundIdentityConservative",_=>{
            using var w=new World();w.Wound(w.Patient,100);var duplicate=w.Add(52,w.Center);w.Wound(duplicate,200);Check.Equal<object?>(null,Create(w),"ambiguous native pawn identities excluded both; empty cohort refuses");
            var spawned=(IList<Pawn>)w.Map.mapPawns.AllPawnsSpawned;spawned.RemoveAt(Enumerable.Range(0,spawned.Count).Single(i=>ReferenceEquals(spawned[i],duplicate)));Check.Equal(true,spawned.Any(p=>ReferenceEquals(p,w.Patient)),"original patient remains after exact-reference removal");Check.Equal(false,spawned.Any(p=>ReferenceEquals(p,duplicate)),"duplicate exact native object removed");var a=w.Wound(w.Patient,20,id:2);w.Wound(w.Patient,10,id:2);Check.Equal<object?>(null,Create(w),"ambiguous wounds never triage as lawful injured patient; empty cohort refuses");Near(20,a.Severity,"no native effect");
        });
        yield return new("ReforgePriestHealingCircle.DormantNoAutomaticTickOrRewards",_=>{
            using var w=new World();var h=w.Wound(w.Patient,10);var c=Ready(w);Check.Equal(true,c is IExposable,"owned saved mechanics");Check.Equal(false,c is Thing||c is MapComponent,"no auto-running carrier");Near(10,h.Severity,"factory never heals");Check.Equal(0,w.HealOrder.Count,"only explicit trusted Visit can invoke native effects");
        });
    }
    public sealed class CallbackComp:HediffComp
    {public Action? After;public override void CompPostInjuryHeal(float amount){active!.HealOrder.Add(parent.loadID);After?.Invoke();}}
    static World? active;
    static bool Cache(HediffSet __instance)=>active==null||!active.Pawns.Any(p=>ReferenceEquals(__instance,p.health.hediffSet));
    static bool State(Pawn_HealthTracker __instance)=>active==null||!active.Pawns.Any(p=>ReferenceEquals(__instance,p.health));
    static void Rolled(float __0){if(active!=null&&__0==.8f)active.Rolls++;}
    // Only health notification/cache collaborators are controlled. Native Heal,
    // CanHealNaturally, Rand.Chance, FogGrid/PathGrid/edifice LOS and Scribe execute.
    sealed class World:IDisposable
    {
        internal readonly Pawn Caster,Patient;internal readonly Map Map;internal readonly IntVec3 Center=new(20,0,20);internal readonly object Binding;
        internal readonly List<Pawn>Pawns=[];internal readonly List<int>HealOrder=[];internal int Rolls;
        readonly Game? previous=Current.Game;readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;readonly object harmony;readonly string id="rwom.circle.fixture."+Guid.NewGuid();
        readonly Faction faction=new(){def=new FactionDef{defName="CircleFaction"}};readonly Faction other=new(){def=new FactionDef{defName="CircleOther"}};readonly BodyDef body;readonly PathGrid grid;int next=100;
        internal World(){Current.Game=Blank<Game>();Set(Current.Game,"tickManager",new TickManager());Set(Find.TickManager,"ticksGameInt",100);Map=Blank<Map>();Map.uniqueID=8;Map.info=new MapInfo{Size=new(100,1,100)};Set(Current.Game,"maps",new List<Map>{Map});Map.cellIndices=new CellIndices(Map);Map.thingGrid=new ThingGrid(Map);Map.edificeGrid=new EdificeGrid(Map);Map.coverGrid=new CoverGrid(Map);Map.fogGrid=new FogGrid(Map);Map.mapPawns=new MapPawns(Map);Map.weatherManager=Blank<WeatherManager>();Map.weatherManager.map=Map;Map.weatherManager.curWeather=Map.weatherManager.lastWeather=new WeatherDef{defName="CircleClear",maxRangeCap=-1f,accuracyMultiplier=1f};
            grid=new PathGrid(Map,new PathGridDef());var pathing=Blank<Pathing>();Set(pathing,"map",Map);Set(pathing,"normal",new PathingContext(Map,grid));Set(pathing,"fenceBlocked",new PathingContext(Map,grid));Map.pathing=pathing;
            var root=new BodyPartRecord{def=new BodyPartDef{defName="CircleRoot"}};body=new BodyDef{corePart=root};body.AllParts.Add(root);var part=new BodyPartRecord{def=new BodyPartDef{defName="CirclePart"},parent=root};root.parts.Add(part);body.AllParts.Add(part);
            Caster=Add(51,new(10,0,10));Patient=Add(52,Center);Binding=ReforgePriestHealingCircleTests.Binding();active=this;harmony=Activator.CreateInstance(ht,id)!;Patch(typeof(HediffSet).GetMethod("DirtyCache")!,nameof(Cache));Patch(typeof(Pawn_HealthTracker).GetMethod("CheckForStateChange")!,nameof(State));Patch(typeof(Rand).GetMethod("Chance")!,nameof(Rolled),true);
        }
        internal Pawn Add(int id,IntVec3 position){var def=Blank<ThingDef>();def.defName="CircleHuman";def.category=ThingCategory.Pawn;def.size=new(1,1);def.race=new RaceProperties{intelligence=Intelligence.Humanlike,body=body};Set(def.race,"fleshType",new FleshTypeDef{isOrganic=true});var p=new Pawn{def=def,thingIDNumber=id,kindDef=new PawnKindDef()};p.health=new Pawn_HealthTracker(p);p.needs=new Pawn_NeedsTracker(p);p.mindState=new Pawn_MindState(p);Set(p,"comps",new List<ThingComp>{new CompForbiddable{parent=p}});Set(p,"factionInt",faction);Set(p,"mapIndexOrState",(sbyte)0);Position(p,position);Pawns.Add(p);((IList<Pawn>)Map.mapPawns.AllPawnsSpawned).Add(p);return p;}
        internal void Position(Pawn p,IntVec3 x)=>Set(p,"positionInt",x);
        internal Hediff_Injury Wound(Pawn p,float hp,int? id=null){var h=new Hediff_Injury{pawn=p,Part=body.AllParts[1],loadID=id??next++,def=new HediffDef{defName="CircleNatural",maxSeverity=10000}};h.comps=[new CallbackComp{parent=h,props=new HediffCompProperties()}];h.Severity=hp;p.health.hediffSet.hediffs.Add(h);return h;}
        internal CallbackComp Callback(Hediff_Injury h)=>(CallbackComp)h.comps[0];
        internal void Block(IntVec3 c)=>NativeCost(c,10000);
        internal void Unblock(IntVec3 c)=>NativeCost(c,0);
        void NativeCost(IntVec3 c,int cost){var a=typeof(PathGrid).GetField("pathGrid",F)!.GetValue(grid)!;a.GetType().GetProperty("Item")!.SetValue(a,cost,[Map.cellIndices.CellToIndex(c)]);}
        internal void Fog(IntVec3 c,bool fog){var a=typeof(FogGrid).GetField("fogGrid",F)!.GetValue(Map.fogGrid)!;a.GetType().GetMethod("Set",[typeof(int),typeof(bool)])!.Invoke(a,[Map.cellIndices.CellToIndex(c),fog]);}
        internal void Wall(){var d=Blank<ThingDef>();d.defName="CircleWall";d.size=new(1,1);d.fillPercent=1;d.blockLight=true;d.category=ThingCategory.Building;for(int z=0;z<100;z++){var wall=new Building{def=d};Set(wall,"positionInt",new IntVec3(15,0,z));Set(wall,"mapIndexOrState",(sbyte)0);Map.edificeGrid.Register(wall);}}
        internal void Hostile(bool yes){Set(Patient,"factionInt",yes?other:faction);Set(faction,"relations",new List<FactionRelation>{new(){other=other,kind=yes?FactionRelationKind.Hostile:FactionRelationKind.Ally}});Set(other,"relations",new List<FactionRelation>{new(){other=faction,kind=yes?FactionRelationKind.Hostile:FactionRelationKind.Ally}});}
        void Patch(MethodBase m,string name,bool post=false){var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgePriestHealingCircleTests).GetMethod(name,F)!)!;ht.GetMethod("Patch")!.Invoke(harmony,[m,post?null:hm,post?hm:null,null,null]);}
        public void Dispose(){grid.Dispose();active=null;ht.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);Current.Game=previous;}
    }
    public sealed class Envelope:IExposable
    {readonly object value;public Envelope(object v){value=v;}public void ExposeData()=>((IExposable)value).ExposeData();}
    static string Save(RuntimeFixture f,World w,object c){string path=Path.Combine(f.WorkingDirectory,"circle-save.xml");var e=new Envelope(c);try{Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref e,"data",c);foreach(var x in w.Pawns.Cast<ILoadReferenceable>().Append(w.Map))Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(x,x.GetUniqueLoadID());Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}return File.ReadAllText(path);}
    static object Load(RuntimeFixture f,World w,string xml){string path=Path.Combine(f.WorkingDirectory,"circle-load.xml");File.WriteAllText(path,xml);var c=Activator.CreateInstance(T("PriestHealingCircle"),true)!;Envelope? e=null;try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref e,"data",c);var dir=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;foreach(var x in w.Pawns.Cast<ILoadReferenceable>().Append(w.Map))dir.GetType().GetMethod("RegisterLoaded")!.Invoke(dir,[x]);Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}return c;}
}

