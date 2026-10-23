using System.Reflection;
using RimWorld;
using Verse;
using Verse.AI;
namespace RWoM.RegressionTests;
internal static partial class ReforgePaidFireclawTests
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Type T(string n) => typeof(TorannMagic.MagicAbility).Assembly.GetType("TorannMagic.Reforge." + n)!;
    static object? Get(object o, string n) => o.GetType().GetProperty(n, Instance)!.GetValue(o);
    static void Set(object o, string n, object v) => typeof(ReforgeFireboltTests).GetMethod("Set", Static)!.Invoke(null, [o,n,v]);
    static readonly List<Projectile> Created = [];
    static Action<Projectile>? OnSpawn,OnLaunch,OnStamp,OnCandidate,BeforeDestroy;
    static Action? BeforeCreate,BeforeDebit;
    static Func<Projectile,bool>? OnIntercept;
    static bool WrongSpawnReturn;
    static int SpawnEntries,StampEntries,CreateEntries;
    static bool Spawn(Thing __instance, Map map)
    {
        if (__instance.GetType() != T("Projectile_Fireclaw")) return true;
        SpawnEntries++;
        __instance.thingIDNumber = 1500 + Created.Count; Set(__instance, "mapIndexOrState", (sbyte)0);
        map.thingGrid.Register(__instance); Created.Add((Projectile)__instance); OnSpawn?.Invoke((Projectile)__instance); return false;
    }
    static void Launched(Projectile __instance){if(__instance.GetType()==T("Projectile_Fireclaw"))OnLaunch?.Invoke(__instance);}
    static void Stamped(Projectile __instance,bool __result){StampEntries++;if(__result)OnStamp?.Invoke(__instance);}
    static void Candidate(object __instance){if(Get(__instance,"Candidate") is Projectile p&&p.GetType()==T("Projectile_Fireclaw"))OnCandidate?.Invoke(p);}
    static void Creating(ThingDef def){if(def.defName=="TM_ReforgeFireclawProjectile"){CreateEntries++;BeforeCreate?.Invoke();}}
    static void Debit()=>BeforeDebit?.Invoke();
    static void Destroying(Thing __instance){if(__instance is Projectile p&&p.GetType()==T("Projectile_Fireclaw"))BeforeDestroy?.Invoke(p);}
    static void SpawnReturned(Thing newThing,ref Thing __result){if(WrongSpawnReturn&&newThing.GetType()==T("Projectile_Fireclaw"))__result=null!;}
    static bool Intercept(Projectile projectile,ref bool __result){if(OnIntercept==null)return true;__result=OnIntercept(projectile);return false;}
    sealed class Hooks : IDisposable
    {
        readonly IDisposable paid = (IDisposable)Activator.CreateInstance(typeof(ReforgePaidFireballTests).GetNestedType("Hooks", BindingFlags.NonPublic)!, true)!;
        readonly object h; readonly Type ht; readonly string id = "paid.fireclaw." + Guid.NewGuid();
        internal Hooks()
        {
            ht=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;h=Activator.CreateInstance(ht,id)!;
            Patch(typeof(Thing).GetMethod("SpawnSetup")!,nameof(Spawn));
            Patch(typeof(Projectile).GetMethods().Single(m=>m.Name=="Launch"&&m.GetParameters().Length==8),nameof(Launched),true);
            var stamp=T("Projectile_Fireclaw").GetMethod("TryStampPaid",Instance);if(stamp!=null)Patch(stamp,nameof(Stamped),true);
            Patch(T("FireballPreparationState").GetMethod("RecordCandidate",Instance)!,nameof(Candidate),true);
            Patch(typeof(ThingMaker).GetMethod("MakeThing")!,nameof(Creating));
            Patch(T("NativeManaPayment").GetMethod("TryDebit",Instance)!,nameof(Debit));
            Patch(typeof(GenSpawn).GetMethods().Single(m=>m.Name=="Spawn"&&m.GetParameters().Length==7),nameof(SpawnReturned),true);
            var cleanup=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgePaidFireclawTests).GetMethod(nameof(Destroying),Static)!)!;
            cleanup.GetType().GetField("priority")!.SetValue(cleanup,800);ht.GetMethod("Patch")!.Invoke(h,[typeof(Thing).GetMethod("Destroy"),cleanup,null,null,null]);
            Patch(typeof(CompProjectileInterceptor).GetMethod("CheckIntercept")!,nameof(Intercept));
        }
        void Patch(MethodBase target,string name,bool after=false)
        {var hm=Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!,typeof(ReforgePaidFireclawTests).GetMethod(name,Static)!)!;ht.GetMethod("Patch")!.Invoke(h,[target,after?null:hm,after?hm:null,null,null]);}
        public void Dispose(){ht.GetMethod("UnpatchAll")!.Invoke(h,[id]);paid.Dispose();OnSpawn=OnLaunch=OnStamp=OnCandidate=BeforeDestroy=null;BeforeCreate=BeforeDebit=null;OnIntercept=null;WrongSpawnReturn=false;}
    }
    public sealed class World : ReforgePreparedCastContractTests.IWorld
    {
        internal readonly ReforgeFireclawNativeTests.World Native;
        internal readonly ReforgePaidFireballTests.World Shared;
        internal World(ReforgeFireclawNativeTests.World native, RuntimeFixture f)
        {
            Native=native; Shared=new(native.Base,f,0);native.Map.listerThings=new ListerThings(ListerThingsUse.Global,null);
            native.Map.coverGrid=new CoverGrid(native.Map);native.Map.gasGrid=new GasGrid(native.Map);native.ProjectileDef.drawerType=DrawerType.RealtimeOnly;
            Check.Equal(0,native.Map.listerThings.ThingsInGroup(ThingRequestGroup.ProjectileInterceptor).Count,"fresh native interceptor group isolated from prior scope");
            var path=Path.Combine(f.Repository,"v1.7/Defs/JobDefs/TM_ReforgeFireclaw.xml");
            if(File.Exists(path)){var doc=new System.Xml.XmlDocument();doc.Load(path);DefDatabase<JobDef>.Add(DirectXmlToObject.ObjectFromXml<JobDef>(doc.SelectSingleNode("Defs/JobDef")!,false));}
        }
        public Pawn Pawn=>Shared.Pawn;public Pawn Target=>Shared.Target;public TorannMagic.Need_Mana Mana=>Shared.Mana;
        public JobDriver Driver=>Shared.Driver;public object Archive=>Shared.Archive;public object? Pending=>Shared.Pending;public object? Receipt=>Shared.Receipt;
        public IReadOnlyList<Projectile> Created=>ReforgePaidFireclawTests.Created;
        public bool Begin()=>BeginClaw();
        internal bool BeginClaw(long generation=1,long sequence=1,LocalTargetInfo? target=null)
            =>(bool?)T("PaidFireballCast").GetMethod("BeginFireclaw",Static)?.Invoke(null,[Pawn,target??new LocalTargetInfo(Target),generation,sequence,Native.Base.Registry,"Reforge",Native.Base.Selectors])??false;
        public void Tick(int tick)=>Shared.Tick(tick);
        public void MoveTargetOutOfRange()=>Set(Target,"positionInt",new IntVec3(39,0,39));
        public void Wall()=>Shared.W.W.Wall();
        internal bool Rebind(bool claw=true,long generation=1)=>(bool)T("PaidFireballCast").GetMethod(claw?"RebindFireclaw":"Rebind",Static)!.Invoke(null,[Driver,generation,Native.Base.Registry,"Reforge",Native.Base.Selectors])!;
        internal void Roof(bool? thick)
        {var cells=new RoofDef[Native.Map.Size.x*Native.Map.Size.z];if(thick.HasValue)cells[Native.Map.cellIndices.CellToIndex(Target.Position)]=new RoofDef{defName="PaidClawRoof",isThickRoof=thick.Value};Set(Native.Map.roofGrid,"roofGrid",cells);}
    }
    static void Run(RuntimeFixture f, Action<World> body, int core=3)
    {
        var needs=DefDatabase<NeedDef>.AllDefsListForReading.ToArray();var jobs=DefDatabase<JobDef>.AllDefsListForReading.ToArray();
        try{ReforgeFireclawNativeTests.Run(native=>{using var hooks=new Hooks();Created.Clear();Balls.Clear();SpawnEntries=StampEntries=CreateEntries=0;body(new World(native,f));},core);}
        finally{DefDatabase<NeedDef>.Clear();foreach(var d in needs)DefDatabase<NeedDef>.Add(d);DefDatabase<JobDef>.Clear();foreach(var d in jobs)DefDatabase<JobDef>.Add(d);}
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgePaidFireclaw.Admission",f=>Run(f,w=>{Check.Equal(true,w.Begin(),"trusted mastered alternate enters shared lane");Check.Equal("TM_ReforgeFireclaw",w.Driver.job.def.defName,"exact alternate job");Check.Equal(1f,w.Mana.CurLevel,"preparation unpaid");}));
        yield return new("ReforgePaidFireclaw.SharedPreparation",f=>Run(f,w=>{Check.Equal(true,w.Begin(),"alternate begins");var pending=w.Pending;Check.Equal(false,w.Shared.Begin(2),"Fireball cannot retire legitimate alternate peer");Check.Same(pending!,w.Pending!,"same pending owner");Check.Equal("Preparing",Get(w.Pending!,"Status")!.ToString(),"peer remains preparing");}));
        yield return new("ReforgePaidFireclaw.NativeDelay60",f=>Run(f,w=>ReforgePreparedCastContractTests.NativeDelay(w,false,new(60,159,160,.98333335f,.5f,56,1360,"no early debit at elapsed59","visible progress never completes at elapsed59","paid at elapsed60","1200 ticks from paid launch",ProjectileHitFlags.None))));
        foreach(var test in PreparationCases())yield return test;
        foreach(var test in WireCases())yield return test;
        foreach(var test in DispatchCases())yield return test;
        foreach(var test in FlightCases())yield return test;
    }
}
