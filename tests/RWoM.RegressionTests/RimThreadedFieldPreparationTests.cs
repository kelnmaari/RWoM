using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using TorannMagic.Odyssey;
using Verse;

namespace RWoM.RegressionTests;

internal static class RimThreadedFieldPreparationTests
{
    private const string PackageId = "kazenokizu.rimthreaded";
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly MethodInfo ContentPrefix = typeof(MagicalFieldTickPatch).GetMethod(nameof(MagicalFieldTickPatch.Prefix))!;
    private static readonly string[] Fields =
    [
        "MapComponent_ManaNetwork", "MapComponent_MagicalAtmosphere", "MapComponent_MagicalThermal",
        "MapComponent_MagicalCombat", "MapComponent_GrandAtmosphereDome"
    ];
    private static Scope? observing;

    public static IEnumerable<TestCase> Cases()
    {
        yield return new("RimThreadedFieldPreparation.ExactOptionalActivation", ExactOptionalActivation);
        yield return new("RimThreadedFieldPreparation.GateBeforeHookKeepsNativePrefix", GateBeforeHookKeepsNativePrefix);
        yield return new("RimThreadedFieldPreparation.ConcurrentListsAfterMainPreparation", ConcurrentListsAfterMainPreparation);
        yield return new("RimThreadedFieldPreparation.ReceiptGameTickAndManagerScope", ReceiptGameTickAndManagerScope);
        yield return new("RimThreadedFieldPreparation.RejectsMismatchedManagerAndWorkerPreparation", RejectsMismatchedManagerAndWorkerPreparation);
        yield return new("RimThreadedFieldPreparation.FailedPreparationPublishesNothingAndRestoresDepth", FailedPreparationPublishesNothingAndRestoresDepth);
        yield return new("RimThreadedFieldPreparation.ClockOrGameChangedDuringPreparation", ClockOrGameChangedDuringPreparation);
        yield return new("RimThreadedFieldPreparation.MainThreadAndInactiveFallbackRemainNative", MainThreadAndInactiveFallbackRemainNative);
    }

    private static void ExactOptionalActivation(RuntimeFixture f)
    {
        using var s = new Scope(false);
        foreach (var ids in new[] { Array.Empty<string>(), new[] { "majorhoff.rimthreaded" }, new[] { "rimthreaded", "other.threading" } })
        {
            s.Active(ids);
            Check.Equal(false, s.PrepareHook(), "other threading packages cannot enable vendor hook");
            Check.Equal(false, s.PrepareGate(), "other threading packages cannot enable native gate");
            Check.Equal(true, s.Target() == null, "inactive package resolves no target");
            s.Workers(1);
        }
        s.Counts(3, "absent optional package leaves real Content prefix running");
        s.Active(PackageId);
        Check.Equal(true, s.PrepareGate(), "only the exact subscribed package enables optional gate");
        // Do not load/initialize downloaded RT code. Its live target is deliberately
        // absent in this headless process; metadata/source inspection owns presence.
        Check.Equal(true, s.Target() == null, "missing optional method is a supported state");
        Check.Equal(false, s.PrepareHook(), "missing method does not install the dispatch hook");
        Check.Equal(false, s.Adapter.Assembly.GetReferencedAssemblies().Any(a => a.Name == "RimThreaded"), "no hard vendor assembly reference");
        s.InstallGate();
        s.Workers(1);
        s.Counts(4, "a gate installed without a hook cannot disable preparation");
    }

    private static void GateBeforeHookKeepsNativePrefix(RuntimeFixture f)
    {
        using var s = new Scope();
        Check.Equal(true, s.Receipt == null, "startup has no successful preparation receipt");
        s.Workers(12, 8);
        s.Counts(96, "concurrent normal rare and long invocations run without a hook receipt");
        Check.Equal(true, s.Receipt == null, "native fallback does not forge a dispatch receipt");
        Console.WriteLine("CONTROL: without a preparation receipt, 96 concurrent native-prefix calls reach each of five field boundaries (not a reproduced collection-corruption crash).");
    }

    private static void ConcurrentListsAfterMainPreparation(RuntimeFixture f)
    {
        ExistingTickListWrapperObservesLaterGate();
        using var s = new Scope();
        s.OnBoundary = () =>
        {
            Check.Equal(true, s.Receipt == null, "no success receipt is visible while original prefix is still running");
            Check.Equal(1, s.Depth, "main preparation uses the scoped ThreadStatic bypass");
            s.PrepareMain(); // A reentrant callback cannot duplicate prepayment.
        };
        s.PrepareMain();
        s.Counts(1, "five fields prepared before consumer release");
        Check.Equal(true, s.Threads.Keys.All(id => id == Environment.CurrentManagedThreadId), "payments occur on main thread");
        var first = Check.NotNull(s.Receipt, "successful main preparation publishes receipt");
        for (int list = 0; list < 4; list++) s.PrepareMain();
        Check.Same(first, s.Receipt!, "same game tick reuses immutable receipt");
        s.Workers(12, 8);
        s.Counts(1, "concurrent real Content prefixes skip after main preparation, including separate map work");
        s.Tick++;
        s.PrepareMain();
        s.Workers(12, 8);
        s.Counts(2, "next tick prepays once before all worker lists");
        Check.Equal(false, ReferenceEquals(first, s.Receipt), "next tick receives a distinct immutable publication");
    }

    private static void ExistingTickListWrapperObservesLaterGate()
    {
        using var s = new Scope(installGate: false);
        s.InstallNativeTickListPrefix();
        var list = (TickList)RuntimeHelpers.GetUninitializedObject(typeof(TickList));
        // Warm the already-generated wrapper before the prefix itself is patched,
        // matching Content startup preceding the optional Integrations gate.
        RunWorkers(1, list.Tick);
        s.Counts(1, "real TickList wrapper reaches Content before gate installation");
        s.InstallGate();
        RunWorkers(1, list.Tick);
        s.Counts(2, "later gate still permits native wrapper without a receipt");
        s.PrepareMain();
        s.Counts(3, "main preparation runs the original Content prefix once");
        RunWorkers(12, () => { for (int i = 0; i < 8; i++) list.Tick(); });
        s.Counts(3, "existing TickList wrapper observes later Content gate on concurrent workers");
        s.Tick++;
        s.PrepareMain();
        RunWorkers(3, list.Tick);
        s.Counts(4, "same native wrapper observes the next tick's preparation receipt");
    }

    private static bool SkipNativeTickListBody() => false;

    private static void ReceiptGameTickAndManagerScope(RuntimeFixture f)
    {
        using var s = new Scope();
        s.PrepareMain();
        s.Tick++;
        s.Workers(1);
        s.Counts(2, "old tick cannot suppress current tick's native prefix");
        s.PrepareMain();
        s.Workers(3);
        s.Counts(3, "new tick receipt suppresses only after new preparation");
        var priorGame = Current.Game;
        var manager = priorGame.tickManager;
        var other = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
        other.tickManager = manager; // Same manager and tick, but a new game owner.
        Set(other, "maps", new List<Map> { s.Map });
        Current.Game = other;
        s.Workers(1);
        s.Counts(4, "same tick and manager from a different game cannot reuse receipt");
        s.PrepareMain();
        s.Workers(3);
        s.Counts(5, "replacement game obtains its own receipt");
        other.tickManager = new TickManager();
        s.Tick = 61;
        s.Workers(1);
        s.Counts(6, "same game and tick with a different manager cannot reuse receipt");
    }

    private static void RejectsMismatchedManagerAndWorkerPreparation(RuntimeFixture f)
    {
        using var s = new Scope();
        Check.Equal(true, UnityData.IsInMainThread, "fixture owns the native Unity main-thread identity");
        s.PrepareMain(new TickManager());
        Check.Equal(true, s.Receipt == null, "unowned manager cannot certify current clock");
        s.Counts(0, "mismatched manager does not prepay against Find.TickManager");
        RunWorkers(1, () =>
        {
            Check.Equal(false, UnityData.IsInMainThread, "real worker differs from captured native Unity main thread");
            s.PrepareMain();
        });
        Check.Equal(true, s.Receipt == null, "worker cannot publish a main-thread receipt");
        s.Counts(0, "worker callback does not prepay");
        s.Workers(1);
        s.Counts(1, "rejected callback leaves ordinary native fallback enabled");
        s.PrepareMain();
        var valid = s.Receipt;
        s.PrepareMain(new TickManager());
        Check.Same(valid!, s.Receipt!, "unrelated manager cannot replace a valid current receipt");
        s.Workers(3);
        s.Counts(2, "valid current receipt remains usable");
    }

    private static void FailedPreparationPublishesNothingAndRestoresDepth(RuntimeFixture f)
    {
        using var s = new Scope();
        s.PrepareMain();
        s.Tick++;
        var components = s.Map.components;
        s.Map.components = null!; // Actual GetComponent fails outside Content's payment catches.
        Exception? failure = null;
        try { s.PrepareMain(); }
        catch (Exception exception) { failure = exception; }
        finally { s.Map.components = components; }
        Check.Equal(true, failure is NullReferenceException, "escaping original-prefix failure propagates before dispatch");
        Check.Equal(true, s.Receipt == null, "failed preparation clears previous tick's success and publishes nothing");
        Check.Equal(0, s.Depth, "failure always restores ThreadStatic bypass depth");
        s.Workers(1);
        s.Counts(2, "failed main attempt cannot suppress native worker prefix");
        s.PrepareMain();
        s.Workers(3);
        s.Counts(3, "later successful retry prepares once and enables gate");
    }

    private static void ClockOrGameChangedDuringPreparation(RuntimeFixture f)
    {
        using var s = new Scope();
        s.OnBoundary = () => s.Tick++;
        s.PrepareMain();
        Check.Equal(true, s.Receipt == null, "clock drift during original prefix is not certified");
        s.Workers(1);
        s.Counts(2, "clock drift leaves native fallback enabled");
        var original = Current.Game;
        s.OnBoundary = () =>
        {
            var replacement = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
            replacement.tickManager = original.tickManager;
            Set(replacement, "maps", new List<Map> { s.Map });
            Current.Game = replacement;
        };
        s.PrepareMain();
        Check.Equal(true, s.Receipt == null, "game changed while preparing cannot receive the old pass");
        s.Workers(1);
        s.Counts(4, "new game's workers still run native fallback");
        s.PrepareMain();
        s.Workers(3);
        s.Counts(5, "stable game and clock can subsequently publish");
    }

    private static void MainThreadAndInactiveFallbackRemainNative(RuntimeFixture f)
    {
        using var s = new Scope();
        s.PrepareMain();
        Invoke(ContentPrefix);
        s.Counts(2, "gate does not take ownership of main-thread native prefix");
        s.Active();
        s.Workers(3);
        s.Counts(5, "inactive exact package never consumes a previous receipt");
        s.PrepareMain();
        s.Counts(5, "inactive hook does not prepay");
        s.Active(PackageId);
        s.Odyssey(false);
        s.Tick++;
        s.PrepareMain();
        s.Workers(1);
        s.Counts(5, "Content's own Odyssey-disabled behavior remains intact");
        Check.Equal(60, (int)s.Receipt!.GetType().GetField("Tick", All)!.GetValue(s.Receipt)!, "disabled Odyssey did not certify new tick");
    }

    private static bool CountBoundary(object __instance)
    {
        var s = observing ?? throw new InvalidOperationException("Field boundary escaped its fixture");
        int index = Array.IndexOf(Fields, __instance.GetType().Name);
        if (index < 0) throw new InvalidOperationException("Unexpected field component");
        Interlocked.Increment(ref s.Calls[index]);
        s.Threads.TryAdd(Environment.CurrentManagedThreadId, 0);
        Interlocked.Exchange(ref s.OnBoundary, null)?.Invoke();
        return false; // Replace only payment boundary side effects, not Content/gate/receipt.
    }

    private static void RunWorkers(int count, Action body)
    {
        using var start = new ManualResetEventSlim();
        var errors = new ConcurrentQueue<Exception>();
        var workers = Enumerable.Range(0, count).Select(_ => new Thread(() =>
        {
            start.Wait();
            try { body(); }
            catch (Exception exception) { errors.Enqueue(exception); }
        }) { IsBackground = true }).ToArray();
        foreach (var worker in workers) worker.Start();
        start.Set();
        foreach (var worker in workers)
            if (!worker.Join(TimeSpan.FromSeconds(20))) throw new TimeoutException("Field-prefix worker did not finish");
        if (!errors.IsEmpty) throw new AggregateException(errors);
    }

    private static object? Invoke(MethodInfo method, params object?[] args)
    {
        try { return method.Invoke(null, args); }
        catch (TargetInvocationException exception) when (exception.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }

    private static void Set(object instance, string name, object value) => instance.GetType().GetField(name, All)!.SetValue(instance, value);

    private sealed class Scope : IDisposable
    {
        private readonly Game previousGame = Current.Game;
        private readonly FieldInfo active = typeof(ModsConfig).GetField("activeModsHashSet", All)!;
        private readonly FieldInfo odyssey = typeof(ModsConfig).GetField("odysseyActive", All)!;
        private readonly FieldInfo mainThread = typeof(UnityData).GetField("mainThreadId", All)!;
        private readonly object? previousActive, previousOdyssey, previousMain, previousReceipt, previousDepth;
        private readonly Scope? previousObserver = observing;
        private readonly Assembly harmonyAssembly = Assembly.Load("0Harmony");
        private readonly object harmony;
        private readonly string owner = "rwom.tests.rimthreaded-field." + Guid.NewGuid();
        private readonly FieldInfo prepared, depth;
        private readonly Type gate;
        public readonly Type Adapter;
        public readonly Map Map;
        public readonly int[] Calls = new int[5];
        public readonly ConcurrentDictionary<int, byte> Threads = new();
        public Action? OnBoundary;
        public object? Receipt => prepared.GetValue(null);
        public int Depth => (int)depth.GetValue(null)!;
        public int Tick
        {
            get => Current.Game.tickManager.TicksGame;
            set => Set(Current.Game.tickManager, "ticksGameInt", value);
        }

        public Scope(bool activePackage = true, bool installGate = true)
        {
            Adapter = Assembly.LoadFrom(Environment.GetEnvironmentVariable("RWOM_INTEGRATIONS_ASSEMBLY")!)
                .GetType("TorannMagic.Integrations.RimThreadedFieldPreparation", true)!;
            gate = Adapter.GetNestedType("ContentGate", BindingFlags.NonPublic)!;
            prepared = Adapter.GetField("prepared", All)!;
            depth = Adapter.GetField("preparationDepth", All)!;
            previousReceipt = Receipt;
            previousDepth = depth.GetValue(null);
            previousActive = active.GetValue(null);
            previousOdyssey = odyssey.GetValue(null);
            previousMain = mainThread.GetValue(null);
            harmony = Activator.CreateInstance(harmonyAssembly.GetType("HarmonyLib.Harmony")!, owner)!;
            Map = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
            try
            {
                Active(activePackage ? [PackageId] : []);
                Odyssey(true);
                mainThread.SetValue(null, Environment.CurrentManagedThreadId);
                prepared.SetValue(null, null);
                depth.SetValue(null, 0);
                Current.Game = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
                Current.Game.tickManager = new TickManager();
                Set(Current.Game, "maps", new List<Map> { Map });
                Tick = 60;
                Map.components = Fields.Select(name => (MapComponent)Activator.CreateInstance(
                    typeof(MagicalFieldTickPatch).Assembly.GetType("TorannMagic.Odyssey." + name, true)!, Map)!).ToList();
                // All map/component collections exist before starting any workers.
                observing = this;
                foreach (var component in Map.components)
                {
                    string method = component.GetType().Name == Fields[4] ? "PrepareTick" : "MapComponentTick";
                    Patch(component.GetType().GetMethod(method)!);
                }
                if (installGate) InstallGate();
            }
            catch { Dispose(); throw; }
        }

        public void Active(params string[] ids) => active.SetValue(null, new HashSet<string>(ids));
        public void Odyssey(bool enabled) => odyssey.SetValue(null, enabled);
        public bool PrepareHook() => (bool)Invoke(Adapter.GetMethod("Prepare", All)!)!;
        public bool PrepareGate() => (bool)Invoke(gate.GetMethod("Prepare", All)!)!;
        public object? Target() => Invoke(Adapter.GetMethod("TargetMethod", All)!);
        public void PrepareMain(TickManager? manager = null) => Invoke(Adapter.GetMethod("Prefix", All)!, manager ?? Current.Game.tickManager);
        public void Workers(int count, int repetitions = 1) => RunWorkers(count, () =>
        {
            for (int i = 0; i < repetitions; i++) Invoke(ContentPrefix);
        });
        public void Counts(int expected, string reason)
        {
            for (int i = 0; i < Calls.Length; i++) Check.Equal(expected, Calls[i], reason + ": " + Fields[i]);
        }
        public void InstallNativeTickListPrefix()
        {
            var processor = harmony.GetType().GetMethod("CreateClassProcessor")!.Invoke(harmony, [typeof(MagicalFieldTickPatch)])!;
            processor.GetType().GetMethod("Patch", Type.EmptyTypes)!.Invoke(processor, null);
            // Skip only vanilla TickList internals. Content's void prefix remains
            // registered first and must still execute before this original-body skip.
            var skip = Activator.CreateInstance(harmonyAssembly.GetType("HarmonyLib.HarmonyMethod")!,
                typeof(RimThreadedFieldPreparationTests).GetMethod(nameof(SkipNativeTickListBody), All)!)!;
            harmony.GetType().GetMethod("Patch")!.Invoke(harmony, [typeof(TickList).GetMethod(nameof(TickList.Tick))!, skip, null, null, null]);
        }
        public void InstallGate()
        {
            var processor = harmony.GetType().GetMethod("CreateClassProcessor")!.Invoke(harmony, [gate])!;
            processor.GetType().GetMethod("Patch", Type.EmptyTypes)!.Invoke(processor, null);
        }
        private void Patch(MethodInfo original)
        {
            var hook = Activator.CreateInstance(harmonyAssembly.GetType("HarmonyLib.HarmonyMethod")!,
                typeof(RimThreadedFieldPreparationTests).GetMethod(nameof(CountBoundary), All)!)!;
            harmony.GetType().GetMethod("Patch")!.Invoke(harmony, [original, hook, null, null, null]);
        }
        public void Dispose()
        {
            harmony.GetType().GetMethod("UnpatchAll")!.Invoke(harmony, [owner]);
            prepared.SetValue(null, previousReceipt);
            depth.SetValue(null, previousDepth);
            Current.Game = previousGame;
            active.SetValue(null, previousActive);
            odyssey.SetValue(null, previousOdyssey);
            mainThread.SetValue(null, previousMain);
            observing = previousObserver;
        }
    }
}
