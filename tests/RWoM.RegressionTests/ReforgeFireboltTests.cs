using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
namespace RWoM.RegressionTests;
internal static class ReforgeFireboltTests
{
    static Type T(string n)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Static(string t,string n,params object?[] args)=>T(t).GetMethod(n,BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)!.Invoke(null,args);
    static object? Helper(Type t,string n,params object?[] args)=>t.GetMethod(n,BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,args);
    static object Get(object o,string n)=>o.GetType().GetProperty(n)!.GetValue(o)!;
    static void Set(object o,string n,object v){
        var field=typeof(Projectile).GetField(n,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.DeclaredOnly);
        if(o is Projectile && field!=null){var method=new System.Reflection.Emit.DynamicMethod("SeedProjectile",typeof(void),[typeof(object),typeof(object)],typeof(ReforgeFireboltTests),true);var il=method.GetILGenerator();il.Emit(System.Reflection.Emit.OpCodes.Ldarg_0);il.Emit(System.Reflection.Emit.OpCodes.Castclass,typeof(Projectile));il.Emit(System.Reflection.Emit.OpCodes.Ldarg_1);il.Emit(field.FieldType.IsValueType?System.Reflection.Emit.OpCodes.Unbox_Any:System.Reflection.Emit.OpCodes.Castclass,field.FieldType);il.Emit(System.Reflection.Emit.OpCodes.Stfld,field);il.Emit(System.Reflection.Emit.OpCodes.Ret);method.CreateDelegate<Action<object,object>>()(o,v);}
        else FleshStatTests.Set(o,n,v);
    }
    static X Blank<X>()=>(X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    static readonly List<(Thing Target,DamageInfo Info)> Hits=[];
    static Action<Thing,DamageInfo>? Callback;
    static float Actual=1;static int Teardowns;static Action? OnClamor;
    static bool clamorInitialized;
    static void InitializeClamor(){if( clamorInitialized)return;RuntimeHelpers.RunClassConstructor(typeof(ClamorDefOf).TypeHandle);var problems=(List<string>)typeof(RuntimeLog).GetField("Problems",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;if(problems.Count>0)RuntimeLog.AcceptHeadlessDefOfInitialization("ClamorDefOf");clamorInitialized=true;}
    const string HookOwner="firebolt.tests.stable";
    static object? harmony;
    static Type? harmonyType;
    static Hook? active;
    static int CaptureEntries,ClamorEntries,DestroyEntries,QuietEntries;
    static (int Capture,int Clamor,int Destroy,int Quiet) Entries()=>(CaptureEntries,ClamorEntries,DestroyEntries,QuietEntries);
    static bool Capture(Thing __instance,DamageInfo dinfo,ref DamageWorker.DamageResult __result){if(active==null)return true;CaptureEntries++;Hits.Add((__instance,dinfo));Callback?.Invoke(__instance,dinfo);__result=new DamageWorker.DamageResult{totalDamageDealt=Actual};return false;}
    static bool Quiet(){if(active==null)return true;QuietEntries++;return false;}
    static bool Clamor(){if(active==null)return true;ClamorEntries++;OnClamor?.Invoke();return false;}
    static bool Destroy(Thing __instance){if(active==null)return true;DestroyEntries++;if(__instance.GetType()==T("Projectile_Firebolt")){Teardowns++;Set(__instance,"mapIndexOrState",(sbyte)-2);return false;}return true;}
    static (MethodBase Target,string Prefix)[] Boundaries()=>[
        (typeof(Thing).GetMethod("TakeDamage")!,nameof(Capture)),
        (typeof(GenClamor).GetMethod("DoClamor",[typeof(Thing),typeof(float),typeof(ClamorDef)])!,nameof(Clamor)),
        (typeof(Thing).GetMethod("Destroy")!,nameof(Destroy)),
        (typeof(BuildableDef).GetConstructor(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,null,Type.EmptyTypes,null)!,nameof(Quiet))];
    // Register before any fixture caller runs. Scope transitions never rebuild these methods.
    internal static void Initialize(){
        if(harmony!=null)return;
        var ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        var h=Activator.CreateInstance(ht,HookOwner)!;
        try{
            foreach(var (target,prefix) in Boundaries()){
                var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeFireboltTests).GetMethod(prefix,BindingFlags.Static|BindingFlags.NonPublic)!)!;
                ht.GetMethod("Patch")!.Invoke(h,[target,hm,null,null,null]);
            }
            harmonyType=ht;harmony=h;
        }catch{
            active=null;
            try{ht.GetMethod("UnpatchAll")!.Invoke(h,[HookOwner]);}catch(Exception cleanup){Console.Error.WriteLine("Firebolt registration rollback failed: "+cleanup);}
            throw;
        }
    }
    sealed class Hook:IDisposable{
        bool disposed;
        public Hook(){if(harmony==null)throw new InvalidOperationException("Initialize Firebolt fixture before use.");if(active!=null)throw new InvalidOperationException("Nested Firebolt fixture scopes are unsupported.");active=this;}
        public void Dispose(){if(disposed)return;disposed=true;if(ReferenceEquals(active,this))active=null;}
    }
    static object[] Patches(MethodBase target,string kind){
        var info=harmonyType!.GetMethod("GetPatchInfo")!.Invoke(null,[target])!;
        return ((System.Collections.IEnumerable)info.GetType().GetField(kind)!.GetValue(info)!).Cast<object>().ToArray();
    }
    static string Owner(object patch)=>(string)patch.GetType().GetField("owner")!.GetValue(patch)!;
    static MethodInfo PatchMethod(object patch)=>(MethodInfo)patch.GetType().GetProperty("PatchMethod")!.GetValue(patch)!;
    static void Diagnose((int Capture,int Clamor,int Destroy,int Quiet) before,Exception primary){
        try{
            Console.Error.WriteLine($"FIREBOLT FAILURE active={active!=null}; prefix-entry deltas Capture={CaptureEntries-before.Capture}, Clamor={ClamorEntries-before.Clamor}, Destroy={DestroyEntries-before.Destroy}, Quiet={QuietEntries-before.Quiet}; hits={Hits.Count}; teardowns={Teardowns}");
            Console.Error.WriteLine("FIREBOLT PRIMARY (scope still active): "+primary);
            foreach(var (target,_) in Boundaries())foreach(var kind in new[]{"Prefixes","Postfixes","Transpilers","Finalizers"}){
                var patches=Patches(target,kind);var array=Array.CreateInstance(harmonyType!.Assembly.GetType("HarmonyLib.Patch")!,patches.Length);for(int i=0;i<patches.Length;i++)array.SetValue(patches[i],i);
                var ordered=(IEnumerable<MethodInfo>)harmonyType.Assembly.GetType("HarmonyLib.PatchProcessor")!.GetMethod("GetSortedPatchMethods",[typeof(MethodBase),array.GetType()])!.Invoke(null,[target,array])!;
                foreach(var method in ordered)Console.Error.WriteLine($"FIREBOLT PATCH {target.DeclaringType!.FullName}.{target.Name} {kind}: {method.DeclaringType!.FullName}.{method.Name}; owners={string.Join(",",patches.Where(p=>PatchMethod(p)==method).Select(Owner))}");
            }
            var callback=Callback;var actual=Actual;
            try{
                Callback=null;Actual=73;
                var probe=new AbsorbingThing{def=Blank<ThingDef>()};var capture=CaptureEntries;
                var result=probe.TakeDamage(new DamageInfo(Blank<DamageDef>(),1));
                Console.Error.WriteLine($"FIREBOLT CONTROL active={active!=null}; Capture delta={CaptureEntries-capture}; native PreApplyDamage={probe.NativeCalls}; receipt={result.totalDamageDealt}");
            }finally{Callback=callback;Actual=actual;}
        }catch(Exception diagnostic){Console.Error.WriteLine("Firebolt failure diagnostics failed: "+diagnostic);}
    }
    sealed class AbsorbingThing:Thing{
        internal int NativeCalls;
        public override void PreApplyDamage(ref DamageInfo dinfo,out bool absorbed){NativeCalls++;absorbed=true;}
    }
    sealed class DestroyComp:ThingComp{
        internal int Calls;
        public override void PostDestroy(DestroyMode mode,Map previousMap){Calls++;}
    }
    static void AssertRegistered(){
        foreach(var (target,name) in Boundaries()){
            var owned=Patches(target,"Prefixes").Where(p=>Owner(p)==HookOwner).ToArray();
            Check.Equal(1,owned.Length,"one stable prefix for "+target);
            Check.Equal(name,PatchMethod(owned.Single()).Name,"original fixture prefix identity");
        }
    }
    static void AssertImpact(World w){
        var before=Entries();var hits=Hits.Count;var teardown=Teardowns;
        var comp=new DestroyComp{parent=w.Bolt};Set(w.Bolt,"comps",new List<ThingComp>{comp});
        Check.Equal(true,w.Stamp(),"lifetime real owned stamp");Mark(w,3);w.Impact();w.Impact();
        Check.Equal(2,CaptureEntries-before.Capture,"each real impact has two actual Capture entries");
        Check.Equal(1,DestroyEntries-before.Destroy,"one actual Destroy entry");
        Check.Equal(1,ClamorEntries-before.Clamor,"original native Projectile impact clamor once");
        Check.Equal(hits+2,Hits.Count,"repeat impact adds no damage");
        Check.Equal(teardown+1,Teardowns,"one exact owned teardown");
        Check.Equal(true,w.Bolt.Destroyed,"original impact destroys projectile");
        Check.Equal(1,w.Bolt.stackCount,"active fixture replacement retains native stack count");
        Check.Equal(1,comp.Calls,"original ThingWithComps override still invokes PostDestroy");
        foreach(var hit in Hits.Skip(hits)){Check.Same(w.Target,hit.Target,"actual target identity");Check.Same(w.Caster,hit.Info.Instigator,"actual caster identity");}
        Check.Same(w.Def.projectile.damageDef,Hits[hits].Info.Def,"owned primary damage identity");
        Check.Same(DefDatabase<DamageDef>.GetNamed("TM_ReforgeEmberWritBurn"),Hits[hits+1].Info.Def,"bonus damage identity");
        Check.Equal(22f,Hits[hits].Info.Amount,"original passive primary amount");
        Check.Equal(16f,Hits[hits+1].Info.Amount,"original fixed bonus amount");
        RuntimeLog.AssertClean();
    }
    static void LifetimeContract(){
        Check.Equal(true,active==null,"inactive before lifetime control");Initialize();Initialize();AssertRegistered();
        var absorbing=new AbsorbingThing{def=Blank<ThingDef>()};Hook? old=null;
        for(int scope=0;scope<2;scope++){
            Pawn? samePawn=null;DamageDef? damage=null;int callbacks=0;
            Run(w=>{
                Check.NotNull(active,"scope active");AssertRegistered();
                if(old!=null){old.Dispose();old.Dispose();Check.NotNull(active,"old disposed token cannot deactivate later scope");}
                bool rejected=false;
                try{using var nested=new Hook();}catch(InvalidOperationException){rejected=true;}
                Check.Equal(true,rejected,"nested fixture scope must be rejected before shared state changes");
                var token=active;Callback=(_,_)=>callbacks++;
                rejected=false;try{Run(_=>throw new Exception("nested body must not run"));}catch(InvalidOperationException){rejected=true;}
                Check.Equal(true,rejected,"nested Run rejected");Check.Same(token!,active,"nested attempt preserves outer token");
                AssertImpact(w);Check.Equal(2,callbacks,"original damage callbacks");
                Actual=73;samePawn=w.Target;damage=w.Def.projectile.damageDef;
                Check.Equal(73f,samePawn.TakeDamage(new DamageInfo(damage,0)).totalDamageDealt,"same pawn zero damage captured while active");
                var native=absorbing.NativeCalls;
                Check.Equal(73f,absorbing.TakeDamage(new DamageInfo(damage,1)).totalDamageDealt,"nonzero control captured while active");
                Check.Equal(native,absorbing.NativeCalls,"active Capture skips native PreApplyDamage");old=active;
            },passive:5);
            Check.Equal(true,active==null,"inactive after scope");AssertRegistered();
            var entries=Entries();var count=Hits.Count;var teardowns=Teardowns;var callbackCount=callbacks;
            Callback=(_,_)=>callbacks++;OnClamor=()=>callbacks++;
            try{
                Check.Equal(0f,samePawn!.TakeDamage(new DamageInfo(damage!,0)).totalDamageDealt,"same object returns native zero while inactive");
                var native=absorbing.NativeCalls;
                Check.Equal(0f,absorbing.TakeDamage(new DamageInfo(damage!,1)).totalDamageDealt,"nonzero native control absorbs");
                Check.Equal(native+1,absorbing.NativeCalls,"native PreApplyDamage executes while inactive");
                Check.Equal(true,Clamor(),"inactive clamor guard permits native body");Check.Equal(true,Quiet(),"inactive constructor guard permits native body");
                Check.Equal(true,Destroy(samePawn),"inactive destroy guard permits native body");
                Check.Equal(entries,Entries(),"inactive guards have no counter effects");Check.Equal(count,Hits.Count,"inactive damage adds no hits");
                Check.Equal(teardowns,Teardowns,"inactive destroy adds no teardown");Check.Equal(callbackCount,callbacks,"inactive callbacks untouched");
            }finally{Callback=null;OnClamor=null;}
            RuntimeLog.AssertClean();
        }
        var expected=new InvalidOperationException("intentional fixture body fault");
        try{Run(_=>throw expected);throw new Exception("expected body failure");}catch(InvalidOperationException failure){Check.Same(expected,failure,"scope cleanup preserves original exception");}
        Check.Equal(true,active==null,"intentional exception deactivates scope");AssertRegistered();
        Run(w=>AssertImpact(w),passive:5);Check.Equal(true,active==null,"scope after exception deactivates");
    }
    static void NativeTeardown(bool owned){
        var game=Current.Game;var rootField=typeof(Current).GetField("rootInt",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)!;var rootBefore=rootField.GetValue(null);
        var before=Entries();var teardown=Teardowns;
        try{
            // Dedicated native-safe containers; never repair the intentionally non-destroyable rank Def.
            Current.Game=Blank<Game>();Set(Current.Game,"tickManager",new TickManager());
            var map=Blank<Map>();Set(Current.Game,"maps",new List<Map>{map});
            map.reservationManager=new Verse.AI.ReservationManager(map);map.physicalInteractionReservationManager=new PhysicalInteractionReservationManager();
            map.designationManager=Blank<DesignationManager>();Set(map.designationManager,"thingDesignations",new Dictionary<Thing,List<Designation>>());
            var root=Blank<Root_Play>();var ui=Blank<UIRoot_Play>();var mapUi=Blank<MapInterface>();var selector=Blank<Selector>();
            root.uiRoot=ui;ui.mapUI=mapUi;mapUi.selector=selector;Set(selector,"selected",new List<object>());rootField.SetValue(null,root);
            var def=Blank<ThingDef>();def.defName="FireboltFixtureNativeDestroy";def.destroyable=true;def.category=owned?ThingCategory.Projectile:ThingCategory.Item;def.comps=[];
            var thing=owned?(ThingWithComps)Activator.CreateInstance(T("Projectile_Firebolt"))!:new ThingWithComps();thing.def=def;Set(thing,"mapIndexOrState",(sbyte)-1);
            var comp=new DestroyComp{parent=thing};Set(thing,"comps",new List<ThingComp>{comp});
            thing.Destroy();Check.Equal(true,thing.Destroyed,"native teardown marks destroyed");Check.Equal(0,thing.stackCount,"native Thing.Destroy clears stack count");
            Check.Equal(1,comp.Calls,"native ThingWithComps callback executes");Check.Equal(teardown,Teardowns,"native control is never captured teardown");
            if(active==null)Check.Equal(before,Entries(),"inactive native teardown never mutates fixture counters");
            RuntimeLog.AssertClean();
        }finally{Current.Game=game;rootField.SetValue(null,rootBefore);}
    }
    static int ForeignDestroyCalls;
    static void ForeignDestroy(Thing __instance){if(__instance.GetType()==T("Projectile_Firebolt"))ForeignDestroyCalls++;}
    static void Coexistence(RuntimeFixture f){
        var destroy=typeof(Thing).GetMethod("Destroy")!;var id="firebolt.foreign.control."+Guid.NewGuid();var h=Activator.CreateInstance(harmonyType!,id)!;
        var method=Activator.CreateInstance(harmonyType!.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgeFireboltTests).GetMethod(nameof(ForeignDestroy),BindingFlags.Static|BindingFlags.NonPublic)!)!;
        harmonyType.GetMethod("Patch")!.Invoke(h,[destroy,method,null,null,null]);
        try{
            for(int scope=0;scope<2;scope++){
                int observerBefore=ForeignDestroyCalls;
                Run(w=>{
                    var paid=typeof(ReforgePaidFireboltTests);var flags=BindingFlags.Static|BindingFlags.NonPublic;
                    using(var inner=(IDisposable)Activator.CreateInstance(paid.GetNestedType("Hooks",BindingFlags.NonPublic)!,true)!){
                        int early=0,post=0;
                        paid.GetField("BeforeDestroy",flags)!.SetValue(null,(Action<Projectile>)(p=>{Check.Same(w.Bolt,p,"paid early exact projectile");early++;}));
                        paid.GetField("OnDestroy",flags)!.SetValue(null,(Action<Projectile>)(p=>{Check.Same(w.Bolt,p,"paid post exact projectile");post++;}));
                        AssertImpact(w);Check.Equal(1,early,"real paid prefix executes once");Check.Equal(1,post,"real paid postfix executes once");
                        Check.Equal(true,Patches(destroy,"Prefixes").Any(p=>Owner(p).StartsWith("paid.firebolt.")),"real paid owner installed");
                    }
                    AssertRegistered();Check.Equal(false,Patches(destroy,"Prefixes").Any(p=>Owner(p).StartsWith("paid.firebolt.")),"paid scope removes only its own patches");
                },passive:5);
                Check.Equal(observerBefore+1,ForeignDestroyCalls,"foreign void observer dispatch survives fixture scopes");
                Check.Equal(true,Patches(destroy,"Prefixes").Any(p=>Owner(p)==id),"fixture disposal preserves foreign owner");
                Check.Equal(true,active==null,"fixture inactive after paid coexistence");AssertRegistered();
            }
        }finally{harmonyType.GetMethod("UnpatchAll")!.Invoke(h,[id]);}
        var before=Entries();var hits=Hits.Count;var teardown=Teardowns;
        foreach(var test in new[]{
            ReforgeFireballTests.Cases().Single(t=>t.Name=="ReforgeFireball.ActualSymbiosisCallback"),
            ReforgeEmberWritTests.Cases().Single(t=>t.Name=="ReforgeEmberWrit.RankDuration.1.0"),
            FleshBiteTests.Cases().Single(t=>t.Name=="FleshBite.RegisteredShotConvertsDamageAndVanillaLogsRepeatedly")}){
            Check.Equal(true,active==null,"foreign suite starts inactive: "+test.Name);test.Body(f);RuntimeLog.AssertClean();
            Check.Equal(before,Entries(),"foreign suite retains its own boundary behavior: "+test.Name);Check.Equal(hits,Hits.Count,"foreign damage never captured by Firebolt");Check.Equal(teardown,Teardowns,"foreign teardown never captured by Firebolt");AssertRegistered();
        }
    }
    internal sealed class World{
        public readonly ReforgeEmberWritTests.World W=new();public Pawn Caster=>W.Caster;public Pawn Target=>W.Target;
        public readonly object Registry,Selectors,Archive,Ledger;public readonly Projectile Bolt;public readonly ThingDef Def;
        public World(int core=1,int passive=0,string family="InnerFire",int casterId=1){
            Caster.thingIDNumber=casterId;
            var world=Blank<RimWorld.Planet.World>();world.factionManager=new FactionManager();Set(Current.Game,"worldInt",world);
            Ledger=Helper(typeof(ReforgeTreeTests),"Earn",44,family)!;
            foreach(var line in new[]{("Core1",core),("Passive2",passive)})for(int i=0;i<line.Item2;i++)Check.Equal(true,(bool)Ledger.GetType().GetMethod("PurchaseRank")!.Invoke(Ledger,[family,line.Item1,false])!,"actual purchase");
            Archive=Static("PawnCareerRepository","Attach",Caster,Ledger)!;
            Registry=Helper(typeof(ReforgeAuthorityTests),"Registry",(object)new object[]{Helper(typeof(ReforgeAuthorityTests),"Entry","fire",family,"fire.reforge","v1","Ready",null)!})!;
            Selectors=Helper(typeof(ReforgeAuthorityTests),"Items","CareerSelector",new object[]{Helper(typeof(ReforgeAuthorityTests),"Selector","Fire")!})!;
            Archive.GetType().GetMethod("AttachBinding",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(Archive,[Helper(typeof(ReforgeAuthorityTests),"Resolution",Registry,"Reforge")]);
            var damage=new DamageDef{defName="TM_ReforgeFireboltDamage",workerClass=typeof(DamageWorker_Flame)};DefDatabase<DamageDef>.Add(damage);
            Def=Blank<ThingDef>();Def.defName="TM_ReforgeFireboltProjectile";Def.comps=[];Def.category=ThingCategory.Projectile;Def.size=new(1,1);Def.thingClass=T("Projectile_Firebolt");Def.projectile=new ProjectileProperties{damageDef=damage,speed=80};DefDatabase<ThingDef>.Add(Def);
            Bolt=(Projectile)Activator.CreateInstance(T("Projectile_Firebolt"))!;Bolt.def=Def;Bolt.thingIDNumber=901;Set(Bolt,"launcher",Caster);Set(Bolt,"positionInt",Target.Position);Set(Bolt,"mapIndexOrState",(sbyte)0);Bolt.usedTarget=Bolt.intendedTarget=Target;Bolt.HitFlags=ProjectileHitFlags.IntendedTarget;
            W.Map.thingGrid.Register(Caster);W.Map.thingGrid.Register(Target);
        }
        public bool Stamp(string mode="Reforge",object? registry=null)=>(bool)Static("FireboltLaunchAuthority","TryStamp",Bolt,Caster,registry??Registry,mode,Selectors)!;
        public void Impact(Thing? target=null,bool blocked=false)=>T("Projectile_Firebolt").GetMethod("Impact",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(Bolt,[target??Target,blocked]);

    }
    static void Mark(World w,int rank=1,Pawn? caster=null)=>Check.Equal(true,(bool)Static("EmberWrit","TryMark",caster??w.Caster,rank,0,new[]{w.Target},100)!,"mark");
    internal static void Run(Action<World> body,int core=1,int passive=0,string family="InnerFire"){
        using var hook=new Hook();
        var entries=Entries();
        var game=Current.Game;var culture=System.Globalization.CultureInfo.CurrentCulture;var dd=DefDatabase<DamageDef>.AllDefsListForReading.ToArray();var td=DefDatabase<ThingDef>.AllDefsListForReading.ToArray();
        try{CultureInfoUtility.EnsureEnglish();InitializeClamor();Hits.Clear();Callback=null;OnClamor=null;Actual=1;Teardowns=0;body(new World(core,passive,family));}
        catch(Exception failure){Diagnose(entries,failure);throw;}
        finally{Callback=null;OnClamor=null;Current.Game=game;System.Globalization.CultureInfo.CurrentCulture=culture;DefDatabase<DamageDef>.Clear();foreach(var d in dd)DefDatabase<DamageDef>.Add(d);DefDatabase<ThingDef>.Clear();foreach(var d in td)DefDatabase<ThingDef>.Add(d);}
    }
    public sealed class Envelope:IExposable{readonly Projectile bolt;public Envelope(Projectile p){bolt=p;}public void ExposeData()=>bolt.ExposeData();}
    static string Save(RuntimeFixture f,World w){var e=new Envelope(w.Bolt);string p=Path.Combine(f.WorkingDirectory,"bolt-save.xml");try{Scribe.saver.InitSaving(p,"root");Scribe_Deep.Look(ref e,"data",w.Bolt);Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(w.Caster,"caster");Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(w.Target,"target");Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}return File.ReadAllText(p);}
    static void Load(RuntimeFixture f,World w,string xml,bool register=true,bool provisionalClock=false){string p=Path.Combine(f.WorkingDirectory,"bolt-load.xml");File.WriteAllText(p,xml);Envelope? e=null;try{Scribe.loader.InitLoading(p);if(provisionalClock)Set(Find.TickManager,"ticksGameInt",0);Scribe_Deep.Look(ref e,"data",w.Bolt);var dir=typeof(CrossRefHandler).GetField("loadedObjectDirectory",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(Scribe.loader.crossRefs)!;if(register)dir.GetType().GetMethod("RegisterLoaded")!.Invoke(dir,[w.Caster]);dir.GetType().GetMethod("RegisterLoaded")!.Invoke(dir,[w.Target]);if(provisionalClock)Set(Find.TickManager,"ticksGameInt",100);Scribe.loader.FinalizeLoading();Set(w.Bolt,"mapIndexOrState",(sbyte)0);}finally{Scribe.ForceStop();}}
    public static IEnumerable<TestCase> Cases(){
        yield return new("ReforgeFirebolt.OwnedBoundary",f=>{Check.Equal(typeof(Projectile),T("Projectile_Firebolt").BaseType,"native flight without legacy ability damage");Check.NotNull(T("FireboltLaunchAuthority").GetMethod("TryStamp",BindingFlags.Static|BindingFlags.NonPublic),"trusted factory");});
        foreach(int core in new[]{0,1,2,3})foreach(int passive in new[]{0,1,2,3,4,5})yield return new($"ReforgeFirebolt.Ranks.{core}.{passive}",f=>Run(w=>{
            Check.Equal(true,w.Stamp(),"stamp");Mark(w,3);w.Impact();Check.Equal(2,Hits.Count,"native plus fixed bonus");Check.Same(w.Target,Hits[0].Target,"actual victim");Check.Same(w.Caster,Hits[0].Info.Instigator,"exact caster");Check.Equal(new[]{10f,20f,25f,30f}[core]*(1+.02f*passive),Hits[0].Info.Amount,"fractional scale");Check.Equal(16f,Hits[1].Info.Amount,"unscaled fixed bonus");Check.Equal("TM_ReforgeEmberWritBurn",Hits[1].Info.Def.defName,"synthetic nonigniting def");w.Impact();Check.Equal(2,Hits.Count,"one impact latch");},core,passive));
        foreach(string why in new[]{"unmarked","wrongOwner","expired","zero","downing"})yield return new("ReforgeFirebolt.Writ."+why,f=>Run(w=>{
            w.Stamp();if(why!="unmarked")Mark(w,caster:why=="wrongOwner"?w.W.Pawn(3,w.Caster.Faction,new(5,0,6)):null);if(why=="expired")Set(Find.TickManager,"ticksGameInt",700);if(why=="zero")Actual=0;if(why=="downing")Callback=(t,d)=>{if(d.Def.defName=="TM_ReforgeFireboltDamage")Set(w.Target.health,"healthState",PawnHealthState.Down);};
            w.Impact();Check.Equal(why=="downing"?2:1,Hits.Count,"conditional bonus");Check.Equal(why is "zero" or "downing"?22f:20f,Hits[0].Info.Amount,"only own active mark scales");if(why=="zero")Check.Equal(true,(bool)Static("EmberWrit","HasOwnActiveMark",w.Caster,w.Target,100)!,"zero preserves mark");},passive:5));
        foreach(string why in new[]{"unstamped","shield","null","deadCaster","deadTarget","offmap","launcher","archive","identity","classicStamp","family"})yield return new("ReforgeFirebolt.Refuse."+why,f=>Run(w=>{
            if(why!="unstamped")Check.Equal(why is "classicStamp" or "family"?false:true,w.Stamp(why=="classicStamp"?"Classic":"Reforge"),"stamp authority");
            if(why=="deadCaster")Set(w.Caster.health,"healthState",PawnHealthState.Dead);if(why=="deadTarget")Set(w.Target.health,"healthState",PawnHealthState.Dead);if(why=="offmap")Set(w.Target,"mapIndexOrState",(sbyte)-1);if(why=="launcher")Set(w.Bolt,"launcher",w.Target);if(why=="archive")w.Archive.GetType().GetMethod("Reject",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(w.Archive,null);if(why=="identity")w.Bolt.thingIDNumber++;
            if(why=="null")T("Projectile_Firebolt").GetMethod("Impact",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(w.Bolt,[null,false]);else w.Impact(blocked:why=="shield");Check.Equal(0,Hits.Count,"fail closed");},family:why=="family"?"Priest":"InnerFire"));
        yield return new("ReforgeFirebolt.SnapshotAndActualVictim",f=>Run(w=>{w.Stamp();Check.Equal(false,w.Stamp(),"stamp once");Check.Equal(true,(bool)w.Ledger.GetType().GetMethod("PurchaseRank")!.Invoke(w.Ledger,["InnerFire","Core1",false])!,"purchase after launch");var other=w.W.Pawn(4,w.W.Enemy,new(6,0,5));w.Impact(other);Check.Equal(1,Hits.Count,"no destination pawn second hit");Check.Same(other,Hits[0].Target,"engine recipient used exactly");Check.Equal(20f,Hits[0].Info.Amount,"launch rank snapshot");}));
        yield return new("ReforgeFirebolt.PassiveSnapshot",f=>Run(w=>{w.Stamp();Check.Equal(true,(bool)w.Ledger.GetType().GetMethod("PurchaseRank")!.Invoke(w.Ledger,["InnerFire","Passive2",false])!,"later passive purchase");Mark(w);w.Impact();Check.Equal(20f,Hits[0].Info.Amount,"no in-flight upgrade");}));
        foreach(string readiness in new[]{"Pending","Unvalidated"})yield return new("ReforgeFirebolt.Factory."+readiness,f=>Run(w=>{var registry=Helper(typeof(ReforgeAuthorityTests),"Registry",(object)new object[]{Helper(typeof(ReforgeAuthorityTests),"Entry","fire","InnerFire","fire.reforge","v1",readiness,null)!})!;Check.Equal(false,w.Stamp(registry:registry),"requires ready registry evidence");Check.Equal(0,w.Bolt.DamageAmount,"refused has no shield damage");w.Impact();Check.Equal(0,Hits.Count,"no implicit rank initialization");}));
        foreach(string field in new[]{"providerVersion","providerId","registrationId","lineageId"})yield return new("ReforgeFirebolt.CurrentBinding."+field,f=>Run(w=>{w.Stamp();var binding=w.Archive.GetType().GetField("binding",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(w.Archive)!;Set(binding,field,"changed");Check.Equal(0,w.Bolt.DamageAmount,"lost current owner");w.Impact();Check.Equal(0,Hits.Count,"current immutable binding identity required");}));
        yield return new("ReforgeFirebolt.ReadonlyMarkQuery",f=>Run(w=>{var before=(string)Helper(typeof(ReforgeEmberWritTests),"Save",f,w.W)!;Check.Equal(false,(bool)Static("EmberWrit","HasOwnActiveMark",w.Caster,w.Target,100)!,"absent query");Check.Equal(before,(string)Helper(typeof(ReforgeEmberWritTests),"Save",f,w.W)!,"absent query creates no envelope");Mark(w);before=(string)Helper(typeof(ReforgeEmberWritTests),"Save",f,w.W)!;for(int i=0;i<3;i++)Check.Equal(true,(bool)Static("EmberWrit","HasOwnActiveMark",w.Caster,w.Target,100)!,"read mark");Check.Equal(before,(string)Helper(typeof(ReforgeEmberWritTests),"Save",f,w.W)!,"query preserves mark state");}));
        yield return new("ReforgeFirebolt.SyntheticRecursionCannotScale",f=>Run(w=>{w.Stamp();Mark(w);var other=w.W.Pawn(3,w.Caster.Faction,new(5,0,6));Mark(w,caster:other);var nested=(Projectile)Activator.CreateInstance(T("Projectile_Firebolt"))!;nested.def=w.Def;nested.thingIDNumber=902;Set(nested,"launcher",w.Caster);Set(nested,"positionInt",w.Target.Position);Set(nested,"mapIndexOrState",(sbyte)0);Check.Equal(true,(bool)Static("FireboltLaunchAuthority","TryStamp",nested,w.Caster,w.Registry,"Reforge",w.Selectors)!,"second trusted event");Callback=(t,d)=>{if(d.Def.defName=="TM_ReforgeEmberWritBurn"){Check.Equal(false,(bool)Static("EmberWrit","HasOwnActiveMark",other,w.Target,100)!,"synthetic recursion has no mark authority");T("Projectile_Firebolt").GetMethod("Impact",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(nested,[w.Target,false]);}};w.Impact();Check.Equal(3,Hits.Count,"one primary, one bonus, one separately owned nested native hit");Check.Equal(22f,Hits[0].Info.Amount,"primary passive");Check.Equal(8f,Hits[1].Info.Amount,"fixed bonus");Check.Equal(20f,Hits[2].Info.Amount,"synthetic callback does not carry passive context");Check.Equal(true,(bool)Static("EmberWrit","HasOwnActiveMark",other,w.Target,100)!,"other owner retained after recursion");},passive:5));
        foreach(float receipt in new[]{0f,-1f,float.NaN,float.PositiveInfinity})yield return new("ReforgeFirebolt.InvalidReceipt."+receipt,f=>Run(w=>{w.Stamp();Mark(w);Actual=receipt;w.Impact();Check.Equal(1,Hits.Count,"invalid native result has no synthetic hit");Check.Equal(true,(bool)Static("EmberWrit","HasOwnActiveMark",w.Caster,w.Target,100)!,"mark retained");}));
        yield return new("ReforgeFirebolt.NoClassicProgressOrCost",f=>Run(w=>{var magic=new MagicData{MagicUserXP=135};var comp=new CompAbilityUserMagic{parent=w.Caster,arcaneDmg=10};Set(comp,"magicData",magic);Set(w.Caster,"comps",new List<ThingComp>{comp});w.Stamp();w.Impact();Check.Equal(20f,Hits.Single().Info.Amount,"mixed Classic/gear accumulator excluded");Check.Equal(135,magic.MagicUserXP,"no Classic XP");Check.Same(magic,comp.MagicData,"no grants or data replacement");var signature=T("FireboltLaunchAuthority").GetMethod("TryStamp",BindingFlags.Static|BindingFlags.NonPublic)!;Check.Equal(false,signature.GetParameters().Any(p=>p.ParameterType==typeof(int)),"factory accepts no caller ranks");}));
        yield return new("ReforgeFirebolt.LifecycleReentry",f=>Run(w=>{w.Stamp();int calls=0;OnClamor=()=>{calls++;if(calls==1)w.Impact();};w.Impact();Check.Equal(1,calls,"lifecycle callback cannot reenter lifecycle");Check.Equal(1,Teardowns,"one teardown");Check.Equal(1,Hits.Count,"one hit");}));
        yield return new("ReforgeFirebolt.LifecycleOwnershipLoss",f=>Run(w=>{w.Stamp();OnClamor=()=>Set(w.Caster.health,"healthState",PawnHealthState.Dead);w.Impact();Check.Equal(0,Hits.Count,"no damage after synchronous lifecycle callback loses owner");}));
        foreach(bool fault in new[]{false,true})yield return new("ReforgeFirebolt.Reentry."+fault,f=>Run(w=>{w.Stamp();Callback=(t,d)=>{w.Impact();if(fault)throw new InvalidOperationException("native callback fault");};try{w.Impact();Check.Equal(false,fault,"expected fault");}catch(TargetInvocationException){Check.Equal(true,fault,"only intentional fault");}Callback=null;w.Impact();Check.Equal(1,Hits.Count,"consume before callback with no retry");}));
        foreach(int rank in new[]{0,1,2,3})yield return new("ReforgeFirebolt.NativeDamageProperty."+rank,f=>Run(w=>{Check.Equal(0,w.Bolt.DamageAmount,"unowned cannot spend native shield capacity");w.Stamp();Mark(w);Check.Equal(new[]{10,20,25,30}[rank],w.Bolt.DamageAmount,"shield sees authorized snapshot nominal; conditional passive requires actual victim");w.Impact();Check.Equal(0,w.Bolt.DamageAmount,"spent envelope reports zero");},core:rank,passive:5));
        yield return new("ReforgeFirebolt.ProvisionalLoadClock",f=>Run(w=>{w.Stamp();Load(f,w,Save(f,w),provisionalClock:true);w.Impact();Check.Equal(1,Hits.Count,"clock validated after whole load, not provisional LoadingVars clock");}));
        yield return new("ReforgeFirebolt.InvalidAndConsumedCleanup",f=>Run(w=>{w.Stamp();var x=new XmlDocument();x.LoadXml(Save(f,w));x.SelectSingleNode("/root/data/TM_ReforgeFirebolt/schema")!.InnerText="99";Load(f,w,x.OuterXml);w.Impact();Check.Equal(0,Hits.Count,"invalid never damages");Check.Equal(1,Teardowns,"invalid descriptor still reaches native lifecycle");Load(f,w,Save(f,w));w.Impact();Check.Equal(2,Teardowns,"loaded invalid still cleans up");}));
        foreach(string scenario in new[]{"hit","lost","miss","covered"})yield return new("ReforgeFirebolt.NativeSelection."+scenario,f=>Run(w=>{w.Stamp();if(scenario=="lost")Set(w.Target,"mapIndexOrState",(sbyte)-1);if(scenario=="miss")w.Bolt.HitFlags=ProjectileHitFlags.None;if(scenario=="covered"){var d=Blank<ThingDef>();d.defName="HeadlessCover";d.size=new(1,1);d.fillPercent=1;d.category=ThingCategory.Building;var cover=new Thing{def=d};Set(cover,"mapIndexOrState",(sbyte)0);Set(cover,"positionInt",w.Target.Position);w.W.Map.thingGrid.Register(cover);}typeof(Projectile).GetMethod("ImpactSomething",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(w.Bolt,null);Check.Equal(scenario=="hit"?1:0,Hits.Count,"native selection controls recipient");Check.Equal(1,Teardowns,"native terminal lifecycle");}));
        yield return new("ReforgeFirebolt.SaveReferencesAndLatch",f=>Run(w=>{Check.Equal(false,Save(f,w).Contains("<TM_ReforgeFirebolt>"),"unowned stays absent");w.Stamp();var xml=Save(f,w);Check.Equal(true,xml.Contains("<caster>"+w.Caster.GetUniqueLoadID()+"</caster>"),"real caster reference");Load(f,w,xml);w.Impact();Check.Equal(1,Hits.Count,"loaded reference authorizes native impact");Load(f,w,Save(f,w));w.Impact();Check.Equal(1,Hits.Count,"consumed survives real Scribe");}));
        yield return new("ReforgeFirebolt.UnresolvedCaster",f=>Run(w=>{w.Stamp();Load(f,w,Save(f,w),register:false);var problems=(List<string>)typeof(RuntimeLog).GetField("Problems",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;Check.Equal(2,problems.Count,"launcher and descriptor each use actual Scribe references");Check.Equal(true,problems.All(p=>p.StartsWith("Could not resolve reference to object with loadID Thing_EmberPawn1 of type Verse.")),"only expected unresolved reference diagnostics");RuntimeLog.Clear();w.Impact();Check.Equal(0,Hits.Count,"unresolved owner fails closed");Load(f,w,Save(f,w));w.Impact();Check.Equal(0,Hits.Count,"invalid survives reload even when reference directory returns");}));
        foreach(string bad in new[]{"missing","null","duplicate","schema","core","passive","tick","nested","casterNull","casterDuplicate","provider","latch","marker","falseMarker"})yield return new("ReforgeFirebolt.Corrupt."+bad,f=>Run(w=>{w.Stamp();var x=new XmlDocument();x.LoadXml(Save(f,w));var n=x.SelectSingleNode("/root/data/TM_ReforgeFirebolt")!;switch(bad){case "missing":n.ParentNode!.RemoveChild(n);break;case "null":n.RemoveAll();((XmlElement)n).SetAttribute("IsNull","True");break;case "duplicate":n.ParentNode!.AppendChild(n.CloneNode(true));break;case "nested":n.SelectSingleNode("core")!.InnerXml="<v>1</v>";break;case "casterNull":n.SelectSingleNode("caster")!.InnerText="null";break;case "casterDuplicate":n.AppendChild(n.SelectSingleNode("caster")!.CloneNode(true));break;case "provider":n.SelectSingleNode("providerVersion")!.InnerText="unsupported";break;case "marker":n.ParentNode!.SelectSingleNode("fireboltCommitted")!.InnerText="bad";break;case "falseMarker":n.ParentNode!.SelectSingleNode("fireboltCommitted")!.InnerText="0";break;default:n.SelectSingleNode(bad=="tick"?"launchTick":bad=="latch"?"consumed":bad)!.InnerText=bad=="tick"?"101":"99";break;}Load(f,w,x.OuterXml);w.Impact();Check.Equal(0,Hits.Count,"invalid envelope disabled");Load(f,w,Save(f,w));w.Impact();Check.Equal(0,Hits.Count,"disabled through resave");Check.Equal(false,w.Stamp(),"cannot repair by restamp");}));
        yield return new("ReforgeFirebolt.OwnedXml",f=>{ using var hook=new Hook();RuntimeHelpers.RunClassConstructor(typeof(ShaderTypeDefOf).TypeHandle);RuntimeLog.AcceptHeadlessDefOfInitialization("ShaderTypeDefOf");
            DirectXmlCrossRefLoader.Clear();XmlInheritance.Clear();try{var core=new XmlDocument();core.Load(Path.Combine(Path.GetDirectoryName(typeof(Pawn).Assembly.Location)!,"Data/Core/Defs/DamageDefs/Damages_Environmental.xml"));var own=new XmlDocument();own.Load(Path.Combine(f.Repository,"v1.7/Defs/DamageDefs/TM_ReforgeFirebolt.xml"));XmlInheritance.TryRegister(core.SelectSingleNode("Defs/DamageDef[@Name='Flame']")!,null);var node=own.SelectSingleNode("Defs/DamageDef")!;XmlInheritance.TryRegister(node,null);XmlInheritance.Resolve();var resolved=XmlInheritance.GetResolvedNodeFor(node);Check.Equal("Burn",resolved["hediff"]!.InnerText,"native injury");Check.Equal("Heat",resolved["armorCategory"]!.InnerText,"native armor");var d=DirectXmlToObject.ObjectFromXml<DamageDef>(node,true);Check.Equal(typeof(DamageWorker_Flame),d.workerClass,"real flame worker");Check.Equal(true,d.Worker is DamageWorker_Flame,"native flame instance");var p=new XmlDocument();p.Load(Path.Combine(f.Repository,"v1.7/Defs/ThingDefs/TM_ReforgeFirebolt.xml"));var bases=new XmlDocument();bases.Load(Path.Combine(Path.GetDirectoryName(typeof(Pawn).Assembly.Location)!,"Data/Core/Defs/ThingDefs_Misc/Weapons/BaseWeapons.xml"));XmlInheritance.TryRegister(bases.SelectSingleNode("Defs/ThingDef[@Name='BaseBullet']")!,null);var pn=p.SelectSingleNode("Defs/ThingDef")!;XmlInheritance.TryRegister(pn,null);XmlInheritance.Resolve();var pd=DirectXmlToObject.ObjectFromXml<ThingDef>(pn,false);Check.Equal(T("Projectile_Firebolt"),pd.thingClass,"real Verse projectile loading");Check.Equal(80f,pd.projectile.speed,"speed");Check.Equal(false,pd.projectile.flyOverhead,"native ground flight");Check.Equal(0f,pd.projectile.explosionRadius,"no explosion");foreach(string lang in new[]{"English","Russian","Ukrainian","ChineseSimplified","Spanish","Portuguese","PortugueseBrazilian"})foreach(string kind in new[]{"DamageDef","ThingDef"}){var x=new XmlDocument();x.Load(Path.Combine(f.Repository,"Languages",lang,"DefInjected",kind,"TM_ReforgeFirebolt.xml"));Check.Equal(false,string.IsNullOrWhiteSpace(x.SelectSingleNode("LanguageData/"+(kind=="DamageDef"?"TM_ReforgeFireboltDamage":"TM_ReforgeFireboltProjectile")+".label")!.InnerText),"localized label "+lang+kind);}}
            finally{DirectXmlCrossRefLoader.Clear();XmlInheritance.Clear();}
        });
        yield return new("ReforgeFirebolt.FixtureLifetime.Contract",_=>LifetimeContract());
        yield return new("ReforgeFirebolt.FixtureLifetime.NativeTeardown",_=>{
            Check.Equal(true,active==null,"native controls start inactive");NativeTeardown(true);NativeTeardown(false);
            using(var hook=new Hook())NativeTeardown(false);
            Check.Equal(true,active==null,"native control scope disposes");AssertRegistered();
        });
        yield return new("ReforgeFirebolt.FixtureLifetime.Coexistence",f=>Coexistence(f));
    }
}
