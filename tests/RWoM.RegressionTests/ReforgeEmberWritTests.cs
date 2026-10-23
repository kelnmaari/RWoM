using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
using TorannMagic;
namespace RWoM.RegressionTests;
internal static class ReforgeEmberWritTests
{
    static Type T=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge.EmberWrit"),"Ember Writ primitive exists");
    static object? Call(string name,params object?[] args)=>T.GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,args);
    static bool Mark(World w,int rank=1,int doctrine=0,params Pawn[] targets)=>(bool)Call("TryMark",w.Caster,rank,doctrine,targets.Length==0?new[]{w.Target}:targets,Find.TickManager.TicksGame)!;
    static bool Hit(World w,Pawn? caster=null,float actual=1)=>(bool)Call("OnNativeFireHit",caster??w.Caster,w.Target,new DamageWorker.DamageResult{totalDamageDealt=actual},Find.TickManager.TicksGame)!;
    static Action<DamageInfo>? receiving;
    static bool Capture(DamageInfo dinfo,ref DamageWorker.DamageResult __result){receiving?.Invoke(dinfo);__result=new DamageWorker.DamageResult();return false;}
    public static IEnumerable<TestCase> Cases(){
        yield return new("ReforgeEmberWrit.PrimitiveBoundary",f=>{foreach(var n in new[]{"TryMark","OnNativeFireHit","Expose"})Check.NotNull(T.GetMethod(n,BindingFlags.Static|BindingFlags.NonPublic),n);});
        foreach(int rank in new[]{1,2,3})foreach(int doctrine in new[]{0,1,2,3})yield return new($"ReforgeEmberWrit.RankDuration.{rank}.{doctrine}",f=>Run(w=>{
            Check.Equal(true,Mark(w,rank,doctrine),"mark");int calls=0;receiving=d=>{calls++;Check.Equal((float)(4+4*rank),d.Amount,"rank damage");Check.Same(w.Caster,d.Instigator,"source");Check.Equal("TM_ReforgeEmberWritBurn",d.Def.defName,"owned burn");Check.Equal(false,Hit(w),"nested hit cannot consume again");};
            Set(Find.TickManager,"ticksGameInt",699+120*doctrine);Check.Equal(true,Hit(w),"before absolute expiry");Check.Equal(false,Hit(w),"only once");Check.Equal(1,calls,"one actual TakeDamage call");
            Check.Equal(true,Mark(w,rank,doctrine),"remark");Set(Find.TickManager,"ticksGameInt",1299+240*doctrine);Check.Equal(false,Hit(w),"expiry exclusive");
        }));
        yield return new("ReforgeEmberWrit.OwnershipZeroAndRecruitment",f=>Run(w=>{
            var other=w.Pawn(3,w.Caster.Faction,new(5,0,6));Check.Equal(true,Mark(w),"mark");Check.Equal(false,Hit(w,other),"wrong owner");foreach(float amount in new[]{0,-1,float.NaN,float.PositiveInfinity})Check.Equal(false,Hit(w,actual:amount),"invalid result");
            Set(w.Target,"factionInt",w.Caster.Faction);Check.Equal(false,Hit(w),"recruitment");Set(w.Target,"factionInt",w.Enemy);Check.Equal(true,Hit(w),"valid unconsumed mark");
        }));
        foreach(string bad in new[]{"rank","doctrine","duplicate","count","range","wall","dead","downed","unspawned","tick","overflow","empty","friendly","null"})yield return new("ReforgeEmberWrit.Reject."+bad,f=>Run(w=>{
            int rank=2,doctrine=0,tick=100;Pawn[] targets=[w.Target];switch(bad){case "rank":rank=4;break;case "doctrine":doctrine=4;break;case "duplicate":targets=[w.Target,w.Target];break;case "count":rank=1;targets=[w.Target,w.Pawn(4,w.Enemy,new(7,0,5))];break;case "range":targets=[w.Target,w.Pawn(4,w.Enemy,new(35,0,5))];break;case "wall":w.Wall();targets=[w.Target,w.Pawn(4,w.Enemy,new(10,0,5))];break;case "dead":Set(w.Target.health,"healthState",PawnHealthState.Dead);break;case "downed":Set(w.Target.health,"healthState",PawnHealthState.Down);break;case "unspawned":Set(w.Target,"mapIndexOrState",(sbyte)-1);break;case "tick":tick=99;break;case "overflow":tick=int.MaxValue;Set(Find.TickManager,"ticksGameInt",tick);break;case "empty":targets=[];break;case "friendly":Set(w.Target,"factionInt",w.Caster.Faction);break;case "null":targets=[w.Target,null!];break;}
            Check.Equal(false,(bool)Call("TryMark",w.Caster,rank,doctrine,targets,tick)!,"invalid batch");Check.Equal(false,Hit(w),"no partial mark");
        }));
        yield return new("ReforgeEmberWrit.SaveAbsenceAndReferences",f=>Run(w=>{
            Check.Equal(false,Save(f,w).Contains("TM_ReforgeEmberWrit"),"absent state");Mark(w);var xml=Save(f,w);Check.Equal(true,xml.Contains(w.Caster.GetUniqueLoadID()),"real caster reference");Load(f,w,xml);Check.Equal(true,Hit(w),"reference resolved after loading");Mark(w);Load(f,w,"<root><data/></root>");Check.Equal(false,Hit(w),"absence clears");
        }));
        yield return new("ReforgeEmberWrit.HitMayDownTarget",f=>Run(w=>{Mark(w);Set(w.Target.health,"healthState",PawnHealthState.Down);Check.Equal(true,Hit(w),"native hit may down living target before bonus");}));
        yield return new("ReforgeEmberWrit.MultipleCastersRefreshAndThrow",f=>Run(w=>{
            var other=w.Pawn(3,w.Caster.Faction,new(5,0,6));Mark(w,3,3);Mark(w,1,0);Check.Equal(true,(bool)Call("TryMark",other,2,0,new[]{w.Target},100)!,"independent source mark");int count=0;receiving=d=>{count++;Check.Equal(8f,d.Amount,"refresh replaces rank");Check.Equal(false,Hit(w,other),"synthetic recursion cannot consume other owner");throw new InvalidOperationException("fixture damage failure");};
            try{Hit(w);throw new Exception("expected callback failure");}catch(TargetInvocationException){ }receiving=d=>{count++;Check.Equal(12f,d.Amount,"other owner retained");};Check.Equal(false,Hit(w),"throw cannot retry");Check.Equal(true,Hit(w,other),"guard restored after throw");Check.Equal(2,count,"exactly two applications");
        }));
        yield return new("ReforgeEmberWrit.BatchCapsAndRangeEdge",f=>Run(w=>{
            for(int rank=1;rank<=3;rank++){var targets=Enumerable.Range(0,rank).Select(i=>w.Pawn(10+i,w.Enemy,new(6+i,0,6))).ToArray();Check.Equal(true,Mark(w,rank,0,targets),"rank target cap");}
            Set(w.Target,"positionInt",new IntVec3(31,0,5));Check.Equal(true,Mark(w),"26 inclusive");
        }));
        yield return new("ReforgeEmberWrit.SaveExpiryAndDeadSource",f=>Run(w=>{
            Mark(w);var xml=Save(f,w);Set(Find.TickManager,"ticksGameInt",700);Load(f,w,xml);Check.Equal(false,Hit(w),"load cannot refresh expiry");Set(Find.TickManager,"ticksGameInt",100);Load(f,w,xml);Set(w.Caster.health,"healthState",PawnHealthState.Dead);Check.Equal(false,Hit(w),"dead caster cannot proc");
        }));
        foreach(string bad in new[]{"duplicate","null","rank","expiry","schema","future","nested","nullRef","duplicateRef","nullMarks","missingRank","invalid"})yield return new("ReforgeEmberWrit.Corrupt."+bad,f=>Run(w=>{
            Mark(w);var doc=new System.Xml.XmlDocument();doc.LoadXml(Save(f,w));var node=doc.SelectSingleNode("/root/data/TM_ReforgeEmberWrit")!;var mark=node.SelectSingleNode("marks/li")!;
            switch(bad){case "duplicate":node.ParentNode!.AppendChild(node.CloneNode(true));break;case "null":node.RemoveAll();((System.Xml.XmlElement)node).SetAttribute("IsNull","True");break;case "rank":mark.SelectSingleNode("rank")!.InnerText="4";break;case "expiry":mark.SelectSingleNode("expiry")!.InnerText="2147483647";break;case "schema":node.SelectSingleNode("schema")!.InnerText="bad";break;case "future":node.SelectSingleNode("savedTick")!.InnerText="10000";mark.SelectSingleNode("expiry")!.InnerText="10600";break;case "nested":mark.SelectSingleNode("expiry")!.InnerXml="<v>700</v>";break;case "nullRef":mark.SelectSingleNode("caster")!.InnerText="null";break;case "duplicateRef":mark.ParentNode!.AppendChild(mark.CloneNode(true));break;case "nullMarks":((System.Xml.XmlElement)node.SelectSingleNode("marks")!).SetAttribute("IsNull","True");break;case "missingRank":mark.RemoveChild(mark.SelectSingleNode("rank")!);break;case "invalid":node.SelectSingleNode("invalid")!.InnerText="1";break;}
            Load(f,w,doc.OuterXml);Check.Equal(false,Hit(w),"corrupt disabled");Check.Equal(false,Mark(w),"corrupt not overwritten");Load(f,w,Save(f,w));Check.Equal(false,Mark(w),"diagnostic invalid survives resave");
        }));
        yield return new("ReforgeEmberWrit.NoClassicXpOrCosts",f=>Run(w=>{
            var magic=new MagicData{MagicUserXP=135};var comp=new CompAbilityUserMagic{parent=w.Caster};Set(comp,"magicData",magic);Set(w.Caster,"comps",new List<ThingComp>{comp});Mark(w);Hit(w);Check.Equal(135,magic.MagicUserXP,"no classic XP");Check.Same(magic,comp.MagicData,"no replacement of ability state");
            // No needs, mana tracker, cast pipeline or ability cooldown exists in this fixture;
            // both effects succeed without consulting or charging any of them.
        }));
        yield return new("ReforgeEmberWrit.PawnSaveHook",f=>{
            var t=Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge.EmberWritPawnSavePatch"),"save hook");var a=t.CustomAttributes.Single(a=>a.AttributeType.Name=="HarmonyPatch");Check.Equal(typeof(Pawn),a.ConstructorArguments[0].Value,"actual Pawn target");Check.Equal("ExposeData",a.ConstructorArguments[1].Value as string,"save lifecycle");
        });
        yield return new("ReforgeEmberWrit.OwnedDamageXmlInheritance",f=>{
            DirectXmlCrossRefLoader.Clear();XmlInheritance.Clear();try{
                var core=new System.Xml.XmlDocument();core.Load(Path.Combine(Path.GetDirectoryName(typeof(Pawn).Assembly.Location)!,"Data/Core/Defs/DamageDefs/Damages_Environmental.xml"));var own=new System.Xml.XmlDocument();own.Load(Path.Combine(f.Repository,"v1.7/Defs/DamageDefs/TM_ReforgeEmberWrit.xml"));
                XmlInheritance.TryRegister(core.SelectSingleNode("Defs/DamageDef[@Name='Flame']")!,null);var node=own.SelectSingleNode("Defs/DamageDef")!;XmlInheritance.TryRegister(node,null);XmlInheritance.Resolve();var resolved=XmlInheritance.GetResolvedNodeFor(node);
                Check.Equal("Burn",resolved["hediff"]!.InnerText,"native burn injury");Check.Equal("Heat",resolved["armorCategory"]!.InnerText,"heat armor");Check.Equal("DamageWorker_AddInjury",resolved["workerClass"]!.InnerText,"nonigniting worker");var d=DirectXmlToObject.ObjectFromXml<DamageDef>(node,true);Check.Equal(typeof(DamageWorker_AddInjury),d.workerClass,"actual Verse loaded worker");Check.Equal(true,d.Worker is DamageWorker_AddInjury,"actual worker instance");Check.Equal(0f,d.defaultArmorPenetration,"armor honored");
                foreach(string lang in new[]{"English","Russian","Ukrainian","ChineseSimplified","Spanish","Portuguese","PortugueseBrazilian"}){var x=new System.Xml.XmlDocument();x.Load(Path.Combine(f.Repository,"Languages",lang,"DefInjected/DamageDef/TM_ReforgeEmberWrit.xml"));Check.Equal(false,string.IsNullOrWhiteSpace(x.SelectSingleNode("LanguageData/TM_ReforgeEmberWritBurn.label")!.InnerText),"localized label "+lang);}
            }finally{DirectXmlCrossRefLoader.Clear();XmlInheritance.Clear();}
        });
        yield return new("ReforgeEmberWrit.UnresolvedReference",f=>Run(w=>{
            Mark(w);Load(f,w,Save(f,w),false);
            // A dangling real Scribe reference produces one engine load diagnostic.
            // It must not turn into repeated gameplay warnings or a usable mark.
            var problems=(List<string>)typeof(RuntimeLog).GetField("Problems",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
            Check.Equal(1,problems.Count,"one engine unresolved-reference warning");Check.Equal(true,problems[0].StartsWith("Could not resolve reference to object with loadID Thing_EmberPawn1 of type Verse.Pawn."),"expected engine diagnostic only");RuntimeLog.Clear();
            for(int i=0;i<3;i++){Check.Equal(false,Hit(w),"unresolved caster disabled");Check.Equal(false,Mark(w),"unresolved provenance cannot reset");}RuntimeLog.AssertClean();
        }));
    }
    public sealed class Envelope:IExposable {readonly World w;public Envelope(World world){w=world;}public void ExposeData()=>Call("Expose",w.Target);}
    static string Save(RuntimeFixture f,World w){string p=Path.Combine(f.WorkingDirectory,"save.xml");var e=new Envelope(w);try{Scribe.saver.InitSaving(p,"root");Scribe_Deep.Look(ref e,"data",w);Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(w.Caster,"caster");Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}return File.ReadAllText(p);}
    static void Load(RuntimeFixture f,World w,string xml,bool register=true){string p=Path.Combine(f.WorkingDirectory,"load.xml");File.WriteAllText(p,xml);Envelope? e=null;try{Scribe.loader.InitLoading(p);Scribe_Deep.Look(ref e,"data",w);var directory=typeof(CrossRefHandler).GetField("loadedObjectDirectory",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(Scribe.loader.crossRefs)!;if(register)directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory,[w.Caster]);Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}}
    static void Run(Action<World> action){var old=Current.Game;var oldDamageDefs=DefDatabase<DamageDef>.AllDefsListForReading.ToArray();using var hook=new Hook();try{receiving=null;action(new World());}finally{Current.Game=old;receiving=null;DefDatabase<DamageDef>.Clear();foreach(var d in oldDamageDefs)DefDatabase<DamageDef>.Add(d);}}
    public sealed class World{
        public Map Map;public Pawn Caster,Target;public Faction Enemy;
        public World(){var game=Blank<Game>();Current.Game=game;
            // Native stat finalization needs the current game's real scenario even
            // when an earlier headless UI fixture has left a root without windows.
            game.Scenario=NativeScenario();
            Set(game,"tickManager",new TickManager());Set(Find.TickManager,"ticksGameInt",100);Map=Blank<Map>();Map.info=new MapInfo{Size=new(40,1,40)};Set(game,"maps",new List<Map>{Map});Map.cellIndices=new CellIndices(Map);Map.thingGrid=new ThingGrid(Map);Map.edificeGrid=new EdificeGrid(Map);
            var own=new Faction{def=new FactionDef{defName="EmberOwn"}};Enemy=new Faction{def=new FactionDef{defName="EmberEnemy"}};Set(own,"relations",new List<FactionRelation>{new(){other=Enemy,kind=FactionRelationKind.Hostile}});Set(Enemy,"relations",new List<FactionRelation>{new(){other=own,kind=FactionRelationKind.Hostile}});Caster=Pawn(1,own,new(5,0,5));Target=Pawn(2,Enemy,new(6,0,5));
            DefDatabase<DamageDef>.Clear();DefDatabase<DamageDef>.Add(new DamageDef{defName="TM_ReforgeEmberWritBurn",workerClass=typeof(DamageWorker_AddInjury)});
        }
        public Pawn Pawn(int id,Faction faction,IntVec3 cell){var d=Blank<ThingDef>();d.defName="EmberPawn";d.category=ThingCategory.Pawn;d.size=new(1,1);d.race=new RaceProperties();var p=new Pawn{def=d,thingIDNumber=id,kindDef=new PawnKindDef()};p.mindState=new Verse.AI.Pawn_MindState(p);p.health=new Pawn_HealthTracker(p);Set(p,"factionInt",faction);Set(p,"mapIndexOrState",(sbyte)0);Set(p,"positionInt",cell);return p;}
        public void Wall(){var d=Blank<ThingDef>();d.size=new(1,1);d.fillPercent=1;d.blockLight=true;d.category=ThingCategory.Building;var wall=new Building{def=d};Set(wall,"positionInt",new IntVec3(8,0,5));Set(wall,"mapIndexOrState",(sbyte)0);Map.edificeGrid.Register(wall);}
    }
    static Scenario NativeScenario()
    {
        var scenario=new Scenario{name="Native combat fixture"};
        var player=new ScenPart_PlayerFaction{def=new ScenPartDef{defName="FixturePlayerFaction",scenPartClass=typeof(ScenPart_PlayerFaction)}};
        Set(player,"factionDef",new FactionDef{defName="FixturePlayer",isPlayer=true});
        var surface=new ScenPart_PlanetLayer{def=new ScenPartDef{defName="FixtureSurface",scenPartClass=typeof(ScenPart_PlanetLayer)},
            layer=new PlanetLayerDef{defName="FixtureSurface",layerType=typeof(SurfaceLayer)},settingsDef=new PlanetLayerSettingsDef{defName="FixtureSurface"},tag="Surface",hide=true};
        Set(scenario,"playerFaction",player);Set(scenario,"surfaceLayer",surface);
        return scenario;
    }
    sealed class Hook:IDisposable{readonly object harmony;readonly string id="ember.tests."+Guid.NewGuid();public Hook(){var asm=Assembly.Load("0Harmony");var ht=asm.GetType("HarmonyLib.Harmony")!;var hm=asm.GetType("HarmonyLib.HarmonyMethod")!;harmony=Activator.CreateInstance(ht,id)!;var prefix=Activator.CreateInstance(hm,typeof(ReforgeEmberWritTests).GetMethod("Capture",BindingFlags.Static|BindingFlags.NonPublic)!)!;ht.GetMethod("Patch")!.Invoke(harmony,[typeof(Thing).GetMethod("TakeDamage"),prefix,null,null,null]);}public void Dispose()=>harmony.GetType().GetMethod("UnpatchAll")!.Invoke(harmony,[id]);}
    static T Blank<T>()=>(T)RuntimeHelpers.GetUninitializedObject(typeof(T));static void Set(object o,string n,object v)=>FleshStatTests.Set(o,n,v);
}
