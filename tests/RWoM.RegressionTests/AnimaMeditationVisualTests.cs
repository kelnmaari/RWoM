using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using UnityEngine;
using Verse;
using Verse.AI;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

internal static class AnimaMeditationVisualTests
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static bool visible;
    private static readonly List<MoteThrown> spawned = [];

    public static IEnumerable<TestCase> Cases()
    {
        yield return new("AnimaMeditationVisuals.EligibilityAndRadius", f =>
        {
            using var restore = new SceneRestore();
            var scene = Scene(f);
            Check.Equal(true, scene.pawn.Spawned, "fixture pawn is spawned");
            Check.Equal(JobDefOf.Meditate, scene.pawn.CurJobDef, "fixture pawn has the native meditate job");
            Check.Equal(true, scene.pawn.psychicEntropy.IsCurrentlyMeditating, "fixture meditation is active");
            Check.Equal(true, scene.tree.Spawned, "fixture tree is spawned");
            var method = typeof(MagicData).Assembly.GetType("TorannMagic.RoyaltyResourceRecovery")!.GetMethod("ShouldEmitAnimaMeditation", Flags);
            Check.NotNull(method, "Anima meditation has one eligibility contract");
            bool Emit() => (bool)method!.Invoke(null, [scene.pawn])!;
            Check.Equal(true, Emit(), "active meditation inside the mana bonus radius emits particles");
            Set(scene.pawn, "positionInt", new IntVec3(19, 0, 10));
            Check.Equal(false, Emit(), "outside the eight-cell radius no particles are emitted");
            Set(scene.pawn, "positionInt", new IntVec3(17, 0, 10));
            scene.pawn.jobs.curJob = JobInstance(new JobDef { defName = "Wait" });
            Check.Equal(false, Emit(), "another job does not count as meditation");
            scene.pawn.jobs.curJob = JobInstance(JobDefOf.Meditate);
            Set(scene.pawn.psychicEntropy, "lastMeditationTick", 0);
            Check.Equal(false, Emit(), "stale meditation state cannot emit particles");
            scene.pawn.psychicEntropy.Notify_Meditated();
            Check.Equal(true, Emit(), "resumed meditation resumes the effect");
            Set(scene.tree, "mapIndexOrState", (sbyte)-1);
            Check.Equal(false, Emit(), "a removed tree cannot feed the effect");
            Set(scene.tree, "mapIndexOrState", (sbyte)0);
            var royalty = typeof(ModsConfig).GetField("royaltyActive", Flags)!;
            royalty.SetValue(null, false);
            try { Check.Equal(false, Emit(), "Royalty-disabled meditation does not start the Royalty effect"); }
            finally { royalty.SetValue(null, true); }
        });
        yield return new("AnimaMeditationVisuals.ConvergingMotesPreserveGameplayRandom", f =>
        {
            using var restore = new SceneRestore();
            var scene = Scene(f);
            var method = typeof(TM_MoteMaker).GetMethod("ThrowAnimaMeditationMotes", Flags);
            Check.NotNull(method, "Anima meditation mote generator exists");
            var oldStream = TorannMagicDefOf.Mote_ArcaneStream;
            var oldPsi = TorannMagicDefOf.Mote_Psi_Arcane;
            TorannMagicDefOf.Mote_ArcaneStream = MoteDef("TestArcaneStream");
            TorannMagicDefOf.Mote_Psi_Arcane = MoteDef("TestPsiArcane");
            using var boundaries = new Boundaries();
            boundaries.Prefix(typeof(GenView).GetMethod("ShouldSpawnMotesAt", [typeof(Vector3), typeof(Map), typeof(bool)])!, nameof(Visibility));
            boundaries.Prefix(typeof(ThingMaker).GetMethod("MakeThing")!, nameof(Make));
            boundaries.Prefix(typeof(GenSpawn).GetMethod("Spawn", [typeof(Thing), typeof(IntVec3), typeof(Map), typeof(WipeMode)])!, nameof(Spawn));
            try
            {
                float Next(bool show)
                {
                    visible = show;
                    spawned.Clear();
                    Rand.PushState(81517);
                    try
                    {
                        method!.Invoke(null, [scene.tree, scene.pawn, 8f]);
                        Check.Equal(show ? 2 : 0, spawned.Count, "one moderate pulse contains a stream and a mana mote");
                        if (show)
                        {
                            var stream = spawned.Single(m => m.def == TorannMagicDefOf.Mote_ArcaneStream);
                            Check.Equal(true, (stream.exactPosition - scene.tree.DrawPos).MagnitudeHorizontal() <= 8.01f,
                                "the stream starts inside the tree's bonus area");
                            var toPawn = (scene.pawn.Position.ToVector3Shifted() - stream.exactPosition).normalized;
                            var velocity = (Vector3)typeof(MoteThrown).GetField("velocity", Flags)!.GetValue(stream)!;
                            Check.Equal(true, Vector3.Dot(velocity, toPawn) > 0.99f,
                                $"the stream converges on the meditating pawn: start={stream.exactPosition}, velocity={velocity}, target={scene.pawn.Position.ToVector3Shifted()}");
                        }
                        return Rand.Value;
                    }
                    finally { Rand.PopState(); }
                }
                Check.Equal(Next(false), Next(true), "particle visibility and positions never advance gameplay random state");
            }
            finally
            {
                TorannMagicDefOf.Mote_ArcaneStream = oldStream;
                TorannMagicDefOf.Mote_Psi_Arcane = oldPsi;
            }
        });
    }

    private static Job JobInstance(JobDef def)
    {
        var job = (Job)RuntimeHelpers.GetUninitializedObject(typeof(Job));
        job.def = def;
        return job;
    }

    private static ThingDef MoteDef(string name)
    {
        var def = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
        def.defName = name;
        def.mote = new MoteProperties();
        return def;
    }

    private static (Map map, Pawn pawn, Thing tree) Scene(RuntimeFixture f)
    {
        LoadBaseDefinitions(f);
        typeof(ModsConfig).GetField("royaltyActive", Flags)!.SetValue(null, true);
        JobDefOf.Meditate ??= new JobDef { defName = "Meditate" };
        if (ThingDefOf.Plant_TreeAnima == null)
        {
            ThingDefOf.Plant_TreeAnima = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
            ThingDefOf.Plant_TreeAnima.defName = "Plant_TreeAnima";
        }
        Current.Game = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
        Current.Game.tickManager = new TickManager();
        Set(Find.TickManager, "ticksGameInt", 100);
        var map = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
        map.info = new MapInfo { Size = new IntVec3(50, 1, 50) };
        map.cellIndices = new CellIndices(map);
        map.listerThings = new ListerThings(ListerThingsUse.Global);
        map.moteCounter = new MoteCounter();
        map.spawnedThings = new ThingOwner<Thing>(map);
        Set(Current.Game, "maps", new List<Map> { map });
        var actor = PawnWithComps(true, false);
        var pawn = actor.pawn;
        Set(pawn, "mapIndexOrState", (sbyte)0);
        Set(pawn, "positionInt", new IntVec3(17, 0, 10));
        pawn.jobs = new Pawn_JobTracker(pawn) { curJob = JobInstance(JobDefOf.Meditate) };
        pawn.psychicEntropy = new Pawn_PsychicEntropyTracker(pawn);
        pawn.psychicEntropy.Notify_Meditated();
        ThingDefOf.Plant_TreeAnima.comps ??= [];
        var tree = new Plant { def = ThingDefOf.Plant_TreeAnima };
        Set(tree, "mapIndexOrState", (sbyte)0);
        Set(tree, "positionInt", new IntVec3(10, 0, 10));
        Set(map.listerThings, "listsByDef", new Dictionary<ThingDef, List<Thing>> { { tree.def, [tree] } });
        map.spawnedThings.TryAdd(pawn);
        map.spawnedThings.TryAdd(tree);
        return (map, pawn, tree);
    }

    private static bool Visibility(ref bool __result) { __result = visible; return false; }
    private static bool Make(ThingDef def, ref Thing __result)
    {
        __result = new MoteThrown { def = def };
        return false;
    }
    private static bool Spawn(Thing newThing, ref Thing __result)
    {
        spawned.Add((MoteThrown)newThing);
        __result = newThing;
        return false;
    }

    private sealed class SceneRestore : IDisposable
    {
        private readonly Game game = Current.Game;
        private readonly JobDef meditate = JobDefOf.Meditate;
        private readonly ThingDef tree = ThingDefOf.Plant_TreeAnima;
        private readonly object royalty = typeof(ModsConfig).GetField("royaltyActive", Flags)!.GetValue(null)!;

        public void Dispose()
        {
            Current.Game = game;
            JobDefOf.Meditate = meditate;
            ThingDefOf.Plant_TreeAnima = tree;
            typeof(ModsConfig).GetField("royaltyActive", Flags)!.SetValue(null, royalty);
        }
    }

    private sealed class Boundaries : IDisposable
    {
        private readonly Assembly assembly = Assembly.Load("0Harmony");
        private readonly object harmony;
        private readonly string id = "rwom.anima.visual." + Guid.NewGuid();
        public Boundaries() => harmony = Activator.CreateInstance(assembly.GetType("HarmonyLib.Harmony")!, id)!;
        public void Prefix(MethodInfo method, string name)
        {
            var hook = Activator.CreateInstance(assembly.GetType("HarmonyLib.HarmonyMethod")!,
                typeof(AnimaMeditationVisualTests).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!)!;
            harmony.GetType().GetMethod("Patch")!.Invoke(harmony, [method, hook, null, null, null]);
        }
        public void Dispose() => harmony.GetType().GetMethod("UnpatchAll")!.Invoke(harmony, [id]);
    }
}
