using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
using TorannMagic;
namespace RWoM.RegressionTests;
internal static class ReforgeFirebreakTests
{
    static Type T(string name) => Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + name), name);
    static object? Call(string name, params object?[] args) => T("FirebreakProtection").GetMethod(name, BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)!.Invoke(null,args);
    static bool Apply(World w, int rank, int doctrine, params IntVec3[] cells) => (bool)Call("TryApply", w.Pawn, rank, doctrine, cells, 100)!;
    static bool Protected(World w, IntVec3 c, int tick=100) => (bool)Call("IsProtected",w.Map,c,tick)!;
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeFirebreak.DurationOverlap", f => Run(w => {
            var c=new IntVec3(5,0,5);
            Check.Equal(true,Apply(w,1,0,c),"apply"); Check.Equal(true,Protected(w,c,459),"last protected tick");
            Check.Equal(false,Protected(w,c,460),"exclusive expiry");
            Check.Equal(true,Apply(w,3,3,c),"long protection"); Check.Equal(true,Apply(w,1,0,c),"overlap");
            Check.Equal(true,Protected(w,c,1179),"later expiry retained"); Check.Equal(false,Protected(w,c,1180),"doctrine expiry");
        }));
        foreach(var duration in new (int Rank,int Doctrine,int Ticks)[]{
            (1,0,360),(1,1,480),(1,2,600),(1,3,720),
            (2,0,540),(2,1,660),(2,2,780),(2,3,900),
            (3,0,720),(3,1,840),(3,2,960),(3,3,1080)})
            yield return new($"ReforgeFirebreak.ExactDuration.Rank{duration.Rank}.Doctrine{duration.Doctrine}",f=>Run(w=>{
                var c=w.Pawn.Position;Check.Equal(true,Apply(w,duration.Rank,duration.Doctrine,c),"apply duration table entry");
                Check.Equal(true,Protected(w,c,100+duration.Ticks-1),"last protected tick");
                Check.Equal(false,Protected(w,c,100+duration.Ticks),"exclusive expiry");
            }));
        foreach(var kind in new[]{"duplicate","diagonal","disconnected","cap","rank","doctrine","range","bounds","negative","stale","overflow","wall","dead","unspawned","empty"})
            yield return new("ReforgeFirebreak.Reject."+kind, f=>Run(w=>{
                var c=new IntVec3(5,0,5); var cells=new[]{c}; int rank=1, doctrine=0, tick=100;
                switch(kind){case "duplicate":cells=[c,c];break;case "diagonal":cells=[c,new(6,0,6)];break;case "disconnected":cells=[c,new(7,0,5)];break;case "cap":cells=[c,new(6,0,5),new(7,0,5),new(8,0,5)];break;case "rank":rank=0;break;case "doctrine":doctrine=4;break;case "range":cells=[new(30,0,5)];break;case "bounds":cells=[new(-1,0,0)];break;case "negative":tick=-1;break;case "stale":tick=99;break;case "overflow":tick=int.MaxValue;Set(Find.TickManager,"ticksGameInt",tick);break;case "empty":cells=[];break;case "unspawned":Set(w.Pawn,"mapIndexOrState",(sbyte)-1);break;case "dead":Set(w.Pawn.health,"healthState",PawnHealthState.Dead);break;case "wall":w.Wall();cells=[new(10,0,5)];break;}
                Check.Equal(false,(bool)Call("TryApply",w.Pawn,rank,doctrine,cells,tick)!,"invalid selection"); Check.Equal(false,Protected(w,c),"no partial zone");
            }));
        yield return new("ReforgeFirebreak.RankCapsRange",f=>Run(w=>{
            for(int rank=1;rank<=3;rank++)Check.Equal(true,Apply(w,rank,0,Enumerable.Range(0,rank*2+1).Select(i=>new IntVec3(5+i,0,5)).ToArray()),"rank cap");
            Check.Equal(true,Apply(w,1,0,new IntVec3(29,0,5)),"range 24 inclusive");
        }));
        yield return new("ReforgeFirebreak.Persistence",f=>Run(w=>{
            var c=new IntVec3(5,0,5);Apply(w,1,0,c); string xml=Save(f,w.Map);Load(f,w.Map,xml);
            Check.Equal(true,Protected(w,c,459),"saved absolute expiry");Check.Equal(false,Protected(w,c,460),"no reset");
            Apply(w,1,0,c);Load(f,w.Map,"<root><data/></root>");Check.Equal(false,Protected(w,c),"missing marker clears cache");
            Check.Equal(false,Save(f,w.Map).Contains("TM_ReforgeFirebreak"),"empty maps omit marker");
        }));
        foreach(string bad in new[]{"duplicate","null","expiry","cell","schema","future","nested","duplicateField","nullField","duplicateCell","missingField"})yield return new("ReforgeFirebreak.Corrupt."+bad,f=>Run(w=>{
            var c=new IntVec3(5,0,5);Apply(w,1,0,c);var doc=new System.Xml.XmlDocument();doc.LoadXml(Save(f,w.Map));var node=doc.SelectSingleNode("/root/data/TM_ReforgeFirebreak")!;
            switch(bad){case "duplicate":node.ParentNode!.AppendChild(node.CloneNode(true));break;case "null":node.RemoveAll();((System.Xml.XmlElement)node).SetAttribute("IsNull","True");break;case "expiry":node.SelectSingleNode("entries/li/expiry")!.InnerText="2147483647";break;case "cell":node.SelectSingleNode("entries/li/x")!.InnerText="-1";break;case "schema":node.SelectSingleNode("schema")!.InnerText="bad";break;case "future":node.SelectSingleNode("savedTick")!.InnerText="100000";node.SelectSingleNode("entries/li/expiry")!.InnerText="100360";break;case "nested":node.SelectSingleNode("entries/li/expiry")!.InnerXml="<v>460</v>";break;case "duplicateField":var x=node.SelectSingleNode("entries/li/x")!;x.ParentNode!.AppendChild(x.CloneNode(true));break;case "nullField":((System.Xml.XmlElement)node.SelectSingleNode("entries/li/x")!).SetAttribute("IsNull","True");break;case "duplicateCell":var li=node.SelectSingleNode("entries/li")!;li.ParentNode!.AppendChild(li.CloneNode(true));break;case "missingField":var expiry=node.SelectSingleNode("entries/li/expiry")!;expiry.ParentNode!.RemoveChild(expiry);break;}
            Load(f,w.Map,doc.OuterXml);Check.Equal(false,Protected(w,c),"corrupt disabled");Check.Equal(false,Apply(w,1,0,c),"cannot overwrite invalid state");Load(f,w.Map,Save(f,w.Map));Check.Equal(false,Apply(w,1,0,c),"invalid persists");
        }));
        yield return new("ReforgeFirebreak.NativeHooks",f=>Run(w=>{
            Check.Equal(typeof(bool),typeof(FireUtility).GetMethod("TryStartFireIn")!.ReturnType,"ground return");Check.Equal(5,typeof(FireUtility).GetMethod("TryStartFireIn")!.GetParameters().Length,"ground signature");
            Check.Equal(typeof(void),typeof(FireUtility).GetMethod("TryAttachFire")!.ReturnType,"attach return");
            using var patches=new Hooks();patches.Add(T("FirebreakStartFirePatch"));patches.Add(T("FirebreakAttachFirePatch"));
            var c=w.Pawn.Position;Apply(w,1,0,c);Check.Equal(false,FireUtility.TryStartFireIn(c,w.Map,1,null),"actual patched ground call");FireUtility.TryAttachFire(w.Pawn,1,null);
            var prefix=T("FirebreakStartFirePatch").GetMethod("Prefix",BindingFlags.Static|BindingFlags.NonPublic)!;
            Rand.PushState(31);float expected=Rand.Value;Rand.PopState();Rand.PushState(31);
            try {object?[] args=[new IntVec3(0,0,0),w.Map,false];Check.Equal(true,(bool)prefix.Invoke(null,args)!,"unprotected passes");Check.Equal(expected,Rand.Value,"prefix consumes no RNG");}finally{Rand.PopState();}
        }));
        foreach(string target in new[]{"unprotected","unspawned","null"})
            yield return new("ReforgeFirebreak.AttachPassThrough."+target,f=>Run(w=>{
                Thing? thing=w.Pawn;
                if(target=="unspawned")Set(w.Pawn,"mapIndexOrState",(sbyte)-1);
                if(target=="null")thing=null;
                var prefix=T("FirebreakAttachFirePatch").GetMethod("Prefix",BindingFlags.Static|BindingFlags.NonPublic)!;
                AssertPassThroughWithoutRandom(prefix,[thing]);
            }));
        foreach(string target in new[]{"unprotected","nullMap","outOfBounds"})
            yield return new("ReforgeFirebreak.GroundPassThrough."+target,f=>Run(w=>{
                var prefix=T("FirebreakStartFirePatch").GetMethod("Prefix",BindingFlags.Static|BindingFlags.NonPublic)!;
                object?[] args=[target=="outOfBounds"?new IntVec3(-1,0,0):w.Pawn.Position,target=="nullMap"?null:w.Map,true];
                AssertPassThroughWithoutRandom(prefix,args);
                Check.Equal(true,(bool)args[2]!,"pass-through preserves result slot");
            }));
        yield return new("ReforgeFirebreak.NativeDestroyWithHeadlessDespawnBoundary",f=>Run(w=>{
            // Fire.DeSpawn requires renderer, region and pathing systems absent in this harness.
            // Only DeSpawn is replaced; real Fire/AttachableThing/Thing.Destroy runs, including
            // native attachment removal. This is not a full rendered-map teardown test.
            var c=new IntVec3(6,0,5);var ground=w.Fire(c);var attached=w.Fire(c);var outside=w.Fire(new(9,0,5));
            var parent=new ThingWithComps{def=ground.def};var comp=new CompAttachBase{parent=parent};Set(parent,"comps",new List<ThingComp>{comp});Set(parent,"mapIndexOrState",(sbyte)0);Set(parent,"positionInt",c);w.Map.thingGrid.Register(parent);attached.AttachTo(parent);
            Check.Equal(false,Apply(w,1,0,c,c),"invalid batch");Check.Equal(false,ground.Destroyed,"invalid leaves fire");
            Check.Equal(true,Apply(w,1,0,c),"clear selected fires");Check.Equal(true,ground.Destroyed,"native ground destroy");Check.Equal(true,attached.Destroyed,"native attached destroy");
            Check.Equal(false,parent.HasAttachment(ground.def),"native attachment removal");Check.Equal(false,outside.Destroyed,"outside untouched");Check.Equal(1,c.GetThingList(w.Map).Count,"only parent remains");
        }));
        yield return new("ReforgeFirebreak.MapIdentityAndSaveHook",f=>Run(w=>{
            var c=new IntVec3(5,0,5);Apply(w,1,0,c);var other=Blank<Map>();other.info=new MapInfo{Size=new(40,1,40)};
            Check.Equal(false,(bool)Call("IsProtected",other,c,100)!,"same default ID does not share state");
            var hook=T("FirebreakMapSavePatch");Check.NotNull(hook.GetMethod("Postfix",BindingFlags.NonPublic|BindingFlags.Static),"postfix after mapInfo load");
            var attr=hook.CustomAttributes.Single(a=>a.AttributeType.Name=="HarmonyPatch");Check.Equal(typeof(Map),attr.ConstructorArguments[0].Value,"real map target");
        }));
        foreach(bool parentInside in new[]{true,false})yield return new("ReforgeFirebreak.MovedAttachment."+parentInside,f=>Run(w=>{
            var selected=new IntVec3(6,0,5);var outside=new IntVec3(9,0,5);var fire=w.Fire(parentInside?outside:selected);
            var parent=new ThingWithComps{def=fire.def};var comp=new CompAttachBase{parent=parent};Set(parent,"comps",new List<ThingComp>{comp});
            Set(parent,"mapIndexOrState",(sbyte)0);Set(parent,"positionInt",parentInside?selected:outside);w.Map.thingGrid.Register(parent);fire.AttachTo(parent);
            Check.Equal(true,Apply(w,1,0,selected),"apply before attachment CompTick");Check.Equal(parentInside,fire.Destroyed,"current parent cell controls teardown");
        }));
    }
    public sealed class Envelope:IExposable {readonly Map map;public Envelope(Map map){this.map=map;}public void ExposeData()=>Call("Expose",map);}
    static string Save(RuntimeFixture f,Map map){string path=Path.Combine(f.WorkingDirectory,"save.xml");var e=new Envelope(map);try{Scribe.saver.InitSaving(path,"root");Scribe_Deep.Look(ref e,"data",map);Scribe.saver.FinalizeSaving();}finally{Scribe.ForceStop();}return File.ReadAllText(path);}
    static void Load(RuntimeFixture f,Map map,string xml){string path=Path.Combine(f.WorkingDirectory,"load.xml");File.WriteAllText(path,xml);Envelope? e=null;try{Scribe.loader.InitLoading(path);Scribe_Deep.Look(ref e,"data",map);Scribe.loader.FinalizeLoading();}finally{Scribe.ForceStop();}}
    static void Run(Action<World> body){var old=Current.Game;try{body(new World());}finally{Current.Game=old;}}
    static void AssertPassThroughWithoutRandom(MethodInfo prefix,object?[] args)
    {
        // These assertions exercise the prefix boundary only. Native methods retain
        // their own null/invalid-input handling and any ordinary RNG consumption.
        Rand.PushState(73);float expected=Rand.Value;Rand.PopState();Rand.PushState(73);
        try{Check.Equal(true,(bool)prefix.Invoke(null,args)!,"original remains enabled");Check.Equal(expected,Rand.Value,"prefix consumes no RNG");}
        finally{Rand.PopState();}
    }
    sealed class World {
        public Map Map; public Pawn Pawn;
        public World(){var game=Blank<Game>();Current.Game=game;Set(game,"tickManager",new TickManager());Set(Find.TickManager,"ticksGameInt",100);Map=Blank<Map>();Map.info=new MapInfo{Size=new(40,1,40)};Set(game,"maps",new List<Map>{Map});Map.cellIndices=new CellIndices(Map);Map.thingGrid=new ThingGrid(Map);Map.edificeGrid=new EdificeGrid(Map);
            var def=Blank<ThingDef>();def.defName="FirebreakPawn";def.category=ThingCategory.Pawn;def.size=new(1,1);def.race=new RaceProperties();Pawn=new Pawn{def=def};Pawn.health=new Pawn_HealthTracker(Pawn);Set(Pawn,"mapIndexOrState",(sbyte)0);Set(Pawn,"positionInt",new IntVec3(5,0,5));}
        public void Wall(){var def=Blank<ThingDef>();def.size=new(1,1);def.fillPercent=1;def.blockLight=true;def.category=ThingCategory.Building;var wall=new Building{def=def};Set(wall,"positionInt",new IntVec3(7,0,5));Set(wall,"mapIndexOrState",(sbyte)0);Map.edificeGrid.Register(wall);}
        public Fire Fire(IntVec3 c){Map.reservationManager??=new Verse.AI.ReservationManager(Map);Map.physicalInteractionReservationManager??=new PhysicalInteractionReservationManager();if(Map.designationManager==null){Map.designationManager=Blank<DesignationManager>();Set(Map.designationManager,"thingDesignations",new Dictionary<Thing,List<Designation>>());}var def=Blank<ThingDef>();def.defName="HeadlessFire";def.destroyable=true;def.size=new(1,1);var fire=new HeadlessFire{def=def};Set(fire,"mapIndexOrState",(sbyte)0);Set(fire,"positionInt",c);Map.thingGrid.Register(fire);return fire;}
    }
    sealed class HeadlessFire:Fire {public override void DeSpawn(DestroyMode mode=DestroyMode.Vanish){Map.thingGrid.Deregister(this);Set(this,"mapIndexOrState",(sbyte)-1);}}
    sealed class Hooks:IDisposable{readonly Assembly asm=Assembly.Load("0Harmony");readonly object harmony;readonly string id="reforge.firebreak.tests."+Guid.NewGuid();public Hooks(){harmony=Activator.CreateInstance(asm.GetType("HarmonyLib.Harmony")!,id)!;}public void Add(Type t){var p=harmony.GetType().GetMethod("CreateClassProcessor")!.Invoke(harmony,[t])!;p.GetType().GetMethod("Patch")!.Invoke(p,null);}public void Dispose()=>harmony.GetType().GetMethod("UnpatchAll")!.Invoke(harmony,[id]);}
    static T Blank<T>()=>(T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    static void Set(object o,string n,object v)=>FleshStatTests.Set(o,n,v);
}
