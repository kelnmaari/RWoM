using System.Reflection;
using System.Runtime.CompilerServices;
using TorannMagic;
using TorannMagic.ClassProgression;
using Verse;

namespace RWoM.RegressionTests;

internal static class WildSummoningTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("WildSummoning.OnlyExplicitTemporaryCreaturesWithBoundedLifetimes", WildSummoningPool);
    }

    private static void WildSummoningPool(RuntimeFixture fixture)
    {
        var type = typeof(CompClassProgression).Assembly.GetType("TorannMagic.ClassProgression.WildSummonEntry", true)!;
        var allowed = type.GetProperty("Eligible", BindingFlags.Instance | BindingFlags.NonPublic)!;
        object Entry(Type race, float weight, int duration)
        {
            var entry = Activator.CreateInstance(type)!;
            var raceDef = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
            raceDef.thingClass = race;
            raceDef.race = new RaceProperties();
            var kind = (PawnKindDef)RuntimeHelpers.GetUninitializedObject(typeof(PawnKindDef));
            kind.race = raceDef;
            type.GetField("kind")!.SetValue(entry, kind);
            type.GetField("weight")!.SetValue(entry, weight);
            type.GetField("duration")!.SetValue(entry, duration);
            return entry;
        }
        bool Valid(object entry) => (bool)allowed.GetValue(entry)!;
        Check.Equal(true, Valid(Entry(typeof(TMPawnSummoned), 30, 5000)), "native temporary summon is eligible");
        Check.Equal(false, Valid(Entry(typeof(Pawn), 30, 5000)), "arbitrary permanent spawn-menu pawn is excluded");
        Check.Equal(false, Valid(Entry(typeof(TMPawnSummoned), 30, 0)), "permanent or instant results are excluded");
        Check.Equal(false, Valid(Entry(typeof(TMPawnSummoned), 30, 60001)), "duration is bounded");
        Check.Equal(false, Valid(Entry(typeof(TMPawnSummoned), float.NaN, 5000)), "invalid weight is rejected");
        Check.Equal(false, Valid(Entry(typeof(TMPawnSummoned), 0, 5000)), "zero weight is rejected");
    }
}
