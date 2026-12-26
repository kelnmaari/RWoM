using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace TorannMagic.Core
{
    /// <summary>
    /// Optional read-only check evaluated per pawn when inspecting why colonists
    /// can or cannot work at a registered or magic workbench.
    /// Implementations must not mutate pawns, bills, reservations, or buildings.
    /// </summary>
    public interface IBenchWorkerCheck
    {
        string Id { get; }
        bool AppliesTo(Thing bench);
        void Evaluate(Thing bench, Pawn pawn, WorkGiverDef workGiverDef, List<string> blockingReasons);
    }

    /// <summary>
    /// Optional reporter supplying external mod hook descriptions shown in the
    /// bench worker diagnostic window.
    /// </summary>
    public interface IBenchHookReporter
    {
        string Id { get; }
        void CollectHooks(Thing bench, List<string> lines);
    }

    /// <summary>
    /// Public registry allowing RWoM addons and third-party mods to opt custom
    /// workbenches into the "Check workers" UI, add custom blocking checks, and
    /// report Harmony hooks affecting bill execution without hard dependencies.
    /// </summary>
    public static class BenchWorkerDiagnostics
    {
        private static readonly HashSet<string> registeredBenches =
            new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, IBenchWorkerCheck> checks =
            new Dictionary<string, IBenchWorkerCheck>(StringComparer.Ordinal);
        private static readonly Dictionary<string, IBenchHookReporter> hookReporters =
            new Dictionary<string, IBenchHookReporter>(StringComparer.Ordinal);

        private static IBenchWorkerCheck[] checkSnapshot = Array.Empty<IBenchWorkerCheck>();
        private static IBenchHookReporter[] hookSnapshot = Array.Empty<IBenchHookReporter>();
        private static Action<Thing> dialogOpener;
        private static int registryVersion = 1;

        public static int RegistryVersion => System.Threading.Volatile.Read(ref registryVersion);

        private static void BumpVersion()
        {
            System.Threading.Interlocked.Increment(ref registryVersion);
        }

        private static void RebuildChecks()
        {
            if (checks.Count == 0)
            {
                checkSnapshot = Array.Empty<IBenchWorkerCheck>();
                return;
            }
            var next = new IBenchWorkerCheck[checks.Count];
            int i = 0;
            foreach (var pair in checks)
                next[i++] = pair.Value;
            checkSnapshot = next;
        }

        private static void RebuildHookReporters()
        {
            if (hookReporters.Count == 0)
            {
                hookSnapshot = Array.Empty<IBenchHookReporter>();
                return;
            }
            var next = new IBenchHookReporter[hookReporters.Count];
            int i = 0;
            foreach (var pair in hookReporters)
                next[i++] = pair.Value;
            hookSnapshot = next;
        }

        public static bool RegisterBench(string thingDefName)
        {
            if (string.IsNullOrWhiteSpace(thingDefName)) return false;
            if (!registeredBenches.Add(thingDefName)) return false;
            BumpVersion();
            return true;
        }

        public static bool UnregisterBench(string thingDefName)
        {
            if (string.IsNullOrWhiteSpace(thingDefName)) return false;
            if (!registeredBenches.Remove(thingDefName)) return false;
            BumpVersion();
            return true;
        }

        public static bool IsRegisteredBench(ThingDef def)
        {
            return def?.defName != null && registeredBenches.Contains(def.defName);
        }

        public static bool IsRegisteredBench(string thingDefName)
        {
            return !string.IsNullOrWhiteSpace(thingDefName) && registeredBenches.Contains(thingDefName);
        }

        public static bool RegisterCheck(IBenchWorkerCheck check)
        {
            if (check == null || string.IsNullOrWhiteSpace(check.Id) || checks.ContainsKey(check.Id))
                return false;
            checks.Add(check.Id, check);
            RebuildChecks();
            return true;
        }

        public static bool UnregisterCheck(string id, IBenchWorkerCheck check)
        {
            if (id == null || !checks.TryGetValue(id, out var current) || !ReferenceEquals(current, check))
                return false;
            if (!checks.Remove(id)) return false;
            RebuildChecks();
            return true;
        }

        public static void RunChecks(Thing bench, Pawn pawn, WorkGiverDef workGiverDef, List<string> blockingReasons)
        {
            if (bench == null || pawn == null || blockingReasons == null) return;
            var current = checkSnapshot;
            for (int i = 0; i < current.Length; i++)
            {
                var check = current[i];
                try
                {
                    if (check.AppliesTo(bench))
                        check.Evaluate(bench, pawn, workGiverDef, blockingReasons);
                }
                catch (Exception e)
                {
                    Log.ErrorOnce("RWoM Core bench worker check failed: " + check.Id + ": " + e,
                        GenText.StableStringHash("rwom.core.benchcheck." + check.Id));
                }
            }
        }

        public static bool RegisterHookReporter(IBenchHookReporter reporter)
        {
            if (reporter == null || string.IsNullOrWhiteSpace(reporter.Id) || hookReporters.ContainsKey(reporter.Id))
                return false;
            hookReporters.Add(reporter.Id, reporter);
            RebuildHookReporters();
            return true;
        }

        public static bool UnregisterHookReporter(string id, IBenchHookReporter reporter)
        {
            if (id == null || !hookReporters.TryGetValue(id, out var current) || !ReferenceEquals(current, reporter))
                return false;
            if (!hookReporters.Remove(id)) return false;
            RebuildHookReporters();
            return true;
        }

        public static void CollectHooks(Thing bench, List<string> lines)
        {
            if (bench == null || lines == null) return;
            var current = hookSnapshot;
            for (int i = 0; i < current.Length; i++)
            {
                var reporter = current[i];
                try
                {
                    reporter.CollectHooks(bench, lines);
                }
                catch (Exception e)
                {
                    Log.ErrorOnce("RWoM Core bench hook reporter failed: " + reporter.Id + ": " + e,
                        GenText.StableStringHash("rwom.core.benchhook." + reporter.Id));
                }
            }
        }

        public static void RegisterDialogOpener(Action<Thing> opener)
        {
            dialogOpener = opener;
        }

        public static bool OpenDialog(Thing bench)
        {
            if (bench == null || dialogOpener == null) return false;
            dialogOpener(bench);
            return true;
        }
    }
}
