using System.Reflection;
using RimWorld;
using TorannMagic;
using Verse;
namespace RWoM.RegressionTests;
internal static partial class ReforgeRaidGenerationTests
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    static Type T(string n)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Call(string t,string m,params object?[] a)=>T(t).GetMethod(m,F)!.Invoke(null,a);
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeRaidGeneration.NativeBoundary",f=>{
            Check.Equal(typeof(IncidentWorker_RaidEnemy),T("IncidentWorker_FireMageRaid").BaseType,"reuse actual native raid letter/lord worker");
            Check.Equal(typeof(RaidStrategyWorker_ImmediateAttack),T("RaidStrategyWorker_FireMageRaid").BaseType,"own actual native SpawnThreats before fallback");
            Check.Equal(typeof(MapComponent),T("FireMageRaidMap").BaseType,"saved real request before bodies");
        });
        yield return new("ReforgeRaidGeneration.NoAmbientEnrollmentAuthorization",f=>ReforgeGameplayFixture.Run(f,w=>{
            Check.Equal(false,(bool)Call("FireMageRaid","Authorizes",w.Pawn,"unowned-request")!,"existing pawn cannot claim prepaid class enrollment");
            Check.Equal(false,(bool)Call("FireMageRaid","SuppressIndependentClassRoll",w.Pawn)!,"ordinary generation unchanged outside owned scope");
            Check.Equal(false,(bool)Call("FireMageRaid","BlocksLegacyBeforeEnrollment",w.Pawn)!,"ordinary comp initialization unchanged outside scope");
            Check.Equal(false,(bool)Call("FireMageGameplay","InitializeNpc",w.Pawn,"unowned-request")!,"shared native admission requires current prepaid scope");
            Check.Equal(true,Call("PawnCareerRepository","TryGet",w.Pawn)==null,"refused ambient admission creates no archive");
        }));
        foreach(var test in NativeCases())yield return test;
    }
}
