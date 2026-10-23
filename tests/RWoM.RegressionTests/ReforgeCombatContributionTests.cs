using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using Verse;
namespace RWoM.RegressionTests;
internal static partial class ReforgeCombatContributionTests
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    static Type T(string n)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Static(string t,string m,params object?[] a)=>T(t).GetMethod(m,F)!.Invoke(null,a);
    static object? Call(object o,string m,params object?[] a)=>o.GetType().GetMethod(m,F)!.Invoke(o,a);
    static object Get(object o,string p)=>o.GetType().GetProperty(p,F)!.GetValue(o)!;
    static void Set(object o,string n,object? v)=>FleshStatTests.Set(o,n,v!);
    static X Blank<X>()=>(X)RuntimeHelpers.GetUninitializedObject(typeof(X));
    static long Xp(ReforgeInnerFireSourceTests.World w)=>(long)Get(Call(Get(w.Archive,"Ledger"),"GetFamily","InnerFire")!,"LifetimeUnits");
    static object Setup(ReforgeInnerFireSourceTests.World w,Func<Pawn,bool>? assessment=null,bool bind=true)
    {
        Set(Find.TickManager,"ticksGameInt",44*60000+1000);
        var map=w.Pawn.Map;map.uniqueID=71;var state=Static("FireMageCombatState","Create",w.Pawn,w.Archive)!;Call(w.Archive,"AttachCombatContribution",state);
        var provenance=(MapComponent)Activator.CreateInstance(T("FireMageCombatMap"),map)!;Set(map,"components",new List<MapComponent>{provenance});
        Check.Equal(true,(bool)Static("FireMageCombatMap","Enable",map)!,"explicit supported campaign observer");
        if(bind)Check.Equal(true,(bool)Static("FireMageCombat","Bind",w.Pawn,state,w.W.W.Registry,"Reforge",w.W.W.Selectors,assessment??(_=>false))!,"trusted exact combat state binding");
        return state;
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeCombatContribution.UnknownHostileGivesZero",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            Setup(w);long before=Xp(w);Check.Equal<object?>(null,Static("FireMageCombat","Capture",w.Pawn,w.W.Target,"Firebolt","Thing_Fixture901",0),"hostility alone cannot authenticate incident provenance");
            w.W.W.Stamp();w.W.W.Impact();Check.Equal(before,Xp(w),"actual owned native impact on unknown target gives no XP");
        }));
        yield return new("ReforgeCombatContribution.AssessmentObserverRequired",f=>ReforgeInnerFireSourceTests.Run(f,w=>{
            var state=Setup(w,bind:false);Check.Equal(false,(bool)Static("FireMageCombat","Bind",w.Pawn,state,w.W.W.Registry,"Reforge",w.W.W.Selectors,null)!,"missing assessment policy never defaults to permitted XP");
        }));
        foreach(var test in NativeCases())yield return test;
        foreach(var test in MoreNativeCases())yield return test;
    }
}
