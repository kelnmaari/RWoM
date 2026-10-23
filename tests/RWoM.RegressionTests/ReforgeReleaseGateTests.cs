using System.Reflection;
using RimWorld;
using TorannMagic;
using Verse;
namespace RWoM.RegressionTests;

// Actual release checks never patch ReleaseRoutesComplete, Available,
// ownership or eligibility success.
internal static class ReforgeReleaseGateTests
{
    const BindingFlags F=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Type T(string n)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Call(string t,string m,params object?[] a)=>T(t).GetMethod(m,F)!.Invoke(null,a);
    static void SetConfig(string n,object value)
    {
        var config=T("ProcessStartup").GetProperty("Configuration")!.GetValue(null)!;
        FleshStatTests.Set(config,"<"+n+">k__BackingField",value);
    }
    static void NoReleasePatch()
    {
        var harmony=Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        var method=T("FireMageGameplay").GetProperty("ReleaseRoutesComplete",F)!.GetMethod!;
        var info=harmony.GetMethod("GetPatchInfo")!.Invoke(null,[method]);
        int prefixes=info==null?0:((System.Collections.IEnumerable)info.GetType().GetField("Prefixes")!.GetValue(info)!).Cast<object>().Count();
        Check.Equal(0,prefixes,"actual release policy has no getter-success override");
    }
    internal static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeReleaseGate.ActualNewCampaignAdmission",f=>ReforgeGameplayFixture.RunReleased(f,w=>
        {
            NoReleasePatch();
            Check.Equal(true,w.Enroll(),"actual release selects pilot policy and admits a supported starting career");
            Check.Equal(true,(bool)T("FireMageGameplay").GetProperty("ReleaseRoutesComplete",F)!.GetValue(null)!,"actual completed release getter is true");
            Check.Equal("Reforge",w.Owner,"actual immutable production provider owns the enrolled career");
            var family=w.Ledger.GetType().GetMethod("GetFamily")!.Invoke(w.Ledger,["InnerFire"])!;
            Check.Equal(0L,(long)ReforgeGameplayFixture.Get(family,"LifetimeUnits"),"release admission invents no earned XP");
        }));
        foreach(var fault in new[]{"Classic","Multiplayer","LoadedMismatch"})
        yield return new("ReforgeReleaseGate.ActualRefusal."+fault,f=>ReforgeGameplayFixture.RunReleased(f,w=>
        {
            NoReleasePatch();
            if(fault=="Classic")SetConfig("ActiveMode","Classic");
            else if(fault=="Multiplayer")SetConfig("MultiplayerPresent",true);
            else DefDatabase<JobDef>.GetNamed("TM_ReforgeFirebolt").driverClass=typeof(Verse.AI.JobDriver_Wait);
            object?[] args=[null];
            Check.Equal(false,(bool)Call("FireMageGameplay","Available",args)!,"actual unsupported startup or loaded descriptor is refused");
            Call("CampaignBoundary","BeginNewGame",Current.Game);
            Check.Equal("foundation-classic-v1",(string)Call("CampaignBoundary","PolicyFor",Current.Game)!,"unsupported context retains foundation policy");
            Call("FireMageGameplay","OfferStartingCareer",w.Pawn);
            Check.Equal(false,(bool)Call("FireMageGameplay","Initialize",w.Pawn)!,"unsupported context cannot enroll by mode or trait");
            Check.Equal<object?>(null,Call("PawnCareerRepository","TryGet",w.Pawn),"unsupported native pawn receives no production archive");
        }));
    }
}
