using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
namespace RWoM.RegressionTests;
internal static class ReforgePaidEmberWritTests
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Type T(string name) => Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge." + name), name);
    static object? Call(string type, string method, params object?[] args) => Check.NotNull(T(type).GetMethod(method, Static), method).Invoke(null, args);
    static object? Helper(Type type, string method, params object?[] args) => type.GetMethod(method, Static)!.Invoke(null, args);
    static object? Get(object obj, string name) => obj.GetType().GetProperty(name, Instance)!.GetValue(obj);
    static void Set(object obj, string name, object value) => FleshStatTests.Set(obj, name, value);
    static X Blank<X>() => (X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    public sealed class World
    {
        public readonly ReforgeEmberWritTests.World W = new();
        public Pawn Pawn => W.Caster;
        public Pawn Target => W.Target;
        public readonly Need_Mana Mana;
        public readonly object Registry, Selectors, Archive;
        public readonly MagicData Classic = new() { MagicUserXP = 135 };
        public World(float total = 1, float nominal = 1, int rank = 1, string doctrine = "DoctrineB", int doctrineRank = 0)
        {
            Pawn.ageTracker = new Pawn_AgeTracker(Pawn); Set(Pawn.ageTracker, "ageBiologicalTicksInt", 20L * 3600000L);
            Pawn.needs = Blank<Pawn_NeedsTracker>(); Set(Pawn.needs, "pawn", Pawn); Set(Pawn.needs, "needs", new List<Need>());
            Mana = Blank<Need_Mana>(); Set(Mana, "pawn", Pawn);
            Mana.def = DefDatabase<NeedDef>.GetNamedSilentFail("TM_Mana");
            if (Mana.def == null) { Mana.def = new NeedDef { defName = "TM_Mana" }; DefDatabase<NeedDef>.Add(Mana.def); }
            Pawn.needs.AllNeeds.Add(Mana);
            var comp = new CompAbilityUserMagic { parent = Pawn, maxMP = nominal }; Set(comp, "magicData", Classic);
            Set(Pawn, "comps", new List<ThingComp> { comp }); TM_Calc.InvalidateCompCache(Pawn); Mana.CurLevel = total;
            var ledger = Helper(typeof(ReforgeTreeTests), "Earn", 319, "InnerFire")!;
            foreach (var line in new[] { ("ActiveA", 1), ("ActiveB", rank), (doctrine, doctrineRank) })
                for (int i = 0; i < line.Item2; i++) Check.Equal(true, (bool)ledger.GetType().GetMethod("PurchaseRank")!.Invoke(ledger, ["InnerFire", line.Item1, false])!, "purchase authored rank");
            Archive = Call("PawnCareerRepository", "Attach", Pawn, ledger)!;
            Registry = Helper(typeof(ReforgeAuthorityTests), "Registry", (object)new object[] { Helper(typeof(ReforgeAuthorityTests), "Entry", "fire", "InnerFire", "fire.reforge", "v1", "Ready", null)! })!;
            Selectors = Helper(typeof(ReforgeAuthorityTests), "Items", "CareerSelector", new object[] { Helper(typeof(ReforgeAuthorityTests), "Selector", "Fire")! })!;
            Archive.GetType().GetMethod("AttachBinding", Instance)!.Invoke(Archive, [Helper(typeof(ReforgeAuthorityTests), "Resolution", Registry, "Reforge")]);
        }
        public string Cast(long sequence = 1, Pawn[]? targets = null, string mode = "Reforge", object? registry = null)
            => Call("PaidEmberWritCast", "TryExecute", Pawn, sequence, targets ?? [Target], registry ?? Registry, mode, Selectors)!.ToString()!;
        public string Firebreak(long sequence = 1) => Call("PaidFirebreakCast", "TryExecute", Pawn, sequence, new[] { Pawn.Position }, Registry, "Reforge", Selectors)!.ToString()!;
        public object CurrentArchive => Call("PawnCareerRepository", "TryGet", Pawn)!;
        public object? Receipt(string ability = "EmberWrit") => Get(CurrentArchive, ability + "Cast");
        public bool Marked(Pawn? target = null) => (bool)Call("EmberWrit", "HasOwnActiveMark", Pawn, target ?? Target, Find.TickManager.TicksGame)!;
        public void Tick(int tick) => Set(Find.TickManager, "ticksGameInt", tick);
        public BoundaryFire Fire(Action boundary)
        {
            W.Map.reservationManager = new Verse.AI.ReservationManager(W.Map); W.Map.physicalInteractionReservationManager = new PhysicalInteractionReservationManager();
            W.Map.designationManager = Blank<DesignationManager>(); Set(W.Map.designationManager, "thingDesignations", new Dictionary<Thing, List<Designation>>());
            var def = Blank<ThingDef>(); def.defName = "PaidWritHeadlessFire"; def.destroyable = true; def.size = new(1, 1);
            var fire = new BoundaryFire { def = def, Boundary = boundary }; Set(fire, "mapIndexOrState", (sbyte)0); Set(fire, "positionInt", Pawn.Position); W.Map.thingGrid.Register(fire); return fire;
        }
    }
    public sealed class BoundaryFire : Fire
    {
        public Action Boundary = null!;
        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish) { Boundary(); Map.thingGrid.Deregister(this); Set(this, "mapIndexOrState", (sbyte)-1); }
    }
    static Action? effectBoundary;
    static void EffectBoundary() => effectBoundary?.Invoke();
    sealed class EffectHook : IDisposable
    {
        readonly object harmony; readonly string id = "paid.writ.tests." + Guid.NewGuid();
        public EffectHook()
        {
            var asm = Assembly.Load("0Harmony"); var ht = asm.GetType("HarmonyLib.Harmony")!; var hm = asm.GetType("HarmonyLib.HarmonyMethod")!;
            harmony = Activator.CreateInstance(ht, id)!;
            ht.GetMethod("Patch")!.Invoke(harmony, [T("EmberWrit").GetNestedType("Prepared", BindingFlags.NonPublic)!.GetMethod("Apply", Instance), Activator.CreateInstance(hm, typeof(ReforgePaidEmberWritTests).GetMethod(nameof(EffectBoundary), Static)!), null, null, null]);
        }
        public void Dispose() { effectBoundary = null; harmony.GetType().GetMethod("UnpatchAll")!.Invoke(harmony, [id]); }
    }
    static void Run(Action<World> body, float total = 1, float nominal = 1, int rank = 1, string doctrine = "DoctrineB", int doctrineRank = 0)
    {
        var game = Current.Game; var culture = System.Globalization.CultureInfo.CurrentCulture;
        var needs = DefDatabase<NeedDef>.AllDefsListForReading.ToArray(); var damage = DefDatabase<DamageDef>.AllDefsListForReading.ToArray();
        try { CultureInfoUtility.EnsureEnglish(); body(new World(total, nominal, rank, doctrine, doctrineRank)); }
        finally { Current.Game = game; System.Globalization.CultureInfo.CurrentCulture = culture; DefDatabase<NeedDef>.Clear(); foreach (var d in needs) DefDatabase<NeedDef>.Add(d); DefDatabase<DamageDef>.Clear(); foreach (var d in damage) DefDatabase<DamageDef>.Add(d); }
    }
    public sealed class Envelope : IExposable
    {
        readonly World w;
        public Envelope(World world) { w = world; }
        public void ExposeData() { Call("PawnCareerRepository", "Expose", w.Pawn); w.Mana.ExposeData(); Call("EmberWrit", "Expose", w.Target); }
    }
    static string Save(RuntimeFixture f, World w)
    {
        string path = Path.Combine(f.WorkingDirectory, "paid-writ-save.xml"); var e = new Envelope(w);
        try { Scribe.saver.InitSaving(path, "root"); Scribe_Deep.Look(ref e, "data", w); Scribe.saver.loadIDsErrorsChecker.RegisterDeepSaved(w.Pawn, "caster"); Scribe.saver.FinalizeSaving(); }
        finally { Scribe.ForceStop(); }
        return File.ReadAllText(path);
    }
    static void Load(RuntimeFixture f, World w, string xml)
    {
        string path = Path.Combine(f.WorkingDirectory, "paid-writ-load.xml"); File.WriteAllText(path, xml); Envelope? e = null;
        try { Scribe.loader.InitLoading(path); Scribe_Deep.Look(ref e, "data", w); var directory = typeof(CrossRefHandler).GetField("loadedObjectDirectory", Instance)!.GetValue(Scribe.loader.crossRefs)!; directory.GetType().GetMethod("RegisterLoaded")!.Invoke(directory, [w.Pawn]); Scribe.loader.FinalizeLoading(); }
        finally { Scribe.ForceStop(); }
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgePaidWrit.FixtureBaseline", f => Run(w => { Check.Equal(1f, w.Mana.CurLevel, "actual native balance"); Check.Equal(true, (bool)Get(w.Archive, "IsValid")!, "valid authored build and binding"); Check.Equal(true, (bool)Call("EmberWrit", "TryMark", w.Pawn, 1, 0, new[] { w.Target }, 100)!, "existing primitive fixture works"); Load(f, w, Save(f, w)); Check.Equal(true, w.Marked(), "real Scribe caster reference"); }));
        foreach (float nominal in new[] { 1f, 1.5f }) foreach (float factor in new[] { 1f, 1.8f })
            yield return new($"ReforgePaidWrit.Payment.{nominal}.{factor}", f => Run(w => { float before = w.Mana.CurLevel; Check.Equal("Success", w.Cast(), "paid transaction"); Check.Equal(before - .25f * nominal, w.Mana.CurLevel, "native nominal debit"); Check.Equal(true, w.Marked(), "effect applied"); Check.Equal(2500, (int)Get(w.Receipt()!, "CooldownUntil")!, "authored 2400 ticks"); Check.Equal("Refused", w.Cast(), "single payment"); Check.Equal(before - .25f * nominal, w.Mana.CurLevel, "no replay debit"); Check.Equal(135, w.Classic.MagicUserXP, "Classic XP unchanged"); }, nominal * factor, nominal));
        foreach (bool writFirst in new[] { false, true })
            yield return new("ReforgePaidWrit.Independent." + writFirst, f => Run(w => { Check.Equal("Success", writFirst ? w.Cast() : w.Firebreak(), "first ability"); Check.Equal("Success", writFirst ? w.Firebreak() : w.Cast(), "second same-tick ability"); Check.Equal(.55f, w.Mana.CurLevel, "independent authored costs"); Check.Equal(1900, (int)Get(w.Receipt("Firebreak")!, "CooldownUntil")!, "legacy deadline"); Load(f, w, Save(f, w)); Check.Equal(.55f, w.Mana.CurLevel, "separate real need persistence"); Check.Equal(true, w.Marked(), "saved mark reference"); w.Tick(1899); Check.Equal("Refused", w.Firebreak(2), "early firebreak"); w.Tick(1900); Check.Equal("Success", w.Firebreak(2), "exact firebreak deadline"); Check.Equal("Refused", w.Cast(2), "Writ still cooling"); w.Tick(2499); Check.Equal("Refused", w.Cast(2), "early Writ"); w.Tick(2500); Check.Equal("Refused", w.Cast(1), "old sequence stays consumed"); Check.Equal("Refused", w.Cast(3), "cannot skip Writ sequence"); Check.Equal("Success", w.Cast(2), "exact Writ deadline"); }));
        foreach (int rank in new[] { 1, 2, 3 }) foreach (int doctrine in new[] { 0, 1, 2, 3 })
            yield return new($"ReforgePaidWrit.Ranks.{rank}.{doctrine}", f => Run(w => { var targets = Enumerable.Range(0, rank).Select(i => w.W.Pawn(10 + i, w.W.Enemy, new(6 + i, 0, 6))).ToArray(); Check.Equal("Success", w.Cast(targets: targets), "derived ActiveB"); w.Tick(699 + doctrine * 120); foreach (var target in targets) Check.Equal(true, w.Marked(target), "DoctrineB extension"); w.Tick(700 + doctrine * 120); foreach (var target in targets) Check.Equal(false, w.Marked(target), "exclusive expiry"); }, rank: rank, doctrineRank: doctrine));
        yield return new("ReforgePaidWrit.DoctrineAExcluded", f => Run(w => { Check.Equal("Success", w.Cast(), "cast"); w.Tick(700); Check.Equal(false, w.Marked(), "DoctrineA is not Writ duration"); }, doctrine: "DoctrineA", doctrineRank: 3));
        foreach (string bad in new[] { "insufficient", "missingNeed", "rank0", "downed", "dead", "unspawned", "duplicate", "lateRange", "wall", "friendly", "targetDowned", "null", "classic", "sequence0", "skip", "overflow", "negativeClock" })
            yield return new("ReforgePaidWrit.Refuse." + bad, f => Run(w => {
                Pawn[] targets = [w.Target]; if (bad == "insufficient") w.Mana.CurLevel = .1f; if (bad == "missingNeed") w.Pawn.needs.AllNeeds.Clear();
                if (bad is "downed" or "dead") Set(w.Pawn.health, "healthState", bad == "dead" ? PawnHealthState.Dead : PawnHealthState.Down);
                if (bad == "unspawned") Set(w.Pawn, "mapIndexOrState", (sbyte)-1); if (bad == "duplicate") targets = [w.Target, w.Target];
                if (bad == "lateRange") targets = [w.Target, w.W.Pawn(4, w.W.Enemy, new(35, 0, 5))]; if (bad == "wall") { w.W.Wall(); targets = [w.Target, w.W.Pawn(4, w.W.Enemy, new(10, 0, 5))]; }
                if (bad == "friendly") Set(w.Target, "factionInt", w.Pawn.Faction); if (bad == "targetDowned") Set(w.Target.health, "healthState", PawnHealthState.Down);
                if (bad == "null") targets = [w.Target, null!]; if (bad == "overflow") w.Tick(int.MaxValue - 2399); if (bad == "negativeClock") w.Tick(-1);
                float before = w.Mana.CurLevel; string saved = Save(f, w);
                Check.Equal("Refused", w.Cast(bad == "sequence0" ? 0 : bad == "skip" ? 2 : 1, targets, bad == "classic" ? "Classic" : "Reforge"), "precommit rejection");
                Check.Equal(before, w.Mana.CurLevel, "no debit"); Check.Equal(saved, Save(f, w), "no receipt/mark mutation"); Check.Equal(false, w.Marked(), "no partial mark");
            }, rank: bad == "rank0" ? 0 : 2));
        foreach (string form in new[] { "neither", "firebreak", "writ", "both" })
            yield return new("ReforgePaidWrit.RoundTrip." + form, f => Run(w => { if (form is "firebreak" or "both") Check.Equal("Success", w.Firebreak(), "Firebreak"); if (form is "writ" or "both") Check.Equal("Success", w.Cast(), "Writ"); var xml = Save(f, w); float amount = w.Mana.CurLevel; Load(f, w, xml); Check.Equal(true, (bool)Get(w.CurrentArchive, "IsValid")!, "valid explicit slots"); Check.Equal(amount, w.Mana.CurLevel, "native saved amount"); Check.Equal(form is "firebreak" or "both", w.Receipt("Firebreak") != null, "Firebreak slot presence"); Check.Equal(form is "writ" or "both", w.Receipt() != null, "Writ slot presence"); }));
        foreach (string slot in new[] { "firebreak", "emberWrit" }) foreach (string bad in new[] { "missing", "null", "duplicate", "schema", "sequence", "status", "deadline", "ability", "nested", "marker", "falseMarker", "duplicateMarker", "nullMarker", "nestedMarker", "overflow", "duplicateScalar", "nullScalar", "swap" })
            yield return new($"ReforgePaidWrit.Corrupt.{slot}.{bad}", f => Run(w => {
                Check.Equal("Success", w.Firebreak(), "Firebreak accepted"); Check.Equal("Success", w.Cast(), "Writ accepted"); var x = new XmlDocument(); x.LoadXml(Save(f, w)); var n = x.SelectSingleNode("/root/data/TM_ReforgeCareer/" + slot + "Cast")!; var parent = n.ParentNode!; var marker = parent.SelectSingleNode(slot == "firebreak" ? "castCommitted" : "emberWritCommitted")!;
                switch (bad) {
                    case "missing": parent.RemoveChild(n); break; case "null": n.RemoveAll(); ((XmlElement)n).SetAttribute("IsNull", "True"); break; case "duplicate": parent.AppendChild(n.CloneNode(true)); break;
                    case "marker": marker.InnerText = "bad"; break; case "falseMarker": marker.InnerText = "false"; break; case "duplicateMarker": parent.AppendChild(marker.CloneNode(true)); break;
                    case "nullMarker": ((XmlElement)marker).SetAttribute("IsNull", "True"); break; case "nestedMarker": marker.InnerXml = "<v>true</v>"; break;
                    case "nested": n.SelectSingleNode("sequence")!.InnerXml = "<v>1</v>"; break;
                    case "ability": n.SelectSingleNode("abilityId")!.InnerText = "InnerFire.Other"; break;
                    case "overflow": n.SelectSingleNode("lastTick")!.InnerText = int.MaxValue.ToString(); break;
                    case "duplicateScalar": n.AppendChild(n.SelectSingleNode("sequence")!.CloneNode(true)); break;
                    case "nullScalar": ((XmlElement)n.SelectSingleNode("sequence")!).SetAttribute("IsNull", "True"); break;
                    case "swap": n.InnerXml = parent.SelectSingleNode(slot == "firebreak" ? "emberWritCast" : "firebreakCast")!.InnerXml; break;
                    default: n.SelectSingleNode(bad == "deadline" ? "cooldownUntil" : bad)!.InnerText = bad == "sequence" ? "-1" : "99"; break;
                }
                Load(f, w, x.OuterXml); w.Tick(2500); Check.Equal("Refused", w.Cast(2), "invalid archive rejects Writ"); Check.Equal("Refused", w.Firebreak(2), "invalid archive rejects Firebreak"); float amount = w.Mana.CurLevel; Load(f, w, Save(f, w)); Check.Equal(false, (bool)Get(w.CurrentArchive, "IsValid")!, "sticky invalid across resave"); Check.Equal("Refused", w.Cast(2), "resave cannot repair"); Check.Equal(amount, w.Mana.CurLevel, "no corruption debit");
            }));
        foreach (string bad in new[] { "tick", "casterMove", "targetMove", "state" })
            yield return new("ReforgePaidWrit.PreparedInvalidated." + bad, f => Run(w => { object?[] args = [w.Pawn, 1, 0, new[] { w.Target }, 100, null]; Check.Equal(true, (bool)Call("EmberWrit", "TryPrepare", args)!, "prepare"); if (bad == "tick") w.Tick(101); if (bad == "casterMove") Set(w.Pawn, "positionInt", new IntVec3(6, 0, 5)); if (bad == "targetMove") Set(w.Target, "positionInt", new IntVec3(7, 0, 5)); if (bad == "state") Check.Equal(true, (bool)Call("EmberWrit", "TryMark", w.Pawn, 1, 0, new[] { w.Target }, 100)!, "intervening state"); Check.Equal(false, (bool)Call("EmberWrit", "ApplyPrepared", args[5])!, "stale capture rejected"); Check.Equal(false, (bool)Call("EmberWrit", "ApplyPrepared", args[5])!, "failed token consumed"); }));
        yield return new("ReforgePaidWrit.PreparedPureCopiedSingleUse", f => Run(w => { var targets = new[] { w.Target }; var saved = Save(f, w); object?[] args = [w.Pawn, 1, 0, targets, 100, null]; Rand.PushState(17); float expected = Rand.Value; Rand.PopState(); Rand.PushState(17); try { Check.Equal(true, (bool)Call("EmberWrit", "TryPrepare", args)!, "prepare"); Check.Equal(expected, Rand.Value, "no RNG"); } finally { Rand.PopState(); } Check.Equal(saved, Save(f, w), "no speculative state"); targets[0] = w.W.Pawn(8, w.W.Enemy, new(7, 0, 5)); Check.Equal(true, (bool)Call("EmberWrit", "ApplyPrepared", args[5])!, "copied target"); Check.Equal(true, w.Marked(), "original selection marked"); Check.Equal(false, w.Marked(targets[0]), "array mutation cannot retarget"); Check.Equal(false, (bool)Call("EmberWrit", "ApplyPrepared", args[5])!, "one use"); }));
        yield return new("ReforgePaidWrit.SavedExecutingNeverReplayed", f => Run(w => { Check.Equal("Success", w.Cast(), "accepted"); var x = new XmlDocument(); x.LoadXml(Save(f, w)); x.SelectSingleNode("/root/data/TM_ReforgeCareer/emberWritCast/status")!.InnerText = "1"; Load(f, w, x.OuterXml); Check.Equal("Refused", w.Cast(), "no immediate replay"); w.Tick(2500); Check.Equal("Refused", w.Cast(), "old sequence never resumed"); Check.Equal(.75f, w.Mana.CurLevel, "no replay debit"); Check.Equal(false, w.Marked(), "expired effect not recreated"); Check.Equal("Success", w.Cast(2), "new sequence after exact deadline"); }));
        foreach (bool throws in new[] { false, true })
            yield return new("ReforgePaidWrit.PostDebitFault." + throws, f => Run(w => {
                int calls = 0;
                using (var hook = new EffectHook())
                {
                    effectBoundary = () => { calls++; Check.Equal(.75f, w.Mana.CurLevel, "real debit precedes effect boundary"); Check.Equal("Executing", Get(w.Receipt()!, "Status")!.ToString(), "commit precedes dispatch"); Check.Equal("Refused", w.Firebreak(), "nested reverse cross-ability guard"); if (throws) throw new InvalidOperationException("controlled Writ effect boundary fault"); Set(w.Target, "positionInt", new IntVec3(7, 0, 5)); };
                    Check.Equal("Faulted", w.Cast(), "postcommit failure");
                }
                Check.Equal(1, calls, "effect dispatched once"); Check.Equal(.75f, w.Mana.CurLevel, "no refund"); Check.Equal(false, w.Marked(), "no invalidated effect"); Check.Equal("Faulted", Get(w.Receipt()!, "Status")!.ToString(), "fault retained"); Check.Equal(2500, (int)Get(w.Receipt()!, "CooldownUntil")!, "fault retains deadline");
                if (throws) Check.Equal(true, ((string)Get(w.Receipt()!, "FaultDiagnostic")!).Contains("controlled Writ effect boundary fault"), "bounded original diagnostic");
                Check.Equal("Success", w.Firebreak(), "guard releases for sequential other ability");
                Load(f, w, Save(f, w)); Check.Equal("Faulted", Get(w.Receipt()!, "Status")!.ToString(), "fault persists"); Check.Equal("Refused", w.Cast(), "no reload retry"); w.Tick(2499); Check.Equal("Refused", w.Cast(2), "fault cooldown enforced"); w.Tick(2500); Check.Equal("Refused", w.Cast(), "old attempt never replays"); Check.Equal("Success", w.Cast(2), "next accepted after deadline"); Check.Equal(1, calls, "original failure never dispatched again");
            }));
        foreach (bool throws in new[] { false, true })
            yield return new("ReforgePaidWrit.NativeCrossAbilityGuard." + throws, f => Run(w => {
                w.Fire(() => { Check.Equal(.8f, w.Mana.CurLevel, "Firebreak debit before native callback"); Check.Equal("Refused", w.Cast(), "same pawn nested Writ refused"); Check.Equal<object?>(null, w.Receipt(), "no Writ commitment"); Check.Equal(false, w.Marked(), "no nested mark"); if (throws) throw new InvalidOperationException("cross-ability native fault"); });
                Check.Equal(throws ? "Faulted" : "Success", w.Firebreak(), "native boundary result"); Check.Equal("Success", w.Cast(), "sequential Writ after finally release"); Check.Equal(.55f, w.Mana.CurLevel, "only two accepted payments");
            }));
        foreach (string bad in new[] { "absent", "unbound", "provider", "lineage", "owner", "pending", "foundation" })
            yield return new("ReforgePaidWrit.Authority." + bad, f => Run(w => {
                object? registry = null;
                if (bad is "pending" or "foundation") registry = Helper(typeof(ReforgeAuthorityTests), "Registry", (object)new object[] { Helper(typeof(ReforgeAuthorityTests), "Entry", "fire", "InnerFire", bad == "foundation" ? "foundation-classic-v1" : "fire.reforge", "v1", bad == "pending" ? "Pending" : "Ready", null)! });
                else { var x = new XmlDocument(); x.LoadXml(Save(f, w)); var archive = x.SelectSingleNode("/root/data/TM_ReforgeCareer")!; if (bad == "absent") archive.ParentNode!.RemoveChild(archive); else if (bad == "unbound") { archive.RemoveChild(archive.SelectSingleNode("binding")!); archive.RemoveChild(archive.SelectSingleNode("bindingCommitted")!); } else archive.SelectSingleNode(bad == "owner" ? "originalPawnId" : bad == "lineage" ? "binding/lineageId" : "binding/providerId")!.InnerText = "other"; Load(f, w, x.OuterXml); }
                var before = Save(f, w); Check.Equal("Refused", w.Cast(registry: registry), "actual authority required"); Check.Equal(1f, w.Mana.CurLevel, "authority does not pay"); Check.Equal(false, w.Marked(), "authority does not mark"); Check.Equal(before, Save(f, w), "no enrollment or repair");
            }));
        foreach (string shape in new[] { "invalid", "unready", "stale", "capacity", "expired" })
            yield return new("ReforgePaidWrit.PrepareStatePure." + shape, f => Run(w => {
                var table = T("EmberWrit").GetField("States", Static)!.GetValue(null)!; var stateType = T("EmberWrit").GetNestedType("State", BindingFlags.NonPublic)!; var state = Activator.CreateInstance(stateType, true)!;
                if (shape == "invalid") Set(state, "Invalid", true); if (shape == "unready") Set(state, "Ready", false); if (shape == "stale") Set(state, "RecordedTick", 101);
                var marks = (System.Collections.IList)stateType.GetField("Marks", Instance)!.GetValue(state)!;
                if (shape is "capacity" or "expired") for (int i = 0; i < 128; i++) { var mark = Activator.CreateInstance(T("EmberWrit").GetNestedType("Mark", BindingFlags.NonPublic)!, true)!; Set(mark, "Caster", w.W.Pawn(100 + i, w.Pawn.Faction, new(5, 0, 6))); Set(mark, "Rank", 1); Set(mark, "Expiry", shape == "expired" ? 99 : 500); marks.Add(mark); }
                table.GetType().GetMethod("Add")!.Invoke(table, [w.Target, state]); int count = marks.Count; object?[] args = [w.Pawn, 1, 0, new[] { w.Target }, 100, null];
                Check.Equal(shape == "expired", (bool)Call("EmberWrit", "TryPrepare", args)!, "projected state validation"); Check.Equal(count, marks.Count, "no pruning during prepare"); Check.Equal(1f, w.Mana.CurLevel, "no preparation debit");
                if (shape != "expired") { Check.Equal("Refused", w.Cast(), "paid boundary rejects state"); Check.Equal<object?>(null, w.Receipt(), "no receipt"); Check.Equal(count, marks.Count, "paid refusal keeps state"); }
            }));
        yield return new("ReforgePaidWrit.UnknownPolicyRefused", f => Run(w => { object?[] args = [w.Pawn, "InnerFire.Unknown", null]; Check.Equal(false, (bool)Call("NativeManaPayment", "TryPrepareFor", args)!, "closed authored price"); Check.Equal(1f, w.Mana.CurLevel, "no arbitrary price"); }));
        yield return new("ReforgePaidWrit.PreparedCasterDowned", f => Run(w => { object?[] args = [w.Pawn, 1, 0, new[] { w.Target }, 100, null]; Check.Equal(true, (bool)Call("EmberWrit", "TryPrepare", args)!, "healthy caster prepared"); Set(w.Pawn.health, "healthState", PawnHealthState.Down); Check.Equal(false, (bool)Call("EmberWrit", "ApplyPrepared", args[5])!, "changed caster state rejected"); Check.Equal(false, w.Marked(), "no mark from stale caster state"); }));
        yield return new("ReforgePaidWrit.OwnedFireboltImpact", f => {
            var needs = DefDatabase<NeedDef>.AllDefsListForReading.ToArray();
            try { ReforgeFireboltTests.Run(w => {
                Check.Equal(true, (bool)w.Ledger.GetType().GetMethod("PurchaseRank")!.Invoke(w.Ledger, ["InnerFire", "ActiveB", false])!, "actual Writ purchase");
                var pawn = w.Caster; pawn.ageTracker = new Pawn_AgeTracker(pawn); Set(pawn.ageTracker, "ageBiologicalTicksInt", 20L * 3600000L);
                pawn.needs = Blank<Pawn_NeedsTracker>(); Set(pawn.needs, "pawn", pawn); Set(pawn.needs, "needs", new List<Need>());
                var mana = Blank<Need_Mana>(); Set(mana, "pawn", pawn); mana.def = DefDatabase<NeedDef>.GetNamedSilentFail("TM_Mana"); if (mana.def == null) { mana.def = new NeedDef { defName = "TM_Mana" }; DefDatabase<NeedDef>.Add(mana.def); } pawn.needs.AllNeeds.Add(mana);
                var comp = new CompAbilityUserMagic { parent = pawn, maxMP = 1 }; Set(comp, "magicData", new MagicData { MagicUserXP = 135 }); Set(pawn, "comps", new List<ThingComp> { comp }); TM_Calc.InvalidateCompCache(pawn); mana.CurLevel = 1;
                Check.Equal("Success", Call("PaidEmberWritCast", "TryExecute", pawn, 1L, new[] { w.Target }, w.Registry, "Reforge", w.Selectors)!.ToString(), "paid mark"); Check.Equal(.75f, mana.CurLevel, "actual Writ debit");
                Check.Equal(true, w.Stamp(), "trusted already-spawned owned projectile"); w.Impact();
                var hits = (System.Collections.IList)typeof(ReforgeFireboltTests).GetField("Hits", Static)!.GetValue(null)!; Check.Equal(2, hits.Count, "native hit plus exactly one bonus");
                var first = (ValueTuple<Thing, DamageInfo>)hits[0]!; var bonus = (ValueTuple<Thing, DamageInfo>)hits[1]!;
                Check.Equal(22f, first.Item2.Amount, "Controlled Burn follows paid own mark"); Check.Equal(8f, bonus.Item2.Amount, "fixed unscaled bonus"); Check.Equal("TM_ReforgeEmberWritBurn", bonus.Item2.Def.defName, "owned synthetic burn");
                Check.Equal(false, (bool)Call("EmberWrit", "HasOwnActiveMark", pawn, w.Target, 100)!, "one mark consumed"); w.Impact(); Check.Equal(2, hits.Count, "no repeated bonus"); Check.Equal(.75f, mana.CurLevel, "impact adds no launch debit");
            }, passive: 5); }
            finally { DefDatabase<NeedDef>.Clear(); foreach (var d in needs) DefDatabase<NeedDef>.Add(d); }
        });
    }
}
