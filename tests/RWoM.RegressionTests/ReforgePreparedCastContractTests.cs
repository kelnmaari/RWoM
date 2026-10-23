using System.Reflection;
using RimWorld;
using TorannMagic;
using Verse;
using Verse.AI;
namespace RWoM.RegressionTests;
internal static class ReforgePreparedCastContractTests
{
    internal interface IWorld
    {
        Pawn Pawn { get; }
        Pawn Target { get; }
        Need_Mana Mana { get; }
        JobDriver Driver { get; }
        object Archive { get; }
        object? Pending { get; }
        object? Receipt { get; }
        IReadOnlyList<Projectile> Created { get; }
        bool Begin();
        void Tick(int tick);
        void MoveTargetOutOfRange();
        void Wall();
    }
    internal sealed record DelayVector(int Duration, int LastWaitingTick, int CompletionTick,
        float Progress, float PaidMana, int Damage, int Cooldown, string EarlyDebitMessage,
        string ProgressMessage, string PaidMessage, string CooldownMessage,
        ProjectileHitFlags ExpectedEffectiveFlags = ProjectileHitFlags.IntendedTarget | ProjectileHitFlags.NonTargetPawns | ProjectileHitFlags.NonTargetWorld);
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static object? Get(object value, string name) => value.GetType().GetProperty(name, Instance)!.GetValue(value);
    static void Set(object value, string name, object? field) => FleshStatTests.Set(value, name, field!);
    static List<Toil> Toils(JobDriver driver) => (List<Toil>)typeof(JobDriver).GetField("toils", Instance)!.GetValue(driver)!;
    static void StripGraphics(JobDriver driver) { foreach (var toil in Toils(driver)) { toil.preTickActions?.Clear(); toil.preTickIntervalActions?.Clear(); } }
    internal static readonly IReadOnlyList<string> CancellationReasons = new[] { "move", "down", "dead", "despawn", "stun", "busy", "targetDown", "targetDead", "targetGone", "range", "wall", "mana", "need", "authority", "rewind", "cleanup", "job" };
    internal static void NativeDelay(IWorld w, bool admissionTick, DelayVector expected)
    {
        Check.Equal(true, w.Begin(), "owned synchronous job handoff"); var driver = w.Driver;
        Check.Equal(true, Toils(driver).All(t => t.preTickIntervalActions?.Count > 0), "native progress callbacks on both stable toils");
        Check.Equal(true, Toils(driver)[0].handlingFacing, "native target facing"); StripGraphics(driver);
        Check.Equal(expected.Duration, driver.ticksLeftThisToil, "native delay starts once"); Check.Equal(false, w.Pawn.pather.Moving, "native wait stops pathing");
        for (int tick = admissionTick ? 100 : 101; tick <= expected.LastWaitingTick; tick++) w.Tick(tick);
        Check.Equal(1f, w.Mana.CurLevel, expected.EarlyDebitMessage); Check.Equal(0, w.Created.Count, "no early projectile");
        Check.Equal("Preparing", Get(w.Pending!, "Status")!.ToString(), "gate preserves valid pending");
        Check.Equal(expected.Progress, (float)driver.GetType().GetMethod("Progress", Instance)!.Invoke(driver, null)!, expected.ProgressMessage);
        w.Tick(expected.CompletionTick); Check.Equal(expected.PaidMana, w.Mana.CurLevel, expected.PaidMessage); Check.Equal(1, w.Created.Count, "one native spawn");
        var bolt = w.Created[0]; Check.Same(w.Pawn, bolt.Launcher, "real Launch assigns caster"); Check.Same(w.Target, bolt.intendedTarget.Thing, "native intended target");
        Check.Equal(expected.ExpectedEffectiveFlags, bolt.HitFlags, "physical interception policy");
        Check.Equal(expected.Damage, bolt.DamageAmount, "paid snapshot stamped after real Launch"); Check.Equal(expected.Cooldown, (int)Get(w.Receipt!, "CooldownUntil")!, expected.CooldownMessage);
        Check.Equal("Completed", Get(w.Receipt!, "Status")!.ToString(), "paid success"); Check.Equal("Launched", Get(w.Pending!, "Status")!.ToString(), "unpaid capability retired");
        Toils(driver)[1].initAction(); Check.Equal(1, w.Created.Count, "old completion cannot replay"); Check.Equal(expected.PaidMana, w.Mana.CurLevel, "old completion cannot debit");
    }
    internal static void Cancel(IWorld w, string reason)
    {
        Check.Equal(true, w.Begin(), "begin"); var driver = w.Driver; StripGraphics(driver); w.Tick(101);
        switch (reason) {
            case "move": Set(w.Pawn, "positionInt", new IntVec3(5, 0, 6)); break;
            case "down": Set(w.Pawn.health, "healthState", PawnHealthState.Down); break;
            case "dead": Set(w.Pawn.health, "healthState", PawnHealthState.Dead); break;
            case "despawn": Set(w.Pawn, "mapIndexOrState", (sbyte)-1); break;
            case "stun": Set(w.Pawn.stances.stunner, "stunTicksLeft", 20); break;
            case "busy": w.Pawn.stances.curStance = new Stance_Cooldown(10, w.Target, null); break;
            case "targetDown": Set(w.Target.health, "healthState", PawnHealthState.Down); break;
            case "targetDead": Set(w.Target.health, "healthState", PawnHealthState.Dead); break;
            case "targetGone": Set(w.Target, "mapIndexOrState", (sbyte)-1); break;
            case "range": w.MoveTargetOutOfRange(); break;
            case "wall": Set(w.Target, "positionInt", new IntVec3(10, 0, 5)); w.Wall(); break;
            case "mana": w.Mana.CurLevel = .1f; break;
            case "need": w.Pawn.needs.AllNeeds.Clear(); break;
            case "authority": w.Archive.GetType().GetMethod("Reject", Instance)!.Invoke(w.Archive, null); break;
            case "cleanup": driver.Cleanup(JobCondition.InterruptForced); break;
            case "job": w.Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced); Set(w.Pawn.jobs, "curJob", JobMaker.MakeJob(driver.job.def, w.Target)); break;
        }
        float before = w.Mana.CurLevel; w.Tick(reason == "rewind" ? 99 : 102);
        Check.Equal(before, w.Mana.CurLevel, "ordinary cancellation free"); Check.Equal<object?>(null, w.Receipt, "no cooldown receipt"); Check.Equal(0, w.Created.Count, "no launch");
        Check.Equal("Canceled", Get(w.Pending!, "Status")!.ToString(), "pending identity retired");
        Toils(driver)[1].initAction(); Check.Equal(0, w.Created.Count, "canceled driver cannot replay");
    }
}
