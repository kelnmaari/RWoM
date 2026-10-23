using System.Reflection;
using TorannMagic;
using Verse;
namespace RWoM.RegressionTests;
internal static class ReforgeFireclawTests
{
    static Type T(string n)=>Check.NotNull(typeof(MagicAbility).Assembly.GetType("TorannMagic.Reforge."+n),n);
    static object? Call(string t,string n,params object?[] args)=>T(t).GetMethod(n,BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)!.Invoke(null,args);
    static IntVec3 C(int x,int z)=>new(x,0,z);
    static List<IntVec3>[] Route(IntVec3 impact,IntVec3? source=null,int width=100,int height=100)=>(List<IntVec3>[])Call("FireclawRoute","Build",source??C(50,50),impact+(source??C(50,50)),width,height)!;
    static string Cells(IEnumerable<IntVec3> cells,IntVec3? source=null)=>string.Join(";",cells.Select(c=>$"{c.x-(source??C(50,50)).x},{c.z-(source??C(50,50)).z}"));
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("ReforgeFireclaw.Route.Axis",f=>{var r=Route(C(6,0));Check.Equal("1,0;2,0;3,0;4,0;5,0;6,0",Cells(r[0]),"central axis");Check.Equal("3,0;4,1;5,1;6,1",Cells(r[1]),"positive fixed rotation");Check.Equal("3,0;4,-1;5,-1;6,-1",Cells(r[2]),"negative fixed rotation");});
        yield return new("ReforgeFireclaw.Route.Diagonal",f=>{var r=Route(C(6,6));Check.Equal("3,3;3,4;4,5;4,6",Cells(r[1]),"side truncates rather than renormalizing");Check.Equal("3,3;4,3;5,4;6,4",Cells(r[2]),"right side");});
        foreach(int sign in new[]{-1,1})yield return new($"ReforgeFireclaw.Route.HalfTie.{sign}",f=>Check.Equal(sign==1?"1,1;2,1;3,2;4,2":"1,-1;2,-1;3,-2;4,-2",Cells(Route(C(4,2*sign))[0]),"independent half away rounding"));
        yield return new("ReforgeFireclaw.Route.Short",f=>{Check.Equal(0,Route(C(0,0)).Sum(r=>r.Count),"zero work");var one=Route(C(1,0));Check.Equal(1,one[0].Count,"one center");Check.Equal(0,one[1].Count,"no source branch");var two=Route(C(2,0));Check.Equal("2,0",Cells(two[1]),"collapsed branch allowed");Check.Equal(2,two.SelectMany(x=>x).Distinct().Count(),"three heads two centers");});
        yield return new("ReforgeFireclaw.Route.Radius",f=>{var r=Route(C(40,40));Check.Equal(28,r[0].Count,"radial prefix");Check.Equal("28,28",Cells(r[0].TakeLast(1)),"last diagonal within1600");Check.Equal(40,Route(C(40,0))[0].Count,"axis40");Check.Equal(true,r.SelectMany(x=>x).All(c=>(c-C(50,50)).LengthHorizontalSquared<=1600),"all heads clipped");});
        yield return new("ReforgeFireclaw.Route.Edge",f=>{var s=C(1,9);var r=Route(C(6,0),s,10,10);Check.Equal("3,0",Cells(r[1],s),"stop at first map violation");Check.Equal(0,Route(C(99,0)).Sum(x=>x.Count),"out of bounds impact rejected");});
        yield return new("ReforgeFireclaw.Route.Reflections",f=>{Check.Equal("0,3;-1,4;-1,5;-1,6",Cells(Route(C(0,6))[1]),"north endpoint rotation");Check.Equal("-3,0;-4,-1;-5,-1;-6,-1",Cells(Route(C(-6,0))[1]),"negative longitudinal rotation");});
    }
}
