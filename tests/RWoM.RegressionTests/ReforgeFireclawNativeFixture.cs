using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
namespace RWoM.RegressionTests;
internal static partial class ReforgeFireclawNativeTests
{
    static Type T(string n)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Call(string t,string n,params object?[] args)=>T(t).GetMethod(n,BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)!.Invoke(null,args);
    static object? Helper(string n,params object?[] args)=>typeof(ReforgeFireboltTests).GetMethod(n,BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,args);
    static void Set(object o,string n,object v)=>Helper("Set",o,n,v);
    static X Blank<X>()=>(X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    static readonly List<(Thing Target,DamageInfo Info)> Hits=[];
    static readonly List<Explosion> Created=[];
    static readonly List<Thing> Controllers=[];
    static Action<Thing,DamageInfo>? Pre,Post;
    static Action<Explosion>? OnSpawn,OnStart;
    static Action<Explosion>? OnNativeCell;
    static bool inNativeCellProbe;
    static void NativeCellProbe(Explosion explosion){if(inNativeCellProbe||OnNativeCell==null)return;inNativeCellProbe=true;try{OnNativeCell(explosion);}finally{inNativeCellProbe=false;}}
    static Action? OnClamor;
    static float Actual=1;
    static bool Absorb,Throw,ThrowDestroy,NativeBuildings,ForceIgnition,UseSymbiosis; static int DestroyCalls; static float? FinalReceipt;
    static int nextId,FireCalls,Starts,RoofDrops;
    static bool RoofDrop(){RoofDrops++;return false;}
    static void Receipt(DamageInfo dinfo,ref DamageWorker.DamageResult __result){if(dinfo.Def.defName=="TM_ReforgeFireclawDamage"&&FinalReceipt.HasValue)__result=new(){totalDamageDealt=FinalReceipt.Value};}
    sealed class HitPointBuilding:Building{public override int HitPoints{get;set;}}
    static bool Chance(float __0,ref bool __result){if(ForceIgnition&&__0>0f&&__0<=.100001f){__result=true;return false;}return true;}
    static bool Skill(ref int __result){__result=0;return false;}
    static bool Quiet()=>false;
    static bool Clamor(){OnClamor?.Invoke();return false;}
    static bool Destroy(Thing __instance){if(__instance is Explosion){DestroyCalls++;if(ThrowDestroy)throw new InvalidOperationException("cleanup fault");}if(__instance.GetType()==T("Projectile_Fireclaw")||__instance.GetType()==T("FireclawController")||__instance is Explosion){Set(__instance,"mapIndexOrState",(sbyte)-2);return false;}return true;}
    static bool Make(ThingDef def,ref Thing __result){if(def.defName!="TM_ReforgeFireclawExplosion"&&def.defName!="TM_ReforgeFireclawController")return true;__result=(Thing)Activator.CreateInstance(def.thingClass)!;__result.def=def;__result.thingIDNumber=++nextId;if(__result is Explosion e)Created.Add(e);else Controllers.Add(__result);return false;}
    static bool Spawn(Thing newThing,IntVec3 loc,Map map,ref Thing __result){if(newThing.GetType()!=T("FireclawController")&&newThing is not Explosion)return true;Set(newThing,"positionInt",loc);Set(newThing,"mapIndexOrState",(sbyte)0);if(newThing is Explosion e){Set(e,"cellsToAffect",new List<IntVec3>());Set(e,"damagedThings",new List<Thing>());Set(e,"addedCellsAffectedOnlyByDamage",new HashSet<IntVec3>());e.doVisualEffects=e.doSoundEffects=false;OnSpawn?.Invoke(e);}__result=newThing;return false;}
    static bool ExplosionStart(Explosion explosion){Starts++;OnStart?.Invoke(explosion);return false;}
    static bool Fire(ref bool __result){FireCalls++;__result=false;return false;}
    static bool Injury(DamageInfo dinfo,Thing thing,ref DamageWorker.DamageResult __result){Hits.Add((thing,dinfo));if(NativeBuildings&&thing is Building)return true;if(Throw)throw new InvalidOperationException("fixture injury fault");__result=new(){totalDamageDealt=Actual};return false;}
    static bool Before(Pawn __instance,ref DamageInfo dinfo,out bool absorbed){var copy=dinfo;Pre?.Invoke(__instance,copy);if(UseSymbiosis){TorannMagicMod.PreApplyDamage_Patch.Prefix(__instance.health,__instance,ref dinfo,out absorbed);return false;}absorbed=Absorb;return false;}
    static bool After(Pawn __instance,DamageInfo dinfo){Post?.Invoke(__instance,dinfo);return false;}
    static bool NotFlammable(ref bool __result){__result=false;return false;}
    // Native geometry uses this headless walkability seam; actual edifice shielding/LOS remains native.
    static bool Walk(IntVec3 c,Map map,ref bool __result){__result=c.InBounds(map)&&(c.GetEdifice(map)==null||c.GetEdifice(map) is Building_Door {Open:true});return false;}
    sealed class Hook:IDisposable{
        readonly object harmony;readonly Type ht,hm;readonly string id="fireclaw.tests."+Guid.NewGuid();
        internal Hook(){var a=Assembly.Load("0Harmony");ht=a.GetType("HarmonyLib.Harmony")!;hm=a.GetType("HarmonyLib.HarmonyMethod")!;harmony=Activator.CreateInstance(ht,id)!;
            Patch(T("DamageWorker_Fireclaw").GetMethod("ExplosionAffectCell")!,nameof(NativeCellProbe));OnNativeCell=null;inNativeCellProbe=false;
            Patch(typeof(RoofCollapserImmediate).GetMethods().Single(m=>m.Name=="DropRoofInCells"&&m.GetParameters()[0].ParameterType==typeof(IntVec3)),nameof(RoofDrop));
            PatchClass(T("FireclawDamageInvocationPatch"));PatchClass(typeof(TorannMagicMod.SpellDamageCombatLog_Patch));PatchClass(typeof(TorannMagic.FleshDevelopment.FleshDamageResultPatch));
            var rp=Activator.CreateInstance(hm,typeof(ReforgeFireclawNativeTests).GetMethod(nameof(Receipt),BindingFlags.Static|BindingFlags.NonPublic)!)!;ht.GetMethod("Patch")!.Invoke(harmony,[typeof(Thing).GetMethod("TakeDamage"),null,rp,null,null]);
            Patch(typeof(BuildableDef).GetConstructor(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,null,Type.EmptyTypes,null)!,nameof(Quiet));
            Patch(typeof(GenClamor).GetMethod("DoClamor",[typeof(Thing),typeof(float),typeof(ClamorDef)])!,nameof(Clamor));Patch(typeof(Thing).GetMethod("Destroy")!,nameof(Destroy));
            Patch(typeof(ThingMaker).GetMethod("MakeThing")!,nameof(Make));Patch(typeof(GenSpawn).GetMethods().Single(m=>m.Name=="Spawn"&&m.GetParameters().Length==4&&m.GetParameters()[0].ParameterType==typeof(Thing)),nameof(Spawn));
            Patch(typeof(TM_Calc).GetMethod("GetSkillVersatilityLevel")!,nameof(Skill));Patch(typeof(TM_Action).GetMethod("DisplayShield")!,nameof(Quiet));Patch(typeof(TM_Action).GetMethod("DisplayShieldHit")!,nameof(Quiet));Patch(typeof(Rand).GetMethod("Chance")!,nameof(Chance));Patch(typeof(ImpactSoundUtility).GetMethod("PlayImpactSound")!,nameof(Quiet));Patch(typeof(Building).GetMethod("PostApplyDamage")!,nameof(Quiet));Patch(typeof(SnowGrid).GetMethod("AddDepth")!,nameof(Quiet));Patch(typeof(BattleLog).GetMethod("Add")!,nameof(Quiet));Patch(typeof(DamageWorker).GetMethod("ExplosionStart")!,nameof(ExplosionStart));Patch(typeof(RegionTraverser).GetMethods().Single(m=>m.Name=="BreadthFirstTraverse"&&m.GetParameters()[0].ParameterType==typeof(IntVec3)),nameof(Quiet));
            Patch(typeof(FireUtility).GetMethod("TryStartFireIn",[typeof(IntVec3),typeof(Map),typeof(float),typeof(Thing),typeof(SimpleCurve)])!,nameof(Fire));
            Patch(typeof(DamageWorker_AddInjury).GetMethod("Apply")!,nameof(Injury));Patch(typeof(Pawn).GetMethod("PreApplyDamage")!,nameof(Before));Patch(typeof(Pawn).GetMethod("PostApplyDamage")!,nameof(After));Patch(typeof(Thing).GetProperty("FlammableNow")!.GetMethod!,nameof(NotFlammable));
            Patch(typeof(GenGrid).GetMethod("Walkable",[typeof(IntVec3),typeof(Map)])!,nameof(Walk));
        }
        void PatchClass(Type type){var processor=ht.GetMethod("CreateClassProcessor")!.Invoke(harmony,[type])!;processor.GetType().GetMethod("Patch")!.Invoke(processor,null);}
        void Patch(MethodBase target,string name){var patch=Activator.CreateInstance(hm,typeof(ReforgeFireclawNativeTests).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic)!)!;ht.GetMethod("Patch")!.Invoke(harmony,[target,patch,null,null,null]);}
        public void Dispose()=>ht.GetMethod("UnpatchAll")!.Invoke(harmony,[id]);
    }
    internal sealed class World{
        internal readonly ReforgeFireboltTests.World Base;
        internal Pawn Caster=>Base.Caster;internal Pawn Target=>Base.Target;internal Map Map=>Base.W.Map;
        internal readonly Projectile Ball;internal readonly DamageDef Damage;internal readonly ThingDef ProjectileDef,ExplosionDef;
        internal World(int core,int passive){Base=new(0,passive);Set(Current.Game,"uniqueIDsManager",new UniqueIDsManager());Set(Current.Game,"battleLog",new BattleLog());Set(Find.TickManager,"gameStartAbsTick",1);Set(Find.FactionManager,"ofPlayer",new Faction { def=new FactionDef { isPlayer=true } });for(int i=0;i<core;i++)Check.Equal(true,(bool)Base.Ledger.GetType().GetMethod("PurchaseRank")!.Invoke(Base.Ledger,["InnerFire","Core2",false])!,"Core2 purchase");
            Map.snowGrid=new SnowGrid(Map);Map.terrainGrid=new TerrainGrid(Map);var terrain=Blank<TerrainDef>();terrain.defName="HeadlessGround";terrain.passability=Traversability.Standable;var grid=Enumerable.Repeat(terrain,1600).ToArray();Set(Map.terrainGrid,"topGrid",grid);
            Damage=new(){defName="TM_ReforgeFireclawDamage",workerClass=T("DamageWorker_Fireclaw"),isExplosive=true};DefDatabase<DamageDef>.Add(Damage);
            ProjectileDef=Blank<ThingDef>();ProjectileDef.defName="TM_ReforgeFireclawProjectile";ProjectileDef.thingClass=T("Projectile_Fireclaw");ProjectileDef.category=ThingCategory.Projectile;ProjectileDef.size=new(1,1);ProjectileDef.comps=[];ProjectileDef.projectile=new(){damageDef=Damage,speed=200,flyOverhead=true};DefDatabase<ThingDef>.Add(ProjectileDef);
            ExplosionDef=Blank<ThingDef>();ExplosionDef.defName="TM_ReforgeFireclawExplosion";ExplosionDef.thingClass=T("Explosion_Fireclaw");ExplosionDef.size=new(1,1);ExplosionDef.category=ThingCategory.Ethereal;ExplosionDef.comps=[];DefDatabase<ThingDef>.Add(ExplosionDef);
            var controller=Blank<ThingDef>();controller.defName="TM_ReforgeFireclawController";controller.thingClass=T("FireclawController");controller.category=ThingCategory.Ethereal;controller.size=new(1,1);controller.comps=[];DefDatabase<ThingDef>.Add(controller);
            Map.roofGrid=new RoofGrid(Map);RoofDrops=0;Ball=NewBall(901);
        }
        internal Projectile NewBall(int id){var p=(Projectile)Activator.CreateInstance(T("Projectile_Fireclaw"))!;p.def=ProjectileDef;p.thingIDNumber=id;Set(p,"launcher",Caster);Set(p,"positionInt",Target.Position);Set(p,"mapIndexOrState",(sbyte)0);p.Launch(Caster,Caster.Position.ToVector3Shifted(),Target,Target,ProjectileHitFlags.IntendedTarget|ProjectileHitFlags.NonTargetPawns|ProjectileHitFlags.NonTargetWorld);return p;}
        internal bool Stamp(Projectile? p=null)=>(bool)Call("FireclawLaunchAuthority","TryStamp",p??Ball,Caster,Base.Registry,"Reforge",Base.Selectors)!;
        internal void Impact(bool shield=false,Projectile? p=null)=>T("Projectile_Fireclaw").GetMethod("Impact",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(p??Ball,[null,shield]);
        internal Thing Emit(){Check.Equal(true,Stamp(),"stamp");Impact();return Controllers.Single();}
        internal void Round(Thing controller,int tick){Set(Find.TickManager,"ticksGameInt",tick);T("FireclawController").GetMethod("Tick",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(controller,null);}
        internal void Mark(Pawn? p=null,int rank=3)=>Check.Equal(true,(bool)Call("EmberWrit","TryMark",Caster,rank,0,new[]{p??Target},100)!,"mark");
        internal void Tick(Explosion e,int tick){Set(Find.TickManager,"ticksGameInt",tick);T("Explosion_Fireclaw").GetMethod("Tick",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(e,null);}
        internal void Cell(Explosion e,IntVec3 cell,List<Thing>? damaged=null)=>Damage.Worker.ExplosionAffectCell(e,cell,damaged??new(),null,false);
    }
    internal static void Run(Action<World> body,int core=3,int passive=0){var game=Current.Game;var dd=DefDatabase<DamageDef>.AllDefsListForReading.ToArray();var td=DefDatabase<ThingDef>.AllDefsListForReading.ToArray();var culture=System.Globalization.CultureInfo.CurrentCulture;
        try{CultureInfoUtility.EnsureEnglish();Helper("InitializeClamor");Hits.Clear();Created.Clear();Controllers.Clear();Pre=Post=null;OnSpawn=OnStart=null;OnClamor=null;Actual=1;Absorb=Throw=ThrowDestroy=NativeBuildings=ForceIgnition=UseSymbiosis=false;DestroyCalls=0;FinalReceipt=null;nextId=1000;FireCalls=Starts=0;using var hook=new Hook();body(new World(core,passive));}
        finally{Current.Game=game;System.Globalization.CultureInfo.CurrentCulture=culture;DefDatabase<DamageDef>.Clear();foreach(var d in dd)DefDatabase<DamageDef>.Add(d);DefDatabase<ThingDef>.Clear();foreach(var d in td)DefDatabase<ThingDef>.Add(d);}}
    public sealed class Envelope:IExposable{readonly Thing thing;public Envelope(Thing t){thing=t;}public void ExposeData()=>thing.ExposeData();}
    static string Save(RuntimeFixture f,World w,Thing t){var e=new Envelope(t);var path=Path.Combine(f.WorkingDirectory,"fireclaw-save.xml");try{Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref e,"data",t);foreach(var pawn in new[]{w.Caster,w.Target})Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(pawn,"pawn");Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}return File.ReadAllText(path);}
    static void Load(RuntimeFixture f,World w,Thing t,string xml){var path=Path.Combine(f.WorkingDirectory,"fireclaw-load.xml");File.WriteAllText(path,xml);Envelope? e=null;try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref e,"data",t);var dir=typeof(CrossRefHandler).GetField("loadedObjectDirectory",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(Scribe.loader.crossRefs)!;foreach(var pawn in new[]{w.Caster,w.Target})dir.GetType().GetMethod("RegisterLoaded")!.Invoke(dir,[pawn]);Scribe.loader.FinalizeLoading();Set(t,"mapIndexOrState",(sbyte)0);}finally{Scribe.ForceStop();}}
    static int CountNodes(string xml,string path){var d=new XmlDocument();d.LoadXml(xml);return d.SelectNodes(path)!.Count;}
}
