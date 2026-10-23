using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI;
namespace RWoM.RegressionTests;

internal static class ReforgeFireMageAssessmentTests
{
    const BindingFlags F=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Type T(string name)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+name),name);
    static object? Static(string type,string method,params object?[] args)=>Check.NotNull(T(type).GetMethod(method,F),method).Invoke(null,args);
    static object? Call(object o,string method,params object?[] args)=>Check.NotNull(o.GetType().GetMethod(method,F),method).Invoke(o,args);
    static object Get(object o,string name)=>Check.NotNull(o.GetType().GetProperty(name,F),name).GetValue(o)!;
    static void Set(object o,string name,object v)=>FleshStatTests.Set(o,name,v);
    static X Blank<X>()=>(X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    sealed class InventoryScope:IDisposable
    {
        readonly ThingDef silver=ThingDefOf.Silver;
        readonly StatDef market=StatDefOf.MarketValue;
        readonly object? root=typeof(Current).GetField("rootInt",F)!.GetValue(null);
        readonly ThingDef[] defs=DefDatabase<ThingDef>.AllDefsListForReading.ToArray();
        int nextId=10000;
        internal readonly ReforgeFireboltTests.World W;
        internal Pawn Pawn=>W.Caster;
        internal readonly object State;
        internal InventoryScope(ReforgeFireboltTests.World w,int kind,object? existing=null)
        {
            W=w;w.W.Map.uniqueID=11;Set(Current.Game,"uniqueIDsManager",new UniqueIDsManager());Current.Game.Scenario=new Scenario();
            w.W.Map.reservationManager=new ReservationManager(w.W.Map);w.W.Map.physicalInteractionReservationManager=new PhysicalInteractionReservationManager();
            w.W.Map.pawnDestinationReservationManager=new PawnDestinationReservationManager();w.W.Map.enrouteManager=new EnrouteManager(w.W.Map);w.W.Map.attackTargetReservationManager=new AttackTargetReservationManager(w.W.Map);
            w.W.Map.lordManager=Blank<Verse.AI.Group.LordManager>();w.W.Map.lordManager.lords=[];
            w.W.Map.designationManager=Blank<DesignationManager>();Set(w.W.Map.designationManager,"thingDesignations",new Dictionary<Thing,List<Designation>>());
            if(existing==null){
                StatDefOf.MarketValue=FleshStatTests.Stat("AssessmentMarket",1);
                var def=Blank<ThingDef>();def.defName="Silver";def.thingClass=typeof(Thing);def.category=ThingCategory.Item;def.stackLimit=500;def.destroyable=true;def.size=new(1,1);def.comps=[];
                DefDatabase<ThingDef>.Clear();foreach(var d in defs.Where(d=>d.defName!="Silver"))DefDatabase<ThingDef>.Add(d);DefDatabase<ThingDef>.Add(def);ThingDefOf.Silver=def;
            }
            var rootPlay=Blank<Root_Play>();var ui=Blank<UIRoot_Play>();var mapUi=Blank<MapInterface>();var selector=Blank<Selector>();
            rootPlay.uiRoot=ui;ui.mapUI=mapUi;mapUi.selector=selector;Set(selector,"selected",new List<object>());typeof(Current).GetField("rootInt",F)!.SetValue(null,rootPlay);
            RuntimeHelpers.RunClassConstructor(typeof(Pawn_InventoryTracker).TypeHandle);
            var diagnostics=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
            const string texture="Tried to get a resource \"UI/Commands/TakeDrug\" from a different thread. All resources must be loaded in the main thread.";
            if(diagnostics.Contains(texture)){Check.Equal(1,diagnostics.Count(d=>d==texture),"one headless inventory texture initialization");diagnostics.Remove(texture);Console.WriteLine("HEADLESS SETUP: inventory drug command texture unavailable; real inventory ownership/payment retained.");}
            Pawn.inventory=Blank<Pawn_InventoryTracker>();Pawn.inventory.pawn=Pawn;Pawn.inventory.innerContainer=new ThingOwner<Thing>(Pawn.inventory,false);
            Set(Pawn.inventory,"itemsNotForSale",new List<Thing>());Set(Pawn.inventory,"unpackedCaravanItems",new List<Thing>());
            Pawn.carryTracker=new Pawn_CarryTracker(Pawn);
            State=existing??Static("FireMageAssessmentState","Create",Pawn,w.Archive)!;if(existing==null)Call(w.Archive,"AttachAssessment",State);
            Check.Equal(true,(bool)Call(State,"Start",kind,Pawn.Map,Pawn.Position)!,"one real attempt");
        }
        internal Thing Coins(int count,bool carried=false)
        {
            var thing=new Thing {def=ThingDefOf.Silver,thingIDNumber=nextId++,stackCount=count};
            Check.Equal(true,(carried?Pawn.carryTracker.innerContainer:Pawn.inventory.innerContainer).TryAdd(thing,false),"real native holder owns inputs");return thing;
        }
        internal bool Pay()=> (bool)Call(State,"Commit",Pawn)!;
        internal int Claim()=> (int)Call(State,"ClaimInventory",Pawn)!;
        public void Dispose()
        {
            ThingDefOf.Silver=silver;StatDefOf.MarketValue=market;DefDatabase<ThingDef>.Clear();foreach(var d in defs)DefDatabase<ThingDef>.Add(d);
            typeof(Current).GetField("rootInt",F)!.SetValue(null,root);
        }
    }
    static object Reload(RuntimeFixture f,InventoryScope scope,object state,Action<XmlDocument>? edit=null)
    {
        string path=Path.Combine(f.WorkingDirectory,"assessment-state.xml");
        IExposable? value=(IExposable)state;
        try{Scribe.saver.InitSaving(path,"state");Scribe_Deep.Look(ref value,"data");Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(scope.Pawn.Map,"map");foreach(var t in scope.Pawn.inventory.innerContainer)Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(t,"inventory");Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}
        if(edit!=null){var xml=new XmlDocument();xml.Load(path);edit(xml);xml.Save(path);}
        value=null;
        try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref value,"data");var directory=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;foreach(var o in new ILoadReferenceable[]{scope.Pawn.Map}.Concat(scope.Pawn.inventory.innerContainer))directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory,[o]);Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}
        return value!;
    }
    sealed class PersonalWorkScope:IDisposable
    {
        readonly JobDef[] defs=DefDatabase<JobDef>.AllDefsListForReading.ToArray();
        readonly PathGrid grid;
        readonly InventoryScope inventory;
        readonly ReforgeInnerFireSourceTests.World source;
        internal object State=>inventory.State;
        internal Pawn Pawn=>source.Pawn;
        internal JobDriver Driver {get;private set;}=null!;
        internal Toil Work {get;private set;}=null!;
        internal const int Base=44*60000;
        internal PersonalWorkScope(RuntimeFixture f,ReforgeInnerFireSourceTests.World value,int kind=1)
        {
            source=value;Set(Find.TickManager,"ticksGameInt",Base);inventory=new InventoryScope(source.W.W,kind);
            var target=source.W.Target;target.Map.thingGrid.Deregister(target);Set(target,"positionInt",new IntVec3(35,0,35));target.Map.thingGrid.Register(target);
            Find.FactionManager.AllFactionsListForReading.Add(Pawn.Faction);Set(Find.FactionManager,"ofPlayer",Pawn.Faction);
            grid=new PathGrid(Pawn.Map,new PathGridDef());var pathing=Blank<Pathing>();Set(pathing,"map",Pawn.Map);Set(pathing,"normal",new PathingContext(Pawn.Map,grid));Set(pathing,"fenceBlocked",new PathingContext(Pawn.Map,grid));Pawn.Map.pathing=pathing;
            var xml=new XmlDocument();xml.Load(Path.Combine(f.Repository,"v1.7/Defs/JobDefs/TM_ReforgeFireMageAssessment.xml"));DefDatabase<JobDef>.Add(DirectXmlToObject.ObjectFromXml<JobDef>(xml.SelectSingleNode("Defs/JobDef")!,false));
            Check.Equal(true,(bool)Static("FireMageAssessment","Bind",Pawn,State,source.W.W.Registry,"Reforge",source.W.W.Selectors)!,"current exact archive/state authority");
            inventory.Coins(kind==1?300:kind==2?500:500);if(kind==3)inventory.Coins(300);inventory.Claim();Check.Equal(true,inventory.Pay(),"actual full native payment before learner work");
            NewDriver();
        }
        internal void NewDriver()
        {
            var job=new Job {def=DefDatabase<JobDef>.GetNamed("TM_ReforgeFireMageAssessment"),targetA=(IntVec3)Get(State,"Cell")};
            Driver=(JobDriver)Activator.CreateInstance(T("JobDriver_FireMageAssessment"))!;Driver.pawn=Pawn;Driver.job=job;
            Call(Driver,"Bind",Get(State,"Sequence"));Set(Pawn.jobs,"curJob",job);Set(Pawn.jobs,"curDriver",Driver);
            var toils=((IEnumerable<Toil>)Driver.GetType().GetMethod("MakeNewToils",F)!.Invoke(Driver,null)!).ToList();
            foreach(var t in toils)t.actor=Pawn;Set(Driver,"toils",toils);Set(Driver,"curToilIndex",7);Work=toils[7];Work.initAction();
        }
        internal void Tick(int now,int delta){Set(Find.TickManager,"ticksGameInt",now);Work.tickIntervalAction(delta);}
        internal object ReloadState(RuntimeFixture f)=>Reload(f,inventory,State);
        internal object LoseSavedWorkMap(RuntimeFixture f,Action<XmlDocument>? edit=null)=>ReloadCareerWithoutMap(f,inventory,edit);
        public void Dispose(){Static("FireMageAssessment","Unbind",Pawn);grid.Dispose();inventory.Dispose();DefDatabase<JobDef>.Clear();foreach(var d in defs)DefDatabase<JobDef>.Add(d);}
    }
    static void AuraRun(RuntimeFixture f,Action<ReforgeInnerFireSourceTests.World> body)=>typeof(ReforgeInnerFireAuraTests).GetMethod("Run",F)!.Invoke(null,[f,body]);
    static Pawn Ally(ReforgeInnerFireSourceTests.World source,int id,int x,int z=5)=>(Pawn)typeof(ReforgeInnerFireAuraTests).GetMethod("Ally",F)!.Invoke(null,[source,id,x,z])!;
    static void AuraTick(ReforgeInnerFireSourceTests.World source,int now)=>typeof(ReforgeInnerFireAuraTests).GetMethod("Tick",F)!.Invoke(null,[source,now]);
    static void Activate(ReforgeInnerFireSourceTests.World source,int now,long generation=1)
    {
        Set(Find.TickManager,"ticksGameInt",now);bool began=source.Begin(generation);
        if(!began)Console.WriteLine($"ASSESSMENT AURA BEGIN supported={Static("InnerFireSourceCast","Supported",source.Pawn)};preparing={Static("InnerFireSourceCast","Preparing",source.Pawn)};archiveValid={Get(source.Archive,"IsValid")};phase={(source.State==null?"none":Get(source.State,"Phase"))};job={source.Pawn.CurJob?.def?.defName};moving={source.Pawn.pather.Moving}");
        Check.Equal(true,began,"real paid aura begins in this paid attempt");
        foreach(var t in (List<Toil>)typeof(JobDriver).GetField("toils",F)!.GetValue(source.Driver)!){t.preTickActions?.Clear();t.preTickIntervalActions?.Clear();}
        for(int n=1;n<=300;n++)source.Tick(now+n);Check.Equal(true,source.Installed,"actual native source activation finalized");AuraTick(source,now+300);
    }
    static long Xp(ReforgeFireboltTests.World w)=>(long)Get(Call(w.Ledger,"GetFamily","InnerFire")!,"LifetimeUnits");
    static bool HasTrial(ReforgeFireboltTests.World w,string trial)=>((IEnumerable<string>)Get(Get(Call(w.Ledger,"GetFamily","InnerFire")!,"Build"),"TrialReceipts")).Contains(trial);
    static string Firebreak(ReforgeInnerFireSourceTests.World source,long sequence,params IntVec3[] cells)=>Static("PaidFirebreakCast","TryExecute",source.Pawn,sequence,cells,source.W.W.Registry,"Reforge",source.W.W.Selectors)!.ToString()!;
    static IDisposable NativeResearch(Pawn p)=> (IDisposable)Activator.CreateInstance(typeof(ReforgeResearchContributionTests).GetNestedType("NativeScope",F)!,F,null,[p],null)!;
    static void ResearchTick(IDisposable native,int now,int delta)=>Call(native,"Tick",now,delta);
    static object ArchiveReload(RuntimeFixture f,InventoryScope scope,object archive,Action<XmlDocument>? edit=null)
    {
        string path=Path.Combine(f.WorkingDirectory,"assessment-archive.xml");
        try{Scribe.saver.InitSaving(path,"archive");((IExposable)archive).ExposeData();Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(scope.Pawn.Map,"map");foreach(var t in scope.Pawn.inventory.innerContainer)Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(t,"inventory");Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}
        if(edit!=null){var xml=new XmlDocument();xml.Load(path);edit(xml);xml.Save(path);}
        var loaded=Activator.CreateInstance(T("PawnCareerArchive"),true)!;
        try{Scribe.loader.InitLoading(path);((IExposable)loaded).ExposeData();var directory=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;foreach(var o in new ILoadReferenceable[]{scope.Pawn.Map}.Concat(scope.Pawn.inventory.innerContainer))directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory,[o]);Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}
        return loaded;
    }
    public sealed class CareerEnvelope:IExposable
    {
        readonly Pawn pawn;
        public CareerEnvelope(Pawn p){pawn=p;}
        public void ExposeData()=>Static("PawnCareerRepository","Expose",pawn);
    }
    static object ReloadCareerWithoutMap(RuntimeFixture f,InventoryScope scope,Action<XmlDocument>? edit)
    {
        string path=Path.Combine(f.WorkingDirectory,"review-lost-map.xml");var original=scope.Pawn.Map;
        CareerEnvelope? envelope=new(scope.Pawn);
        try{Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref envelope,"data",scope.Pawn);Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(original,"originalMap");foreach(var t in scope.Pawn.inventory.innerContainer)Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(t,"inventory");Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}
        if(edit!=null){var xml=new XmlDocument();xml.Load(path);edit(xml);xml.Save(path);}
        var destination=Blank<Map>();destination.uniqueID=22;destination.info=new MapInfo {Size=new(40,1,40)};destination.cellIndices=new CellIndices(destination);destination.thingGrid=new ThingGrid(destination);destination.edificeGrid=new EdificeGrid(destination);destination.mapPawns=new MapPawns(destination);
        Set(Current.Game,"maps",new List<Map>{destination});Set(scope.Pawn,"mapIndexOrState",(sbyte)0);destination.thingGrid.Register(scope.Pawn);((IList<Pawn>)destination.mapPawns.AllPawnsSpawned).Add(scope.Pawn);
        envelope=null;
        try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref envelope,"data",scope.Pawn);var directory=typeof(CrossRefHandler).GetField("loadedObjectDirectory",F)!.GetValue(Scribe.loader.crossRefs)!;foreach(var v in new ILoadReferenceable[]{scope.Pawn,destination}.Concat(scope.Pawn.inventory.innerContainer))directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory,[v]);Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}
        var diagnostics=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
        Check.Equal(1,diagnostics.Count,"one real unresolved historical map reference");Check.Equal(true,diagnostics[0].StartsWith("Could not resolve reference to object with loadID "+original.GetUniqueLoadID()+" of type Verse.Map."),"only native unresolved-map diagnostic");diagnostics.Clear();
        return Static("PawnCareerRepository","TryGet",scope.Pawn)!;
    }
    static Action<Thing>? DuringCoinDestroy;
    static void CoinDestroying(Thing __instance){if(__instance.def==ThingDefOf.Silver)DuringCoinDestroy?.Invoke(__instance);}
    sealed class DeathBoundaryScope:IDisposable
    {
        readonly FleshStatTests.ProductionPatches production=new();
        readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony;readonly string id="assessment.review.death."+Guid.NewGuid();
        internal DeathBoundaryScope()
        {
            foreach(string name in new[]{"FireMageAssessmentKilledPatch","FireMageAssessmentDeadPatch"})if(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+name) is {} patch && !ReforgePatientLifeWitnessTests.HasInstalledLifecycleHook(patch))production.Add(patch);
            harmony=Activator.CreateInstance(ht,id)!;var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeFireMageAssessmentTests).GetMethod(nameof(CoinDestroying),F)!)!;
            ht.GetMethod("Patch")!.Invoke(harmony,[typeof(Thing).GetMethod("Destroy")!,hm,null,null,null]);
        }
        internal static void NativeDead(Pawn p)=>typeof(Pawn_HealthTracker).GetMethod("SetDead")!.Invoke(p.health,null);
        public void Dispose(){DuringCoinDestroy=null;production.Dispose();ht.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);}
    }
    sealed class NativeKillBoundaryStop:Exception { }
    static Pawn? KillingPawn;static int NativeKillConfirmed;
    static bool QuietKillSideEffects(Pawn __instance)=>__instance!=KillingPawn;
    static bool QuietKillNotification(ref bool __result){__result=false;return false;}
    static void StopAfterNativeDeath(Pawn __0)
    {if(__0==KillingPawn && __0.Dead){NativeKillConfirmed++;throw new NativeKillBoundaryStop();}}
    sealed class KillSideEffectsScope:IDisposable
    {
        readonly Type ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;readonly object harmony;readonly string id="assessment.native.kill."+Guid.NewGuid();
        internal KillSideEffectsScope(Pawn pawn)
        {
            KillingPawn=pawn;NativeKillConfirmed=0;Find.World.worldPawns=new RimWorld.Planet.WorldPawns();
            RuntimeHelpers.RunClassConstructor(typeof(DesignationDefOf).TypeHandle);var diagnostics=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
            if(diagnostics.Count>0)RuntimeLog.AcceptHeadlessDefOfInitialization("DesignationDefOf");
            harmony=Activator.CreateInstance(ht,id)!;
            foreach(string method in new[]{"DoKillSideEffects","PreDeathPawnModifications","DropBeforeDying"})Patch(typeof(Pawn).GetMethod(method,F)!,nameof(QuietKillSideEffects));
            Patch(typeof(PawnUtility).GetMethod("ShouldSendNotificationAbout",F)!,nameof(QuietKillNotification));
            Patch(typeof(MeditationFocusTypeAvailabilityCache).GetMethod("Notify_PawnDiedOrDestroyed",F)!,nameof(StopAfterNativeDeath));
        }
        void Patch(MethodBase target,string method){var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeFireMageAssessmentTests).GetMethod(method,F)!)!;ht.GetMethod("Patch")!.Invoke(harmony,[target,hm,null,null,null]);}
        public void Dispose(){KillingPawn=null;ht.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);}
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeFireMageAssessment.Review.ActualKillColdCallerFailsAttempt",f=>ReforgeInnerFireSourceTests.Run(f,source=>{
            // The actual Kill body and native SetDead run; stop only before unavailable world/corpse/renderer cleanup.
            using var sideEffects=new KillSideEffectsScope(source.Pawn);using var death=new DeathBoundaryScope();using var s=new PersonalWorkScope(f,source,2);
            s.Tick(PersonalWorkScope.Base+99,100);long before=Xp(source.W.W);source.Pawn.Kill(null);
            var diagnostics=(List<string>)typeof(RuntimeLog).GetField("Problems",F)!.GetValue(null)!;
            Check.Equal(1,diagnostics.Count,"only controlled post-death headless cleanup boundary");Check.Equal(true,diagnostics[0].StartsWith("Error while killing ") && diagnostics[0].Contains("during phase 5") && diagnostics[0].Contains(nameof(NativeKillBoundaryStop)),"actual Kill reached native death before controlled cleanup stop");diagnostics.Clear();
            Check.Equal(1,NativeKillConfirmed,"original native Kill passed actual SetDead");Check.Equal(true,source.Pawn.Dead,"native Kill confirmed dead postcondition");Check.Equal("Failed",Get(s.State,"Phase").ToString(),"cold native caller fails attempt independently of callee inlining/owner query");
            if(T("FireMageAssessment").GetMethod("Died",F) is {} observed){observed.Invoke(null,[source.Pawn]);observed.Invoke(null,[source.Pawn]);}
            Check.Equal("Failed",Get(s.State,"Phase").ToString(),"repeated actual-death notifications remain terminal");Check.Equal(true,(bool)Get(source.Archive,"IsValid"),"native death preserves earned archive");Check.Equal(before,Xp(source.W.W),"native death never erases earned XP");
        }));
        yield return new("ReforgeFireMageAssessment.Review.TerminalSafeRoutesSurviveLostMap",f=>ReforgeInnerFireSourceTests.Run(f,source=>{
            Call(source.W.W.Ledger,"PurchaseRank","InnerFire","ActiveA",false);using var s=new PersonalWorkScope(f,source,2);var ally=Ally(source,3,7);int start=PersonalWorkScope.Base;long before=Xp(source.W.W);
            s.Tick(start+34999,35000);Set(Find.TickManager,"ticksGameInt",start+35000);Check.Equal("Success",Firebreak(source,1,new(5,0,5),new(6,0,5),new(7,0,5)),"actual first paid route");
            Set(ally,"positionInt",new IntVec3(7,0,6));Set(Find.TickManager,"ticksGameInt",start+36800);source.Mana.CurLevel=1;Check.Equal("Success",Firebreak(source,2,new(5,0,6),new(6,0,6),new(7,0,6)),"actual second paid route");
            Check.Equal("Succeeded",Get(s.State,"Phase").ToString(),"completed historical safe-routes attempt");var archive=s.LoseSavedWorkMap(f);var loaded=Get(archive,"Assessment");
            Check.Equal(true,(bool)Get(archive,"IsValid"),"unresolved historical work map must preserve earned career");Check.Equal("Succeeded",Get(loaded,"Phase").ToString(),"historical terminal success remains valid");Check.Equal(2,(int)Get(loaded,"Routes"),"canonical first-route evidence survives map removal");
            Check.Equal(before,(long)Get(Call(Get(archive,"Ledger"),"GetFamily","InnerFire")!,"LifetimeUnits"),"unrelated earned XP preserved");Check.Equal(true,(bool)Static("FireMageAssessment","Bind",source.Pawn,loaded,source.W.W.Registry,"Reforge",source.W.W.Selectors)!,"exact loaded native assessment rebind survives historical map loss");
        }));
        yield return new("ReforgeFireMageAssessment.Review.ActivePaidLostMapFailsOnlyAttempt",f=>ReforgeInnerFireSourceTests.Run(f,source=>{
            using var s=new PersonalWorkScope(f,source,2);s.Tick(PersonalWorkScope.Base+99,100);long before=Xp(source.W.W);var archive=s.LoseSavedWorkMap(f);var loaded=Get(archive,"Assessment");
            Check.Equal("Failed",Get(loaded,"Phase").ToString(),"active paid unresolved work map terminally fails rather than invalidating career");Check.Equal(true,(bool)Get(archive,"IsValid"),"lost target preserves career authority");Check.Equal(before,(long)Get(Call(Get(archive,"Ledger"),"GetFamily","InnerFire")!,"LifetimeUnits"),"earned ledger untouched");
            Check.Equal(false,(bool)Call(loaded,"Complete",Get(archive,"Ledger"))!,"lost work target cannot manufacture a completion receipt");Check.Equal(true,(bool)Static("FireMageAssessment","Bind",source.Pawn,loaded,source.W.W.Registry,"Reforge",source.W.W.Selectors)!,"failed historical attempt still rebinds earned career");
            Check.Equal(false,(bool)Static("FireMageAssessment","Resume",source.Pawn)!,"failed attempt cannot resume paid work");Check.Equal(0,source.Pawn.inventory.innerContainer.Count,"map loss creates no Silver refund");
        }));
        foreach(string malformed in new[]{"referenceIdentity","routeEvidence"})yield return new("ReforgeFireMageAssessment.Review.LostMapStillRejectsMalformed."+malformed,f=>ReforgeInnerFireSourceTests.Run(f,source=>{
            Call(source.W.W.Ledger,"PurchaseRank","InnerFire","ActiveA",false);using var s=new PersonalWorkScope(f,source,2);Ally(source,3,7);Check.Equal("Success",Firebreak(source,1,new(5,0,5),new(6,0,5),new(7,0,5)),"real first route evidence before malformed-reader control");
            var archive=s.LoseSavedWorkMap(f,x=>{if(malformed=="referenceIdentity")x.SelectSingleNode("//assessment/mapId")!.InnerText="foreign-work-map";else x.SelectSingleNode("//assessment/firstRoute/li")!.InnerText="05:5";});
            Check.Equal(false,(bool)Get(archive,"IsValid"),"missing live map must not repair malformed saved identity/evidence");Check.Equal(false,(bool)Call(Get(archive,"Assessment"),"Complete",Get(archive,"Ledger"))!,"malformed history cannot issue a trial");
        }));
        yield return new("ReforgeFireMageAssessment.Review.NativeConfirmedDeathFailsPaidAttempt",f=>ReforgeInnerFireSourceTests.Run(f,source=>{
            using var death=new DeathBoundaryScope();using var s=new PersonalWorkScope(f,source,2);s.Tick(PersonalWorkScope.Base+99,100);long before=Xp(source.W.W);
            source.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);Check.Equal("Paid",Get(s.State,"Phase").ToString(),"ordinary native job interruption remains a pause");
            DeathBoundaryScope.NativeDead(source.Pawn);Check.Equal(true,source.Pawn.Dead,"actual native health death transition");Check.Equal("Failed",Get(s.State,"Phase").ToString(),"confirmed death fails paid assessment without an ownership query");
            Check.Equal(true,(bool)Get(source.Archive,"IsValid"),"death does not corrupt earned career");Check.Equal(before,Xp(source.W.W),"death does not rewrite earned XP");
            Set(source.Pawn.health,"healthState",PawnHealthState.Mobile);Check.Equal(false,(bool)Static("FireMageAssessment","Resume",source.Pawn)!,"resurrection cannot resume the dead attempt");
        }));
        yield return new("ReforgeFireMageAssessment.Review.NativeDeathDuringCommitReleasesUntouchedClaims",f=>ReforgeFireboltTests.Run(w=>{
            using var death=new DeathBoundaryScope();using var s=new InventoryScope(w,3);var first=s.Coins(500);var untouched=s.Coins(300);s.Claim();long before=Xp(w);int callbacks=0;
            DuringCoinDestroy=coin=>{if(coin==first){callbacks++;DeathBoundaryScope.NativeDead(s.Pawn);}};
            Check.Equal(false,s.Pay(),"native callback death cannot let in-flight commit revive the attempt");Check.Equal(true,s.Pawn.Dead,"real native SetDead ran inside actual Silver.Destroy");Check.Equal("Failed",Get(s.State,"Phase").ToString(),"busy native commitment remains terminally failed");
            Check.Equal(true,first.Destroyed,"already committed actual input is not refunded");Check.Equal(false,untouched.Destroyed,"untouched actual native input remains the same item");Check.Equal(300,untouched.stackCount,"no spawned refund or extra debit");Check.Equal(0,(int)Get(s.State,"Collected"),"obsolete failed payment claims released");Check.Equal(1,callbacks,"one actual native coin callback");Check.Equal(before,Xp(w),"no XP or assessment receipt from interrupted commitment");
            DuringCoinDestroy=null;Set(s.Pawn.health,"healthState",PawnHealthState.Mobile);Check.Equal(true,(bool)Call(s.State,"Start",3,s.Pawn.Map,s.Pawn.Position)!,"new attempt after resurrection is not stranded by old input claims");s.Claim();Check.Equal(false,s.Pay(),"remaining300 cannot replace full new800 payment");s.Coins(500);s.Claim();Check.Equal(true,s.Pay(),"fresh complete800 actual bundle required");Check.Equal(0,(int)Get(s.State,"Worked"),"new attempt cannot reuse failed work/rubric");
        }));
        yield return new("ReforgeFireMageAssessment.NativePaymentAndLearnerJobBoundary",f=>{
            Check.Equal(typeof(JobDriver),T("JobDriver_FireMageAssessment").BaseType,"one native learner job");
            var state=T("FireMageAssessmentState");
            Check.Equal(true,typeof(IExposable).IsAssignableFrom(state),"attempt stored in actual archive");
            Check.Equal(false,typeof(IThingHolder).IsAssignableFrom(state),"attempt records references while native pawn inventory owns collected inputs");
            var path=Path.Combine(f.Repository,"v1.7/Defs/JobDefs/TM_ReforgeFireMageAssessment.xml");
            Check.Equal(true,File.Exists(path),"one registered native assessment job");
            var xml=new XmlDocument();xml.Load(path);
            var job=DirectXmlToObject.ObjectFromXml<JobDef>(xml.SelectSingleNode("Defs/JobDef")!,false);
            Check.Same(T("JobDriver_FireMageAssessment"),job.driverClass,"real driver resolves");
        });
        yield return new("ReforgeFireMageAssessment.ThreeAuthoredDescriptors",f=>{
            foreach(var row in new[]{(1,300,25000),(2,500,35000),(3,800,50000)}){
                var d=Static("FireMageAssessmentDescriptor","For",row.Item1)!;
                Check.Equal(row.Item2,(int)d.GetType().GetProperty("Silver",F)!.GetValue(d)!,"actual authored silver bundle");
                Check.Equal(row.Item3,(int)d.GetType().GetProperty("Work",F)!.GetValue(d)!,"actual learner work requirement");
                Check.Equal(false,string.IsNullOrWhiteSpace((string)d.GetType().GetProperty("PracticalSteps",F)!.GetValue(d)!),"rubric published before payment");
            }
            Check.Equal(null,Static("FireMageAssessmentDescriptor","For",0),"unknown descriptor cannot start");
        });
        yield return new("ReforgeFireMageAssessment.NativePartialDeliveryFullPaymentAndReplay",f=>ReforgeFireboltTests.Run(w=>{
            using var s=new InventoryScope(w,3);var first=s.Coins(500,true);
            Check.Equal(500,(int)Call(s.State,"Deliver",s.Pawn)!,"actual carried stack transfers into native learner inventory");
            Check.Same(s.Pawn.inventory.innerContainer,first.holdingOwner,"unpaid Silver remains actual pawn child holder");
            Check.Equal(500,(int)Get(s.State,"Collected"),"partial bundle tracked by actual item reference");Check.Equal(false,s.Pay(),"partial payment cannot activate assessment");
            Check.Equal(false,first.Destroyed,"partial coins not consumed");Check.Equal(0,(int)Get(s.State,"Worked"),"partial collection does not perform work");
            var second=s.Coins(300,true);Check.Equal(300,(int)Call(s.State,"Deliver",s.Pawn)!,"second real stack completes 800 bundle larger than native stack limit");
            Check.Equal(true,s.Pay(),"full actual bundle commits");Check.Equal(true,first.Destroyed && second.Destroyed,"native Destroy consumes both assigned stacks");
            Check.Equal(0,s.Pawn.inventory.innerContainer.Count,"no hidden goods or separate currency balance");Check.Equal(true,(bool)Get(s.State,"Paid"),"paid state latched before repeat callbacks");
            Check.Equal(false,s.Pay(),"payment cannot repeat");Check.Equal(0,(int)Get(s.State,"Collected"),"consumed inputs cannot be re-used");
        }));
        yield return new("ReforgeFireMageAssessment.ExactAssignedSilverAndUnpaidAbandon",f=>ReforgeFireboltTests.Run(w=>{
            using var s=new InventoryScope(w,1);var coins=s.Coins(500);Check.Equal(300,s.Claim(),"only authored300 assigned from actual inventory500");
            Check.Equal(true,s.Pay(),"actual assigned subset pays");Check.Equal(200,coins.stackCount,"unassigned200 remain actual native inventory");Check.Same(s.Pawn.inventory.innerContainer,coins.holdingOwner,"remaining goods retain holder");
            Call(s.State,"Abandon",s.Pawn);Check.Equal(200,coins.stackCount,"paid abandonment creates no refund");
            Check.Equal(true,(bool)Call(s.State,"Start",1,s.Pawn.Map,s.Pawn.Position)!,"explicit new attempt after abandonment");Check.Equal(200,s.Claim(),"fresh attempt needs full new bundle");
            Call(s.State,"Abandon",s.Pawn);Check.Equal(0,(int)Get(s.State,"Collected"),"unpaid abandon releases only claims");Check.Equal(200,coins.stackCount,"same actual coins never disappeared");
        }));
        yield return new("ReforgeFireMageAssessment.DroppedInputAndWrongCellCannotPay",f=>ReforgeFireboltTests.Run(w=>{
            using var s=new InventoryScope(w,1);var coins=s.Coins(300);Set(s.Pawn,"positionInt",s.Pawn.Position+IntVec3.North);
            Check.Equal(0,s.Claim(),"payment cannot claim remote inventory work");Set(s.Pawn,"positionInt",(IntVec3)Get(s.State,"Cell"));Check.Equal(300,s.Claim(),"at actual work cell");
            s.Pawn.inventory.innerContainer.Remove(coins);Check.Equal(false,s.Pay(),"lost actual input invalidates claimed payment");Check.Equal(false,coins.Destroyed,"no destruction of dropped goods");
            s.Pawn.inventory.innerContainer.TryAdd(coins,false);Check.Equal(true,s.Pay(),"same real returned coins may complete unpaid attempt once");
        }));
        yield return new("ReforgeFireMageAssessment.SaveRetainsNativeClaimsAndObservedWork",f=>ReforgeFireboltTests.Run(w=>{
            using var s=new InventoryScope(w,1);var coins=s.Coins(300);s.Claim();var loaded=Reload(f,s,s.State);
            Check.Equal(true,(bool)Get(loaded,"Valid"),"unpaid save resolves real native inventory references");Check.Equal(300,(int)Get(loaded,"Collected"),"same actual inventory inputs after reload");
            Check.Equal(true,(bool)Call(loaded,"Claim",s.Pawn,w.Archive)!,"rebind exact loaded claim");
            Check.Equal(true,(bool)Call(loaded,"Commit",s.Pawn)!,"full actual saved input pays once");
            Check.Equal(true,coins.Destroyed,"loaded claims use native Silver rather than duplicated inventory");
            Check.Equal(100L,(long)Call(loaded,"ObserveWork",100,200)!,"observed personal work accepted");loaded=Reload(f,s,loaded);Check.Equal("Paid",Get(loaded,"Phase").ToString(),"payment latch persists after interruption/save");
            Check.Equal(0L,(long)Call(loaded,"ObserveWork",100,200)!,"save does not reopen work intervals");Check.Equal(50L,(long)Call(loaded,"ObserveWork",150,250)!,"only new observed part counts");
            Check.Equal(150,(int)Get(loaded,"Worked"),"interruption keeps work total");Check.Equal(false,(bool)Call(loaded,"Commit",s.Pawn)!,"resume never pays again");
        }));
        yield return new("ReforgeFireMageAssessment.RepricedSilverFailsClosed",f=>ReforgeFireboltTests.Run(w=>{
            using var s=new InventoryScope(w,1);var coins=s.Coins(300);s.Claim();StatDefOf.MarketValue.defaultBaseValue=2;
            Check.Equal(false,(bool)T("FireMageAssessmentDescriptor").GetProperty("SilverAvailable",F)!.GetValue(null)!,"altered native base market value cannot reprice authored bundle");
            Check.Equal(false,s.Pay(),"changed value prevents payment");Check.Equal(300,coins.stackCount,"rejected bundle remains actual goods");
        }));
        yield return new("ReforgeFireMageAssessment.NativeLearnerToilOnlyAndInterruptedResume",f=>ReforgeInnerFireSourceTests.Run(f,source=>{
            using var s=new PersonalWorkScope(f,source);const int start=PersonalWorkScope.Base;
            s.Tick(start+99,100);Check.Equal(100,(int)Get(s.State,"Worked"),"actual authenticated native learner work toil");
            s.Tick(start+99,100);Check.Equal(100,(int)Get(s.State,"Worked"),"same callback replay adds no work");
            Set(s.Driver,"curToilIndex",6);s.Tick(start+199,100);Check.Equal(100,(int)Get(s.State,"Worked"),"native walking toil cannot count as personal work");Set(s.Driver,"curToilIndex",7);
            Set(s.Pawn.pather,"moving",true);s.Tick(start+299,100);Check.Equal(100,(int)Get(s.State,"Worked"),"actual moving learner gains no work");Set(s.Pawn.pather,"moving",false);
            var own=s.Driver;var other=new JobDriver_Research {pawn=s.Pawn,job=new Job()};Set(s.Pawn.jobs,"curDriver",other);s.Tick(start+399,100);Check.Equal(100,(int)Get(s.State,"Worked"),"another native current driver cannot impersonate work");Set(s.Pawn.jobs,"curDriver",own);
            Set(Find.TickManager,"ticksGameInt",start+10000);s.NewDriver();s.Tick(start+10000,10000);
            Check.Equal(101,(int)Get(s.State,"Worked"),"new native resume clamps to actual toil entry; elapsed interruption counts zero");
            s.Tick(start+10049,50);Check.Equal(150,(int)Get(s.State,"Worked"),"same paid state retains only subsequent personal work");Check.Equal(0,s.Pawn.inventory.innerContainer.Count,"resume neither consumes new coins nor refunds old payment");
        }));
        yield return new("ReforgeFireMageAssessment.RealPaidAuraAndFirebreakCompleteOnlyTrial",f=>AuraRun(f,source=>{
            Check.Equal(true,(bool)Call(source.W.W.Ledger,"PurchaseRank","InnerFire","ActiveA",false)!,"actual Firebreak learned prerequisite");
            using var s=new PersonalWorkScope(f,source);var a=Ally(source,3,6);var b=Ally(source,4,7);long before=Xp(source.W.W);
            s.Tick(PersonalWorkScope.Base+99,100);Check.Equal(false,HasTrial(source.W.W,"InnerFire.protect-allies"),"partial personal work is not a practical receipt");
            Activate(source,PersonalWorkScope.Base+1000);AuraTick(source,PersonalWorkScope.Base+6100);Check.Equal(2,(int)Get(s.State,"Allies"),"two actual finalized eligible owned aura members after native4800tick application cadence");
            Check.Equal("Success",Firebreak(source,1,a.Position,b.Position),"actual paid connected Firebreak protects both current cells");
            Check.Equal(false,HasTrial(source.W.W,"InnerFire.protect-allies"),"real checkpoints still require remaining personal work");
            source.Off();Activate(source,PersonalWorkScope.Base+7000,2);Check.Equal(2,(int)Get(s.State,"Allies"),"later actual paid aura renewal retains completed historical pair evidence");
            s.NewDriver();s.Tick(PersonalWorkScope.Base+32199,24900);
            Check.Equal(true,HasTrial(source.W.W,"InnerFire.protect-allies"),"real effect checkpoints and personal work issue existing trial");Check.Equal("Succeeded",Get(s.State,"Phase").ToString(),"terminal attempt before receipt replay");
            Check.Equal(before,Xp(source.W.W),"assessment completion gives no XP");Check.Equal(135,source.Comp.MagicData.MagicUserXP,"no classic XP");
            var loaded=s.ReloadState(f);Check.Equal("Succeeded",Get(loaded,"Phase").ToString(),"real completed attempt remains terminal across native Scribe");Check.Equal(false,(bool)Call(loaded,"Complete",source.W.W.Ledger)!,"loaded terminal assessment cannot reissue its trial");
            Check.Equal("Refused",Firebreak(source,1,a.Position,b.Position),"normal paid receipt rejects same spell event replay");Check.Equal(before,Xp(source.W.W),"replay cannot turn checkpoint into contribution");
        }));
        yield return new("ReforgeFireMageAssessment.RealDistinctSafeRoutesAndHistoricalCells",f=>AuraRun(f,source=>{
            Check.Equal(true,(bool)Call(source.W.W.Ledger,"PurchaseRank","InnerFire","ActiveA",false)!,"real Firebreak rank");
            using var s=new PersonalWorkScope(f,source,2);var ally=Ally(source,3,7);int start=PersonalWorkScope.Base;
            s.Tick(start+34999,35000);Set(Find.TickManager,"ticksGameInt",start+35000);
            Check.Equal("Success",Firebreak(source,1,new(5,0,5),new(6,0,5),new(7,0,5)),"first real connected paid route includes ally");Check.Equal(1,(int)Get(s.State,"Routes"),"only one route committed");
            Set(Find.TickManager,"ticksGameInt",start+36800);source.Mana.CurLevel=1;
            Check.Equal("Success",Firebreak(source,2,new(5,0,5),new(6,0,5),new(7,0,5)),"same route still has ordinary effect and price");Check.Equal(1,(int)Get(s.State,"Routes"),"same historical cells never qualify as a second route");
            Set(ally,"positionInt",new IntVec3(7,0,6));Set(Find.TickManager,"ticksGameInt",start+38600);source.Mana.CurLevel=1;
            Check.Equal("Success",Firebreak(source,3,new(5,0,6),new(6,0,6),new(7,0,6)),"same genuine ally after relocation can use distinct route");
            Check.Equal(2,(int)Get(s.State,"Routes"),"two actual nonoverlapping historical routes");Check.Equal(true,HasTrial(source.W.W,"InnerFire.safe-firebreaks"),"real paid routes complete the authored trial");
        }));
        yield return new("ReforgeFireMageAssessment.RealUsefulResearchUnionSuppressesSourceRewards",f=>AuraRun(f,source=>{
            using var s=new PersonalWorkScope(f,source,3);var a=Ally(source,3,6);var b=Ally(source,4,7);int start=PersonalWorkScope.Base;
            var ordinary=Static("FireMageResearchState","Create",source.Pawn,source.Archive)!;Call(source.Archive,"AttachResearchContribution",ordinary);
            Check.Equal(true,(bool)Static("FireMageResearch","Bind",source.Pawn,ordinary,source.W.W.Registry,"Reforge",source.W.W.Selectors)!,"same genuine source research progression seam");
            long before=Xp(source.W.W);s.Tick(start+49999,50000);Activate(source,start+50000);AuraTick(source,start+55100);
            using(var native=NativeResearch(a)){
                for(int i=0;i<10;i++){int from=start+55100+i*250;AuraTick(source,from);ResearchTick(native,from+249,250);}
                Check.Equal(2500,(int)Get(s.State,"SupportTicks"),"2500 genuine positive native research ticks");Check.Equal(false,HasTrial(source.W.W,"InnerFire.support-days"),"one genuine recipient alone cannot finish rubric");
                ResearchTick(native,start+57599,250);Check.Equal(2500,(int)Get(s.State,"SupportTicks"),"same native interval replay is inert");
            }
            using(var native=NativeResearch(b)){ResearchTick(native,start+57599,250);Check.Equal(2500,(int)Get(s.State,"SupportTicks"),"second genuine recipient overlap counts once in saved support union");}
            Check.Equal(2,(int)Get(s.State,"Allies"),"two distinct genuine research recipients");Check.Equal(true,HasTrial(source.W.W,"InnerFire.support-days"),"practical research checkpoint plus own work issues trial");
            Check.Equal(before,Xp(source.W.W),"active assessment research gives source no XP or service reward");
            Check.Equal(0L,(long)Call(ordinary,"Contribute",source.W.W.Ledger,true,start+57350,start+57600,"research:VerifiedResearch")!,"excluded assessment interval cannot replay as ordinary support after completion");
            Check.Equal(before,Xp(source.W.W),"excluded support remains consumed after trial issuance");
            Static("FireMageResearch","Unbind",source.Pawn);
        }));
        yield return new("ReforgeFireMageAssessment.ArchiveOptionalLegacyAndCommittedMissing",f=>ReforgeFireboltTests.Run(w=>{
            using var s=new InventoryScope(w,1);s.Coins(300);s.Claim();
            var loaded=ArchiveReload(f,s,w.Archive);Check.Equal(true,(bool)Get(loaded,"IsValid"),"exact native-reference assessment survives archive save");
            var legacy=ArchiveReload(f,s,w.Archive,x=>{var root=x.DocumentElement!;root.RemoveChild(root["assessment"]!);root.RemoveChild(root["assessmentCommitted"]!);});Check.Equal(true,(bool)Get(legacy,"IsValid"),"old archive may have no optional assessment slot");
            var bad=ArchiveReload(f,s,w.Archive,x=>x.DocumentElement!.RemoveChild(x.DocumentElement["assessment"]!));Check.Equal(false,(bool)Get(bad,"IsValid"),"committed missing attempt cannot become fresh unpaid progress");
            bad=ArchiveReload(f,s,bad);Check.Equal(false,(bool)Get(bad,"IsValid"),"sticky malformed commitment survives resave");
        }));
        yield return new("ReforgeFireMageAssessment.CapturedNpcCannotResumeOrCapturePlayerAssessment",f=>ReforgeGameplayFixture.Run(f,w=>{
            // Complete the minimal loaded fixture's native stock metadata, preserving its real identity/pack/value.
            ThingDefOf.Silver.stackLimit=500;ThingDefOf.Silver.destroyable=true;ThingDefOf.Silver.category=ThingCategory.Item;ThingDefOf.Silver.thingClass=typeof(Thing);ThingDefOf.Silver.size=new(1,1);ThingDefOf.Silver.comps=[];
            Check.Equal(true,w.Enroll(),"actual future-policy player enrollment");w.EarnDays(44);
            Check.Equal(true,(bool)Call(w.Ledger,"PurchaseRank","InnerFire","ActiveA",false)!,"actual authored Firebreak prerequisite");
            using var s=new InventoryScope(w.Native.W.W,2,Get(w.Archive,"Assessment"));s.Coins(500);s.Claim();Check.Equal(true,s.Pay(),"actual learner payment before simulated provenance change");
            Check.NotNull(Static("FireMageAssessment","Capture",w.Pawn),"ordinary exact player paid attempt can capture checkpoint ticket");
            var origin=Static("FireMageOrigin","CreateNpc",w.Archive,"assessment-npc-request")!;Set(w.Archive,"careerOrigin",origin);
            Check.Equal(true,(bool)Static("FireMageNpc","EnemyOnly",w.Pawn)!,"test provenance enters actual enemy-only authority guard");
            Check.Equal(null,Static("FireMageAssessment","Capture",w.Pawn),"enemy-only origin cannot capture a player rubric ticket");Check.Equal(false,(bool)Static("FireMageAssessment","Resume",w.Pawn)!,"captured profile cannot resume player practical work");
            Call(s.State,"Abandon",w.Pawn);Check.Equal(false,(bool)Static("FireMageAssessment","CanStart",w.Pawn,2)!,"captured profile cannot start a new player assessment");
        }));
        yield return new("ReforgeFireMageAssessment.SavedRubricRequiresCorrespondingPracticalEvidence",f=>ReforgeFireboltTests.Run(w=>{
            using var s=new InventoryScope(w,1);s.Coins(300);s.Claim();Check.Equal(true,s.Pay(),"real actual Silver payment before reader fixture");
            Set(Find.TickManager,"ticksGameInt",25100);Call(s.State,"ObserveWork",100,25100);
            var loaded=Reload(f,s,s.State,x=>x.SelectSingleNode("//rubric")!.InnerText="True");
            Check.Equal(false,(bool)Get(loaded,"Valid"),"a saved completion flag cannot replace missing actual protected pair/generation/cast evidence");
            Check.Equal(false,(bool)Call(loaded,"Complete",w.Ledger)!,"malformed saved practical evidence cannot issue a trial");
        }));
    }
}
