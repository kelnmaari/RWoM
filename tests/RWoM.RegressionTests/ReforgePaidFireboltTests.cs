using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI;
namespace RWoM.RegressionTests;
internal static class ReforgePaidFireboltTests
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Type T(string name) => Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + name), name);
    static object? Call(string type, string method, params object?[] args) => Check.NotNull(T(type).GetMethod(method, Static), method).Invoke(null, args);
    static object? Get(object value, string name) => value.GetType().GetProperty(name, Instance)!.GetValue(value);
    static void Set(object value, string name, object? field) => FleshStatTests.Set(value, name, field!);
    static X Blank<X>() => (X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    static List<Toil> Toils(JobDriver driver) => (List<Toil>)typeof(JobDriver).GetField("toils", Instance)!.GetValue(driver)!;
    static void StripGraphics(JobDriver driver) { foreach (var toil in Toils(driver)) { toil.preTickActions?.Clear(); toil.preTickIntervalActions?.Clear(); } }
    public sealed class World
    {
        public readonly ReforgeFireboltTests.World W;
        public Pawn Pawn => W.Caster;
        public Pawn Target => W.Target;
        public readonly Need_Mana Mana;
        public JobDriver Driver => Pawn.jobs.curDriver;
        public object Archive => Call("PawnCareerRepository", "TryGet", Pawn)!;
        public object? Pending => Get(Archive, "FireboltPreparation");
        public object? Receipt => Get(Archive, "FireboltCast");
        public World(ReforgeFireboltTests.World w, RuntimeFixture fixture)
        {
            W = w; Set(Current.Game, "uniqueIDsManager", new UniqueIDsManager()); W.W.Map.uniqueID = 11;
            Pawn.jobs = new Pawn_JobTracker(Pawn); Pawn.stances = new Pawn_StanceTracker(Pawn); Pawn.pather = new Pawn_PathFollower(Pawn);
            Pawn.rotationTracker = new Pawn_RotationTracker(Pawn); Pawn.carryTracker = new Pawn_CarryTracker(Pawn);
            Pawn.ageTracker = new Pawn_AgeTracker(Pawn); Set(Pawn.ageTracker, "ageBiologicalTicksInt", 20L * 3600000L);
            Pawn.needs = Blank<Pawn_NeedsTracker>(); Set(Pawn.needs, "pawn", Pawn); Set(Pawn.needs, "needs", new List<Need>());
            Mana = Blank<Need_Mana>(); Set(Mana, "pawn", Pawn); Mana.def = DefDatabase<NeedDef>.GetNamedSilentFail("TM_Mana");
            if (Mana.def == null) { Mana.def = new NeedDef { defName = "TM_Mana" }; DefDatabase<NeedDef>.Add(Mana.def); }
            Pawn.needs.AllNeeds.Add(Mana); var comp = new CompAbilityUserMagic { parent = Pawn, maxMP = 1 };
            Set(comp, "magicData", new MagicData { MagicUserXP = 135 }); Set(Pawn, "comps", new List<ThingComp> { comp }); TM_Calc.InvalidateCompCache(Pawn); Mana.CurLevel = 1;
            string jobXml = Path.Combine(fixture.Repository, "v1.7/Defs/JobDefs/TM_ReforgeFirebolt.xml");
            if (File.Exists(jobXml)) { var x = new XmlDocument(); x.Load(jobXml); var def = DirectXmlToObject.ObjectFromXml<JobDef>(x.SelectSingleNode("Defs/JobDef")!, false); DefDatabase<JobDef>.Add(def); }
        }
        public bool Begin(long generation = 1, long sequence = 1, Thing? target = null, string mode = "Reforge")
        {
            bool result = (bool)Call("PaidFireboltCast", "Begin", Pawn, target ?? Target, generation, sequence, W.Registry, mode, W.Selectors)!;
            return result;
        }
        public void Tick(int tick) { Set(Find.TickManager, "ticksGameInt", tick); Driver?.DriverTick(); }
    }
    static readonly List<Projectile> Created = [];
    static Action<Projectile>? OnSpawn, OnLaunch, OnStamp, OnDestroy, BeforeDestroy;
    static Action<Pawn_JobTracker>? OnStarted;
    static Action<Job>? BeforeStart;
    static Action? BeforeCreate, BeforeDebit;
    static Action<Projectile>? OnCandidate;
    static int CreationAttempts;
    static bool UnexpectedSpawnReturn;
    static bool SpawnSetup(Thing __instance, Map map)
    {
        if (__instance.GetType() != T("Projectile_Firebolt")) return true;
        __instance.thingIDNumber = 1000 + Created.Count; Set(__instance, "mapIndexOrState", (sbyte)map.Index); map.thingGrid.Register(__instance);
        Created.Add((Projectile)__instance); OnSpawn?.Invoke((Projectile)__instance); return false;
    }
    static void Launched(Projectile __instance) { if (__instance.GetType() == T("Projectile_Firebolt")) OnLaunch?.Invoke(__instance); }
    static void Stamped(Projectile __instance, bool __result) { if (__result) OnStamp?.Invoke(__instance); }
    static void Destroyed(Thing __instance) { if (__instance is Projectile p && __instance.GetType() == T("Projectile_Firebolt")) OnDestroy?.Invoke(p); }
    static void Destroying(Thing __instance) { if (__instance is Projectile p && __instance.GetType() == T("Projectile_Firebolt")) BeforeDestroy?.Invoke(p); }
    static void Started(Pawn_JobTracker __instance) => OnStarted?.Invoke(__instance);
    static void Starting(Job newJob) => BeforeStart?.Invoke(newJob);
    static void Creating(ThingDef def) { if (def.defName == "TM_ReforgeFireboltProjectile") { CreationAttempts++; BeforeCreate?.Invoke(); } }
    static void Candidate(object __instance) { if (Get(__instance, "Candidate") is Projectile p) OnCandidate?.Invoke(p); }
    static void Debit() => BeforeDebit?.Invoke();
    static void SpawnReturned(Thing newThing, ref Thing __result) { if (UnexpectedSpawnReturn && newThing.GetType() == T("Projectile_Firebolt")) __result = null!; }
    static bool Quiet() => false;
    static bool End(Pawn_JobTracker __instance, JobCondition condition)
    {
        __instance.curDriver.ended = true; __instance.curDriver.Cleanup(condition); Set(__instance, "curDriver", null); Set(__instance, "curJob", null); return false;
    }
    sealed class Hooks : IDisposable
    {
        readonly object h; readonly Type ht; readonly string id = "paid.firebolt." + Guid.NewGuid();
        public Hooks()
        {
            ht = Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!; h = Activator.CreateInstance(ht, id)!;
            Patch(typeof(Thing).GetMethod("SpawnSetup")!, nameof(SpawnSetup));
            Patch(typeof(Projectile).GetMethods().Single(m => m.Name == "Launch" && m.GetParameters().Length == 8), nameof(Launched), true);
            Patch(typeof(JobDriver).GetMethod("SetInitialPosture")!, nameof(Quiet));
            Patch(typeof(TickManager).GetProperty("ForcePaused", Instance)!.GetMethod!, nameof(Quiet));
            Patch(typeof(Pawn_JobTracker).GetMethod("EndCurrentJob")!, nameof(End));
            Patch(typeof(Pawn_JobTracker).GetMethod("StartJob")!, nameof(Started), true);
            Patch(typeof(Pawn_JobTracker).GetMethod("StartJob")!, nameof(Starting));
            Patch(typeof(ThingMaker).GetMethod("MakeThing")!, nameof(Creating));
            Patch(T("FireboltPreparationState").GetMethod("RecordCandidate", Instance)!, nameof(Candidate), true);
            Patch(T("NativeManaPayment").GetMethod("TryDebit", Instance)!, nameof(Debit));
            Patch(typeof(GenSpawn).GetMethods().Single(m => m.Name == "Spawn" && m.GetParameters().Length == 7), nameof(SpawnReturned), true);
            Patch(T("Projectile_Firebolt").GetMethod("TryStamp", Instance)!, nameof(Stamped), true);
            var paidStamp = T("Projectile_Firebolt").GetMethod("TryStampPaid", Instance); if (paidStamp != null) Patch(paidStamp, nameof(Stamped), true);
            Patch(typeof(Thing).GetMethod("Destroy")!, nameof(Destroyed), true);
            var earlyCleanup = Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!, typeof(ReforgePaidFireboltTests).GetMethod(nameof(Destroying), Static)!)!;
            earlyCleanup.GetType().GetField("priority")!.SetValue(earlyCleanup, 800);
            ht.GetMethod("Patch")!.Invoke(h, [typeof(Thing).GetMethod("Destroy"), earlyCleanup, null, null, null]);
        }
        void Patch(MethodBase method, string name, bool after = false)
        {
            var hm = Activator.CreateInstance(ht.Assembly.GetType("HarmonyLib.HarmonyMethod")!, typeof(ReforgePaidFireboltTests).GetMethod(name, Static)!);
            ht.GetMethod("Patch")!.Invoke(h, [method, after ? null : hm, after ? hm : null, null, null]);
        }
        public void Dispose() { ht.GetMethod("UnpatchAll")!.Invoke(h, [id]); OnSpawn = OnLaunch = OnStamp = OnDestroy = BeforeDestroy = OnCandidate = null; OnStarted = null; BeforeStart = null; BeforeCreate = BeforeDebit = null; UnexpectedSpawnReturn = false; CreationAttempts = 0; }
    }
    static void Run(RuntimeFixture fixture, Action<World> body, int core = 1, int passive = 0)
    {
        var needs = DefDatabase<NeedDef>.AllDefsListForReading.ToArray(); var jobs = DefDatabase<JobDef>.AllDefsListForReading.ToArray();
        try { ReforgeFireboltTests.Run(w => { using var hooks = new Hooks(); Created.Clear(); body(new World(w, fixture)); }, core, passive); }
        finally { DefDatabase<NeedDef>.Clear(); foreach (var d in needs) DefDatabase<NeedDef>.Add(d); DefDatabase<JobDef>.Clear(); foreach (var d in jobs) DefDatabase<JobDef>.Add(d); }
    }
    public sealed class Envelope : IExposable
    {
        readonly World w;
        Job? job; JobDriver? driver;
        List<Projectile> bolts = [];
        public Envelope(World world) { w = world; job = w.Pawn.CurJob; driver = w.Driver; bolts = Created.ToList(); }
        public void ExposeData()
        {
            Call("PawnCareerRepository", "Expose", w.Pawn); w.Mana.ExposeData();
            Scribe_Deep.Look(ref job, "job"); Scribe_Deep.Look(ref driver, "driver");
            Scribe_Collections.Look(ref bolts, "bolts", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                Set(w.Pawn.jobs, "curJob", job); Set(w.Pawn.jobs, "curDriver", driver);
                if (driver != null) { driver.pawn = w.Pawn; driver.job = job!; }
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit) { Created.Clear(); Created.AddRange(bolts); foreach (var bolt in bolts) if (!bolt.Destroyed) Set(bolt, "mapIndexOrState", (sbyte)0); }
        }
    }
    static string Save(RuntimeFixture f, World w)
    {
        string path = Path.Combine(f.WorkingDirectory, "paid-firebolt-save.xml"); var e = new Envelope(w);
        try {
            Scribe.saver.InitSaving(path, "root"); Scribe_Deep.Look(ref e, "data", w);
            foreach (var value in new ILoadReferenceable[] { w.Pawn, w.Target, w.W.W.Map }) Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(value, value.GetUniqueLoadID());
            Scribe.saver.FinalizeSaving();
        } finally { Scribe.ForceStop(); }
        return File.ReadAllText(path);
    }
    static void Load(RuntimeFixture f, World w, string xml, bool provisional = false)
    {
        string path = Path.Combine(f.WorkingDirectory, "paid-firebolt-load.xml"); File.WriteAllText(path, xml); Envelope? e = null;
        int now = Find.TickManager.TicksGame;
        try {
            Scribe.loader.InitLoading(path); if (provisional) Set(Find.TickManager, "ticksGameInt", 0);
            Scribe_Deep.Look(ref e, "data", w);
            var directory = typeof(CrossRefHandler).GetField("loadedObjectDirectory", Instance)!.GetValue(Scribe.loader.crossRefs)!;
            foreach (var value in new ILoadReferenceable[] { w.Pawn, w.Target, w.W.W.Map }) directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory, [value]);
            Set(Find.TickManager, "ticksGameInt", now); Scribe.loader.FinalizeLoading(); if (w.Driver != null) StripGraphics(w.Driver);
        } finally { Scribe.ForceStop(); }
    }
    static bool Rebind(World w, long generation = 1, string mode = "Reforge") => (bool)Call("PaidFireboltCast", "Rebind", w.Driver, generation, w.W.Registry, mode, w.W.Selectors)!;
    internal sealed class PreparationWorld : ReforgePreparedCastContractTests.IWorld
    {
        readonly World world;
        internal PreparationWorld(World world) { this.world = world; }
        internal static readonly ReforgePreparedCastContractTests.DelayVector Delay = new(
            60, 159, 160, .98333335f, .85f, 20, 400,
            "no early debit at elapsed59", "visible progress never completes at elapsed59",
            "paid at elapsed60", "240 ticks from paid launch");
        public Pawn Pawn => world.Pawn;
        public Pawn Target => world.Target;
        public Need_Mana Mana => world.Mana;
        public JobDriver Driver => world.Driver;
        public object Archive => world.Archive;
        public object? Pending => world.Pending;
        public object? Receipt => world.Receipt;
        public IReadOnlyList<Projectile> Created => ReforgePaidFireboltTests.Created;
        public bool Begin() => world.Begin();
        public void Tick(int tick) => world.Tick(tick);
        public void MoveTargetOutOfRange() => Set(world.Target, "positionInt", new IntVec3(39, 0, 39));
        public void Wall() => world.W.W.Wall();
    }
    internal sealed class DispatchWorld : ReforgePaidProjectileDispatchContractTests.IWorld
    {
        readonly World world;
        internal DispatchWorld(World world) { this.world = world; }
        internal static readonly ReforgePaidProjectileDispatchContractTests.FaultVector Faults = new(160, .85f, .5f, 400);
        public Need_Mana Mana => world.Mana;
        public object? Receipt => world.Receipt;
        public IReadOnlyList<Projectile> Created => ReforgePaidFireboltTests.Created;
        public int CreationAttempts => ReforgePaidFireboltTests.CreationAttempts;
        public Action? BeforeCreate { set => ReforgePaidFireboltTests.BeforeCreate = value; }
        public Action<Projectile>? OnCandidate { set => ReforgePaidFireboltTests.OnCandidate = value; }
        public bool UnexpectedSpawnReturn { set => ReforgePaidFireboltTests.UnexpectedSpawnReturn = value; }
        public Action? BeforeDebit { set => ReforgePaidFireboltTests.BeforeDebit = value; }
        public bool Begin() => world.Begin();
        public void StripGraphics() => ReforgePaidFireboltTests.StripGraphics(world.Driver);
        public void Tick(int tick) => world.Tick(tick);
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgePaidFirebolt.PolicyNativeMana", f => Run(f, w => {
            object?[] args = [w.Pawn, "InnerFire.Firebolt", null];
            Check.Equal(true, (bool)Call("NativeManaPayment", "TryPrepareFor", args)!, "closed Firebolt price accepts native need");
            Check.Equal(true, (bool)args[2]!.GetType().GetMethod("TryDebit", Instance)!.Invoke(args[2], null)!, "native debit");
            Check.Equal(.85f, w.Mana.CurLevel, "15 percent nominal mana");
        }));
        foreach (bool admissionTick in new[] { false, true }) yield return new("ReforgePaidFirebolt.NativeDelay60." + admissionTick,
            f => Run(f, w => ReforgePreparedCastContractTests.NativeDelay(new PreparationWorld(w), admissionTick, PreparationWorld.Delay)));
        foreach (string reason in ReforgePreparedCastContractTests.CancellationReasons)
            yield return new("ReforgePaidFirebolt.Cancel." + reason, f => Run(f, w => ReforgePreparedCastContractTests.Cancel(new PreparationWorld(w), reason)));
        foreach (string fault in new[] { "spawnThrow", "spawnMove", "launchThrow", "launchRank", "launchTick", "launchJob", "launchOwner" })
            yield return new("ReforgePaidFirebolt.Fault." + fault, f => Run(f, w => {
                Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver);
                Action<Projectile> boundary = bolt => {
                    Check.Equal(.85f, w.Mana.CurLevel, "debit precedes native callbacks"); Check.Equal("Executing", Get(w.Receipt!, "Status")!.ToString(), "receipt before callback");
                    Check.Equal("Dispatching", Get(w.Pending!, "Status")!.ToString(), "capability consumed before callback");
                    Check.Equal(0, bolt.DamageAmount, "not authorized until Launch returns");
                    Check.Equal(false, w.Begin(2, 2), "shared same pawn guard");
                    if (fault.EndsWith("Throw")) throw new InvalidOperationException("primary native boundary fault");
                    if (fault == "spawnMove") Set(w.Pawn, "positionInt", new IntVec3(5, 0, 6));
                    if (fault == "launchRank") Check.Equal(true, (bool)w.W.Ledger.GetType().GetMethod("PurchaseRank")!.Invoke(w.W.Ledger, ["InnerFire", "Core1", false])!, "rank callback");
                    if (fault == "launchTick") Set(Find.TickManager, "ticksGameInt", 161);
                    if (fault == "launchJob") { var def = w.Driver.job.def; w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced); Set(w.Pawn.jobs, "curJob", JobMaker.MakeJob(def, w.Target)); }
                    if (fault == "launchOwner") w.Archive.GetType().GetMethod("Reject", Instance)!.Invoke(w.Archive, null);
                };
                if (fault.StartsWith("spawn")) OnSpawn = boundary; else OnLaunch = boundary;
                for (int tick = 101; tick <= 160; tick++) w.Tick(tick);
                Check.Equal(.85f, w.Mana.CurLevel, "accepted fault never refunds"); Check.Equal("Faulted", Get(w.Receipt!, "Status")!.ToString(), "accepted fault retained");
                Check.Equal(400, (int)Get(w.Receipt!, "CooldownUntil")!, "fault retains cooldown"); Check.Equal(1, Created.Count, "at most one retained object");
                Check.Equal(0, Created[0].DamageAmount, "partial candidate revoked"); Check.Equal(false, (bool)Call("FireboltLaunchAuthority", "TryStamp", Created[0], w.Pawn, w.W.Registry, "Reforge", w.W.Selectors)!, "cannot restamp");
            }));
        foreach (bool rebind in new[] { false, true }) foreach (int at in new[] { 100, 125, 159 })
            yield return new($"ReforgePaidFirebolt.LoadPreparation.{rebind}.{at}", f => Run(f, w => {
                Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver);
                // Admit before the pawn's tick so elapsed59 saves the gate toil.
                for (int tick = 100; tick <= at; tick++) w.Tick(tick);
                int left = w.Driver.ticksLeftThisToil, toil = w.Driver.CurToilIndex; var old = w.Driver; var saved = Save(f, w);
                Load(f, w, saved, provisional: true); Check.Equal(true, (bool)Get(w.Archive, "IsValid")!, "archive references resolve after provisional clock");
                Check.Equal(left, w.Driver.ticksLeftThisToil, "native remaining delay preserved"); Check.Equal(toil, w.Driver.CurToilIndex, "same native phase");
                Check.Same(w.Target, w.Driver.job.targetA.Thing, "real Job target reference");
                Check.Equal(1f, w.Mana.CurLevel, "load has no payment"); Check.Equal(0, Created.Count, "load has no native launch");
                if (rebind) Check.Equal(true, Rebind(w), "trusted explicit current runtime rebind");
                for (int tick = at + 1; tick <= 160; tick++) w.Tick(tick);
                Check.Equal(rebind ? .85f : 1f, w.Mana.CurLevel, "rebind or unpaid cancel"); Check.Equal(rebind ? 1 : 0, Created.Count, "only rebound capability launches");
                Check.Equal(rebind ? "Launched" : "Canceled", Get(w.Pending!, "Status")!.ToString(), "terminal state " + (w.Receipt == null ? "" : Get(w.Receipt, "FaultDiagnostic")));
                old.Cleanup(JobCondition.InterruptForced); Check.Equal(rebind ? "Launched" : "Canceled", Get(w.Pending!, "Status")!.ToString(), "old callback harmless");
            }));
        yield return new("ReforgePaidFirebolt.GenerationIndependentOfPaidSequence", f => Run(f, w => {
            Check.Equal(true, w.Begin(), "first generation"); var old = w.Driver; StripGraphics(old); w.Tick(101); w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            Check.Equal(false, w.Begin(), "canceled generation never reused"); Check.Equal(true, w.Begin(2, 1), "next generation retains first unspent paid sequence"); StripGraphics(w.Driver);
            old.Cleanup(JobCondition.InterruptForced); Toils(old)[1].initAction(); Check.Equal("Preparing", Get(w.Pending!, "Status")!.ToString(), "old callbacks cannot retire new pending");
            for (int tick = 102; tick <= 161; tick++) w.Tick(tick); Check.Equal(.85f, w.Mana.CurLevel, "next preparation launches once"); Check.Equal(401, (int)Get(w.Receipt!, "CooldownUntil")!, "launch relative deadline");
            Load(f, w, Save(f, w)); Check.Equal("Completed", Get(w.Receipt!, "Status")!.ToString(), "paid receipt persists separately"); Check.Equal(.85f, w.Mana.CurLevel, "native need separately saved");
        }));
        yield return new("ReforgePaidFirebolt.OrphanRetiredBeforeNewBegin", f => Run(f, w => {
            Check.Equal(true, w.Begin(), "first"); var old = w.Driver; Set(w.Pawn.jobs, "curJob", null); Set(w.Pawn.jobs, "curDriver", null);
            Check.Equal(true, w.Begin(2, 1), "valid orphan retired without locking paid sequence"); StripGraphics(w.Driver); old.Cleanup(JobCondition.InterruptForced);
            Check.Equal("Preparing", Get(w.Pending!, "Status")!.ToString(), "old finish cannot affect new generation");
        }));
        foreach (string bad in new[] { "generation", "paidSequence", "jobId", "startTick", "status", "providerId", "source", "target", "missing", "duplicate", "marker", "falseMarker", "duplicateScalar", "nullScalar" })
            yield return new("ReforgePaidFirebolt.CorruptPreparation." + bad, f => Run(f, w => {
                Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver); var x = new XmlDocument(); x.LoadXml(Save(f, w)); var node = x.SelectSingleNode("/root/data/TM_ReforgeCareer/fireboltPreparation")!;
                switch (bad) {
                    case "missing": node.ParentNode!.RemoveChild(node); break;
                    case "duplicate": node.ParentNode!.AppendChild(node.CloneNode(true)); break;
                    case "marker": node.ParentNode!.SelectSingleNode("fireboltPreparationCommitted")!.InnerText = "bad"; break;
                    case "falseMarker": node.ParentNode!.SelectSingleNode("fireboltPreparationCommitted")!.InnerText = "false"; break;
                    case "duplicateScalar": node.AppendChild(node.SelectSingleNode("generation")!.CloneNode(true)); break;
                    case "nullScalar": ((XmlElement)node.SelectSingleNode("generation")!).SetAttribute("IsNull", "True"); break;
                    default: node.SelectSingleNode(bad)!.InnerText = bad == "target" ? "null" : bad == "providerId" ? "other" : bad == "source" ? "(-100, 0, 0)" : "-1"; break;
                }
                Load(f, w, x.OuterXml); Check.Equal(false, Rebind(w), "malformed pending never rebinds"); w.Tick(101); Check.Equal(1f, w.Mana.CurLevel, "no corrupted debit");
                Load(f, w, Save(f, w)); Check.Equal(false, (bool)Get(w.Archive, "IsValid")!, "corruption sticky after two real Scribe roundtrips"); Check.Equal(false, w.Begin(2, 1), "cannot repair corrupt state");
            }));
        yield return new("ReforgePaidFirebolt.ReentrantTickBeforeHandoff", f => Run(f, w => {
            OnStarted = tracker => { Check.Equal(false, w.Begin(2, 1), "same pawn nested begin guarded"); tracker.curDriver.DriverTick(); };
            Check.Equal(false, w.Begin(), "reentrant tick cancels before trusted handoff"); Check.Equal("Canceled", Get(w.Pending!, "Status")!.ToString(), "retired unpaid identity");
            Check.Equal(1f, w.Mana.CurLevel, "free cancellation"); Check.Equal(0, Created.Count, "no launch");
        }));
        foreach (string phase in new[] { "spawn", "launch", "stamp" }) yield return new("ReforgePaidFirebolt.DispatchSave." + phase, f => Run(f, w => {
            string saved = ""; Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver);
            Action<Projectile> capture = bolt => { saved = Save(f, w); throw new InvalidOperationException("interrupt dispatch stack after save"); };
            if (phase == "spawn") OnSpawn = capture; else if (phase == "launch") OnLaunch = capture; else OnStamp = capture;
            for (int tick = 101; tick <= 160; tick++) w.Tick(tick); Check.Equal(true, saved.Length > 0, "actual callback-stack Scribe snapshot");
            OnSpawn = OnLaunch = OnStamp = null;
            BeforeDestroy = bolt => { Check.Equal(0, bolt.DamageAmount, "revoke precedes post-load cleanup"); throw new InvalidOperationException("cleanup leaves revoked candidate alive"); };
            Load(f, w, saved); Check.Equal(.85f, w.Mana.CurLevel, "accepted native payment survives");
            Check.Equal("Faulted", Get(w.Pending!, "Status")!.ToString(), "Dispatching becomes terminal without continuation");
            Check.Equal(1, Created.Count, "same saved candidate"); Check.Equal(0, Created[0].DamageAmount, "interrupted dispatch candidate revoked before gameplay");
            Check.Equal(false, Rebind(w), "accepted dispatch cannot resume"); w.Tick(161); Check.Equal(.85f, w.Mana.CurLevel, "no second debit");
            Check.Equal(1, Created.Count, "no second object"); Load(f, w, Save(f, w)); Check.Equal(0, Created[0].DamageAmount, "revocation persists");
        }));
        yield return new("ReforgePaidFirebolt.RevokeBeforeThrowingCleanup", f => Run(f, w => {
            Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver);
            OnStamp = bolt => throw new InvalidOperationException("primary stamp boundary failure");
            OnDestroy = bolt => { Check.Equal(0, bolt.DamageAmount, "revocation before cleanup callback"); Check.Equal(false, (bool)Call("FireboltLaunchAuthority", "TryStamp", bolt, w.Pawn, w.W.Registry, "Reforge", w.W.Selectors)!, "cleanup cannot restamp"); throw new InvalidOperationException("secondary cleanup failure"); };
            for (int tick = 101; tick <= 160; tick++) w.Tick(tick);
            Check.Equal(.85f, w.Mana.CurLevel, "accepted cost retained"); Check.Equal("Faulted", Get(w.Receipt!, "Status")!.ToString(), "fault retained");
            string diagnostic = (string)Get(w.Receipt!, "FaultDiagnostic")!; Check.Equal(true, diagnostic.Contains("primary stamp boundary failure"), "preserve primary exception"); Check.Equal(false, diagnostic.Contains("secondary cleanup failure"), "cleanup does not mask primary");
        }));
        yield return new("ReforgePaidFirebolt.CrossSlotSequenceCorruption", f => Run(f, w => {
            Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver); var x = new XmlDocument(); x.LoadXml(Save(f, w));
            x.SelectSingleNode("/root/data/TM_ReforgeCareer/fireboltPreparation/paidSequence")!.InnerText = "2";
            Load(f, w, x.OuterXml); Check.Equal(false, (bool)Get(w.Archive, "IsValid")!, "pending cannot claim an unearned next paid sequence");
            Load(f, w, Save(f, w)); Check.Equal(false, (bool)Get(w.Archive, "IsValid")!, "sticky cross-slot corruption");
        }));
        foreach (string bad in new[] { "missingToil", "duplicateToil", "toil2", "delay61", "delayNegative", "missingGeneration", "dispatched", "generation2" })
            yield return new("ReforgePaidFirebolt.CorruptDriver." + bad, f => Run(f, w => {
                Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver); var x = new XmlDocument(); x.LoadXml(Save(f, w)); var node = x.SelectSingleNode("/root/data/driver")!;
                switch (bad) {
                    case "missingToil": node.RemoveChild(node.SelectSingleNode("curToilIndex")!); break;
                    case "duplicateToil": node.AppendChild(node.SelectSingleNode("curToilIndex")!.CloneNode(true)); break;
                    case "toil2": node.SelectSingleNode("curToilIndex")!.InnerText = "2"; break;
                    case "delay61": node.SelectSingleNode("ticksLeftThisToil")!.InnerText = "61"; break;
                    case "delayNegative": node.SelectSingleNode("ticksLeftThisToil")!.InnerText = "-2"; break;
                    case "missingGeneration": node.RemoveChild(node.SelectSingleNode("reforgeFireboltGeneration")!); break;
                    case "dispatched": node.SelectSingleNode("reforgeFireboltDispatched")!.InnerText = "true"; break;
                    case "generation2": node.SelectSingleNode("reforgeFireboltGeneration")!.InnerText = "2"; break;
                }
                Load(f, w, x.OuterXml); Check.Equal(false, Rebind(w), "malformed driver cannot acquire authority"); Check.Equal(1f, w.Mana.CurLevel, "no payment during load/rebind");
            }));
        foreach (bool launched in new[] { false, true }) yield return new("ReforgePaidFirebolt.TerminalTargetMayDisappear." + launched, f => Run(f, w => {
            Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver);
            if (launched) for (int tick = 101; tick <= 160; tick++) w.Tick(tick); else w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            var x = new XmlDocument(); x.LoadXml(Save(f, w)); var pending = x.SelectSingleNode("/root/data/TM_ReforgeCareer/fireboltPreparation")!;
            pending.SelectSingleNode("target")!.InnerText = "null"; pending.SelectSingleNode("map")!.InnerText = "null";
            Load(f, w, x.OuterXml); Check.Equal(true, (bool)Get(w.Archive, "IsValid")!, "terminal no longer requires a living target/map reference");
            Load(f, w, Save(f, w)); Check.Equal(true, (bool)Get(w.Archive, "IsValid")!, "terminal counters survive resave");
            Set(Find.TickManager, "ticksGameInt", launched ? 400 : 101); Check.Equal(true, w.Begin(2, launched ? 2 : 1), "next cast after terminal target is lost");
        }));
        foreach (string bad in new[] { "duplicate", "null", "nested", "malformed" }) yield return new("ReforgePaidFirebolt.CorruptRemainingShape." + bad, f => Run(f, w => {
            Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver); for (int tick = 101; tick <= 125; tick++) w.Tick(tick);
            Check.Equal(35, w.Driver.ticksLeftThisToil, "native remaining delay before save");
            var x = new XmlDocument(); x.LoadXml(Save(f, w)); var driver = x.SelectSingleNode("/root/data/driver")!; var remaining = driver.SelectSingleNode("ticksLeftThisToil")!;
            if (bad == "duplicate") { var duplicate = remaining.CloneNode(true); duplicate.InnerText = "-2"; driver.AppendChild(duplicate); }
            if (bad == "null") ((XmlElement)remaining).SetAttribute("IsNull", "True");
            if (bad == "nested") remaining.InnerXml = "<value>35</value>";
            if (bad == "malformed") remaining.InnerText = "not-an-integer";
            Load(f, w, x.OuterXml);
            if (bad == "malformed") {
                var problems = (List<string>)typeof(RuntimeLog).GetField("Problems", Static)!.GetValue(null)!;
                Check.Equal(1, problems.Count, "one native malformed integer diagnostic");
                Check.Equal(true, problems[0].StartsWith("Exception parsing node <ticksLeftThisToil>not-an-integer</ticksLeftThisToil> into a System.Int32:"), "only expected native parser diagnostic"); RuntimeLog.Clear();
            }
            Check.Equal(false, Rebind(w), "present malformed native delay cannot acquire authority");
            string resaved = Save(f, w); var persisted = new XmlDocument(); persisted.LoadXml(resaved);
            bool.TryParse(persisted.SelectSingleNode("/root/data/driver/reforgeFireboltInvalid")?.InnerText, out bool persistedInvalid);
            Check.Equal(true, persistedInvalid, "malformed presence leaves durable invalidity");
            Load(f, w, resaved); Check.Equal(false, Rebind(w), "native resave cannot repair malformed delay");
            Check.Equal(1f, w.Mana.CurLevel, "no malformed payment"); Check.Equal(0, Created.Count, "no malformed projectile");
        }));
        foreach (bool explicitZero in new[] { false, true }) yield return new("ReforgePaidFirebolt.NativeOptionalZeroDelay." + explicitZero, f => Run(f, w => {
            Check.Equal(true, w.Begin(), "begin before admission tick"); StripGraphics(w.Driver); for (int tick = 100; tick <= 159; tick++) w.Tick(tick);
            Check.Equal(1, w.Driver.CurToilIndex, "native gate phase"); Check.Equal(0, w.Driver.ticksLeftThisToil, "native gate delay is zero");
            var x = new XmlDocument(); x.LoadXml(Save(f, w)); var driver = x.SelectSingleNode("/root/data/driver")!;
            Check.Equal<XmlNode?>(null, driver.SelectSingleNode("ticksLeftThisToil"), "native writer omits default zero");
            if (explicitZero) { var remaining = x.CreateElement("ticksLeftThisToil"); remaining.InnerText = "0"; driver.AppendChild(remaining); }
            Load(f, w, x.OuterXml); Check.Equal(true, Rebind(w), "valid absent/explicit default delay rebinds"); w.Tick(160);
            Check.Equal(.85f, w.Mana.CurLevel, "one payment at exact elapsed60"); Check.Equal(1, Created.Count, "one native launch");
        }));
        yield return new("ReforgePaidFirebolt.NoSyntheticStampDuringNativeLaunch", f => Run(f, w => {
            Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver);
            OnLaunch = bolt => { Check.Equal(false, (bool)Call("FireboltLaunchAuthority", "TryStamp", bolt, w.Pawn, w.W.Registry, "Reforge", w.W.Selectors)!, "paid candidate refuses the independent synthetic seam during native Launch"); Check.Equal(0, bolt.DamageAmount, "unreturned Launch has no owned damage authority"); };
            for (int tick = 101; tick <= 160; tick++) w.Tick(tick); Check.Equal("Completed", Get(w.Receipt!, "Status")!.ToString(), "paid-only stamping after Launch " + Get(w.Receipt!, "FaultDiagnostic"));
        }));
        foreach (string changed in new[] { "origin", "equipment", "friendlyFire", "cover", "lifetime" }) yield return new("ReforgePaidFirebolt.NativeContextMutation." + changed, f => Run(f, w => {
            Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver);
            OnLaunch = bolt => {
                object value = changed switch { "origin" => new UnityEngine.Vector3(35, 0, 35), "equipment" => w.Target, "friendlyFire" => true, "cover" => w.Target.def, _ => 0 };
                typeof(ReforgeFireboltTests).GetMethod("Set", Static)!.Invoke(null, [bolt, changed == "friendlyFire" ? "preventFriendlyFire" : changed == "cover" ? "targetCoverDef" : changed, value]);
            };
            for (int tick = 101; tick <= 160; tick++) w.Tick(tick); Check.Equal("Faulted", Get(w.Receipt!, "Status")!.ToString(), "changed native context refuses authorization"); Check.Equal(0, Created[0].DamageAmount, "revoked mutated candidate");
        }));
        yield return new("ReforgePaidFirebolt.IncompletePaidDescriptorWithoutCandidate", f => Run(f, w => {
            string saved = ""; Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver); OnStamp = bolt => { saved = Save(f, w); throw new InvalidOperationException("mid-stamp save"); };
            for (int tick = 101; tick <= 160; tick++) w.Tick(tick); OnStamp = null;
            var x = new XmlDocument(); x.LoadXml(saved); var candidate = x.SelectSingleNode("/root/data/TM_ReforgeCareer/fireboltPreparation/candidate")!; candidate.ParentNode!.RemoveChild(candidate);
            Load(f, w, x.OuterXml); Check.Equal(0, Created[0].DamageAmount, "descriptor itself rejects unfinished paid launch without coordinator candidate");
            Check.Equal(false, (bool)Call("FireboltLaunchAuthority", "TryStamp", Created[0], w.Pawn, w.W.Registry, "Reforge", w.W.Selectors)!, "no repair through primitive seam");
            Load(f, w, Save(f, w)); Check.Equal(0, Created[0].DamageAmount, "incomplete remains harmless after resave"); Check.Equal(.85f, w.Mana.CurLevel, "no refund or replay");
        }));
        foreach (string bad in new[] { "missingMarkers", "missingFinal", "duplicateFinal", "falsePaid", "falseFinal", "sequence", "generation" }) yield return new("ReforgePaidFirebolt.PaidDescriptorCorruption." + bad, f => Run(f, w => {
            Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver); for (int tick = 101; tick <= 160; tick++) w.Tick(tick);
            var x = new XmlDocument(); x.LoadXml(Save(f, w)); var bolt = x.SelectSingleNode("/root/data/bolts/li")!;
            switch (bad) {
                case "missingMarkers": bolt.RemoveChild(bolt.SelectSingleNode("fireboltPaid")!); bolt.RemoveChild(bolt.SelectSingleNode("fireboltPaidLaunched")!); break;
                case "missingFinal": bolt.RemoveChild(bolt.SelectSingleNode("fireboltPaidLaunched")!); break;
                case "duplicateFinal": bolt.AppendChild(bolt.SelectSingleNode("fireboltPaidLaunched")!.CloneNode(true)); break;
                case "falsePaid": bolt.SelectSingleNode("fireboltPaid")!.InnerText = "0"; break;
                case "falseFinal": bolt.SelectSingleNode("fireboltPaidLaunched")!.InnerText = "0"; break;
                default: bolt.SelectSingleNode("TM_ReforgeFirebolt/" + (bad == "sequence" ? "paidSequence" : "preparationGeneration"))!.InnerText = "0"; break;
            }
            Load(f, w, x.OuterXml); Check.Equal(0, Created[0].DamageAmount, "malformed paid descriptor disabled"); Load(f, w, Save(f, w)); Check.Equal(0, Created[0].DamageAmount, "sticky descriptor revocation");
        }));
        yield return new("ReforgePaidFirebolt.OlderInflightAndOwnedImpact", f => Run(f, w => {
            Check.Equal(true, w.Begin(), "first"); StripGraphics(w.Driver); for (int tick = 101; tick <= 160; tick++) w.Tick(tick); var first = Created[0];
            Set(Find.TickManager, "ticksGameInt", 399); Check.Equal(false, w.Begin(2, 2), "one tick before cooldown");
            Set(Find.TickManager, "ticksGameInt", 400); Check.Equal(true, w.Begin(2, 2), "exact cooldown deadline"); StripGraphics(w.Driver); for (int tick = 401; tick <= 460; tick++) w.Tick(tick);
            Check.Equal(2, Created.Count, "two independently launched physical projectiles"); Check.Equal(20, first.DamageAmount, "older flight independent of latest receipt");
            Load(f, w, Save(f, w)); Check.Equal(20, Created[0].DamageAmount, "older paid snapshot survives real Scribe"); Check.Equal(20, Created[1].DamageAmount, "latest snapshot survives");
            Check.Equal(true, (bool)Call("EmberWrit", "TryMark", w.Pawn, 1, 0, new[] { w.Target }, 460)!, "owned mark");
            T("Projectile_Firebolt").GetMethod("Impact", Instance)!.Invoke(Created[0], [w.Target, false]);
            var hits = (System.Collections.IList)typeof(ReforgeFireboltTests).GetField("Hits", Static)!.GetValue(null)!;
            Check.Equal(2, hits.Count, "one native paid hit and one Writ bonus"); var primary = (ValueTuple<Thing, DamageInfo>)hits[0]!; var bonus = (ValueTuple<Thing, DamageInfo>)hits[1]!;
            Check.Same(w.Pawn, primary.Item2.Instigator, "real caster attribution"); Check.Equal(22f, primary.Item2.Amount, "Controlled Burn launch rank snapshot"); Check.Equal(8f, bonus.Item2.Amount, "unscaled fixed Writ bonus");
            Check.Equal(false, (bool)Call("EmberWrit", "HasOwnActiveMark", w.Pawn, w.Target, 460)!, "Writ consumed once"); Check.Equal(.70000005f, w.Mana.CurLevel, "only launch payments");
        }, passive: 5));
        foreach (string kind in new[] { "downed", "building", "friendly", "moving" }) yield return new("ReforgePaidFirebolt.NativeTargetCategory." + kind, f => Run(f, w => {
            Thing selected = w.Target;
            if (kind == "downed") Set(w.Target.health, "healthState", PawnHealthState.Down);
            if (kind == "friendly") Set(w.Target, "factionInt", w.Pawn.Faction);
            if (kind == "building") { var d = Blank<ThingDef>(); d.defName = "HeadlessTargetBuilding"; d.category = ThingCategory.Building; d.size = new(1, 1); var b = new Building { def = d, thingIDNumber = 300 }; Set(b, "mapIndexOrState", (sbyte)0); Set(b, "positionInt", w.Target.Position); selected = b; }
            Check.Equal(true, w.Begin(target: selected), "native selected target category admitted"); StripGraphics(w.Driver);
            for (int tick = 101; tick <= 160; tick++) { if (kind == "moving" && tick == 125) Set(w.Target, "positionInt", new IntVec3(10, 0, 5)); w.Tick(tick); }
            Check.Equal("Completed", Get(w.Receipt!, "Status")!.ToString(), "category remains legal"); Check.Same(selected, Created[0].intendedTarget.Thing, "same target identity, current destination");
        }));
        yield return new("ReforgePaidFirebolt.RankAtCompletion", f => Run(f, w => {
            Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver);
            for (int tick = 101; tick <= 160; tick++) { if (tick == 125) Check.Equal(true, (bool)w.W.Ledger.GetType().GetMethod("PurchaseRank")!.Invoke(w.W.Ledger, ["InnerFire", "Core1", false])!, "rank during preparation"); w.Tick(tick); }
            Check.Equal(25, Created[0].DamageAmount, "actual completion rank captured");
        }));
        foreach (string boundary in ReforgePaidProjectileDispatchContractTests.Boundaries) yield return new("ReforgePaidFirebolt.EarlyDispatchFault." + boundary,
            f => Run(f, w => ReforgePaidProjectileDispatchContractTests.EarlyDispatchFault(new DispatchWorld(w), boundary, DispatchWorld.Faults)));
        foreach (string handoff in new[] { "throw", "replace", "cache" }) yield return new("ReforgePaidFirebolt.NativeHandoff." + handoff, f => Run(f, w => {
            JobDriver? cached = null;
            if (handoff == "throw") BeforeStart = job => throw new InvalidOperationException("controlled native handoff failure");
            if (handoff == "cache") BeforeStart = job => cached = job.GetCachedDriver(w.Pawn);
            if (handoff == "replace") OnStarted = tracker => { var def = tracker.curJob.def; tracker.EndCurrentJob(JobCondition.InterruptForced); Set(tracker, "curJob", JobMaker.MakeJob(def, w.Target)); };
            Check.Equal(handoff == "cache", w.Begin(), "actual synchronous handoff result"); Check.Equal(1f, w.Mana.CurLevel, "handoff never pays"); Check.Equal(0, Created.Count, "handoff never launches");
            if (handoff == "cache") { Check.NotNull(cached, "native cached driver exists"); Check.Equal(false, ReferenceEquals(cached, w.Driver), "native StartJob constructs actual driver independently"); StripGraphics(w.Driver); }
            else Check.Equal("Canceled", Get(w.Pending!, "Status")!.ToString(), "failed handoff retires generation");
        }));
        foreach (float nominal in new[] { 1f, 1.5f }) foreach (float factor in new[] { 1f, 1.8f }) yield return new($"ReforgePaidFirebolt.NativeCapacity.{nominal}.{factor}", f => Run(f, w => {
            w.Pawn.GetCompAbilityUserMagic().maxMP = nominal; w.Mana.CurLevel = nominal * factor; float before = w.Mana.CurLevel;
            Check.Equal(true, w.Begin(), "legal native overcharge accepted"); StripGraphics(w.Driver); for (int tick = 101; tick <= 160; tick++) w.Tick(tick);
            Check.Equal(before - .15f * nominal, w.Mana.CurLevel, "15 percent nominal, not stored amount");
        }));
        foreach (string reason in new[] { "self", "item", "missingNeed", "wrongMode", "sequence0", "skipPaid", "skipGeneration", "overflow", "negativeClock" }) yield return new("ReforgePaidFirebolt.BeginRefusal." + reason, f => Run(f, w => {
            Thing target = w.Target;
            if (reason == "self") target = w.Pawn;
            if (reason == "item") { var d = Blank<ThingDef>(); d.category = ThingCategory.Item; target = new Thing { def = d }; Set(target, "mapIndexOrState", (sbyte)0); Set(target, "positionInt", w.Target.Position); }
            if (reason == "missingNeed") w.Pawn.needs.AllNeeds.Clear(); if (reason == "overflow") Set(Find.TickManager, "ticksGameInt", int.MaxValue - 299); if (reason == "negativeClock") Set(Find.TickManager, "ticksGameInt", -1);
            string before = Save(f, w); Check.Equal(false, w.Begin(reason == "skipGeneration" ? 2 : 1, reason == "sequence0" ? 0 : reason == "skipPaid" ? 2 : 1, target, reason == "wrongMode" ? "Classic" : "Reforge"), "pure invalid begin refused");
            Check.Equal(before, Save(f, w), "no pending/payment/job mutation"); Check.Equal(1f, w.Mana.CurLevel, "no fee");
        }));
        yield return new("ReforgePaidFirebolt.SharedGuardDuringLaunch", f => Run(f, w => {
            Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver);
            OnLaunch = bolt => {
                Check.Equal("Refused", Call("PaidEmberWritCast", "TryExecute", w.Pawn, 1L, new[] { w.Target }, w.W.Registry, "Reforge", w.W.Selectors)!.ToString(), "nested Writ refused");
                Check.Equal("Refused", Call("PaidFirebreakCast", "TryExecute", w.Pawn, 1L, new[] { w.Pawn.Position }, w.W.Registry, "Reforge", w.W.Selectors)!.ToString(), "nested Firebreak refused");
            };
            for (int tick = 101; tick <= 160; tick++) w.Tick(tick); Check.Equal(.85f, w.Mana.CurLevel, "only Firebolt paid");
        }));
        yield return new("ReforgePaidFirebolt.BeginCopiesSelectorsBeforeNativeHandoff", f => Run(f, w => {
            BeforeStart = job => ((Array)w.W.Selectors).SetValue(null, 0);
            Check.Equal(true, w.Begin(), "native callback cannot mutate the already captured evidence"); StripGraphics(w.Driver);
            for (int tick = 101; tick <= 160; tick++) w.Tick(tick); Check.Equal("Completed", Get(w.Receipt!, "Status")!.ToString(), "copied trusted selectors persist throughout preparation");
        }));
        foreach (string bad in new[] { "launchedExecuting", "dispatchingCompleted", "faultedCompleted", "paidWrongTick" }) yield return new("ReforgePaidFirebolt.PaidSlotConsistency." + bad, f => Run(f, w => {
            Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver); for (int tick = 101; tick <= 160; tick++) w.Tick(tick);
            var x = new XmlDocument(); x.LoadXml(Save(f, w)); var archive = x.SelectSingleNode("/root/data/TM_ReforgeCareer")!;
            if (bad == "launchedExecuting") archive.SelectSingleNode("fireboltCast/status")!.InnerText = "1";
            if (bad == "dispatchingCompleted") archive.SelectSingleNode("fireboltPreparation/status")!.InnerText = "2";
            if (bad == "faultedCompleted") archive.SelectSingleNode("fireboltPreparation/status")!.InnerText = "5";
            if (bad == "paidWrongTick") { archive.SelectSingleNode("fireboltCast/lastTick")!.InnerText = "161"; archive.SelectSingleNode("fireboltCast/cooldownUntil")!.InnerText = "401"; }
            Load(f, w, x.OuterXml); Check.Equal(false, (bool)Get(w.Archive, "IsValid")!, "inconsistent durable completion envelope disabled");
        }));
        yield return new("ReforgePaidFirebolt.OwnedJobXml", f => Run(f, w => {
            var def = DefDatabase<JobDef>.GetNamed("TM_ReforgeFirebolt"); Check.Equal(T("JobDriver_CastFirebolt"), def.driverClass, "real native XML type resolution");
            Check.Equal(false, def.suspendable, "cannot enqueue a partial cast"); Check.Equal(true, def.playerInterruptible, "player may interrupt"); Check.Equal(0, def.ConfigErrors().Count(), "no job configuration errors");
            foreach (string lang in new[] { "English", "Russian", "Ukrainian", "ChineseSimplified", "Spanish", "Portuguese", "PortugueseBrazilian" }) { var x = new XmlDocument(); x.Load(Path.Combine(f.Repository, "Languages", lang, "DefInjected/JobDef/TM_ReforgeFirebolt.xml")); Check.Equal(false, string.IsNullOrWhiteSpace(x.SelectSingleNode("LanguageData/TM_ReforgeFirebolt.reportString")!.InnerText), "visible report " + lang); }
        }));
        foreach (bool shield in new[] { false, true }) yield return new("ReforgePaidFirebolt.NoImpactRefund." + shield, f => Run(f, w => {
            Check.Equal(true, w.Begin(), "begin"); StripGraphics(w.Driver); for (int tick = 101; tick <= 160; tick++) w.Tick(tick);
            T("Projectile_Firebolt").GetMethod("Impact", Instance)!.Invoke(Created[0], [null, shield]);
            Check.Equal(.85f, w.Mana.CurLevel, "miss/shield retains payment"); Check.Equal("Completed", Get(w.Receipt!, "Status")!.ToString(), "impact does not rewrite successful launch"); Check.Equal(400, (int)Get(w.Receipt!, "CooldownUntil")!, "launch cooldown retained");
        }));
        foreach (float factor in new[] { .1f, 5f }) yield return new("ReforgePaidFirebolt.FixedSimulationDuration." + factor, f => Run(f, w => {
            w.Pawn.def.statBases = [new StatModifier { stat = StatDefOf.AimingDelayFactor, value = factor }];
            Check.Equal(true, w.Begin(), "begin with changed aiming stats"); StripGraphics(w.Driver);
            for (int tick = 101; tick <= 159; tick++) { Set(Find.TickManager, "curTimeSpeed", tick < 130 ? TimeSpeed.Normal : TimeSpeed.Superfast); w.Tick(tick); }
            Check.Equal(1f, w.Mana.CurLevel, "59 simulation ticks remain unpaid at either speed"); w.Tick(160); Check.Equal(.85f, w.Mana.CurLevel, "same 60 simulation ticks regardless of aiming factor or speed");
        }));
        yield return new("ReforgePaidFirebolt.Range40CurrentCell", f => Run(f, w => {
            var map = w.W.W.Map; map.info.Size = new IntVec3(80, 1, 80); map.cellIndices = new CellIndices(map); map.thingGrid = new ThingGrid(map); map.edificeGrid = new EdificeGrid(map);
            Set(w.Target, "positionInt", new IntVec3(45, 0, 5)); map.thingGrid.Register(w.Pawn); map.thingGrid.Register(w.Target);
            Check.Equal(true, w.Begin(), "range40 inclusive"); StripGraphics(w.Driver); w.Tick(101); Set(w.Target, "positionInt", new IntVec3(46, 0, 5)); w.Tick(102);
            Check.Equal("Canceled", Get(w.Pending!, "Status")!.ToString(), "moving beyond range cancels selected target"); Check.Equal(1f, w.Mana.CurLevel, "no charge");
        }));
        yield return new("ReforgePaidFirebolt.ClockUpperBound", f => Run(f, w => {
            int start = int.MaxValue - 300; Set(Find.TickManager, "ticksGameInt", start); Check.Equal(true, w.Begin(), "last safe preparation tick"); StripGraphics(w.Driver);
            for (int tick = start + 1; tick <= start + 60; tick++) w.Tick(tick);
            Check.Equal(int.MaxValue, (int)Get(w.Receipt!, "CooldownUntil")!, "exact nonoverflowing deadline"); Check.Equal(.85f, w.Mana.CurLevel, "single debit");
        }));
    }
}
