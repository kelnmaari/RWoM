using System.Collections;
using System.Reflection;
using TorannMagic;
using Verse;
namespace RWoM.RegressionTests;
internal static class DistinctNeedBarsTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("DistinctNeedBars.NativeThreeRenderers", f =>
        {
            var adapter=Assembly.LoadFrom(Environment.GetEnvironmentVariable("RWOM_INTEGRATIONS_ASSEMBLY")!);
            var type=adapter.GetType("TorannMagic.Integrations.DistinctNeedBarsAdapter",true)!;
            var rewrite=type.GetMethod("Rewrite",BindingFlags.NonPublic|BindingFlags.Static)!;
            var harmony=Assembly.Load("0Harmony");
            var original=harmony.GetType("HarmonyLib.PatchProcessor",true)!.GetMethods().Single(m=>m.Name=="GetOriginalInstructions"&&m.GetParameters().Length==2&&m.GetParameters()[1].ParameterType.IsByRef);
            foreach(var owner in new[]{typeof(Need_Mana),typeof(Need_Stamina),typeof(Need_Spirit)})
            {
                var method=owner.GetMethod("DrawOnGUI")!;
                var args=new object?[]{method,null};
                var input=original.Invoke(null,args)!;
                var output=((IEnumerable)rewrite.Invoke(null,[input])!).Cast<object>().ToArray();
                var operands=output.Select(i=>i.GetType().GetField("operand")!.GetValue(i)).OfType<MethodInfo>().ToArray();
                Check.Equal(1,operands.Count(m=>m.DeclaringType==type&&m.Name=="Draw"),owner.Name+" receives one fill adapter");
                Check.Equal(1,operands.Count(m=>m.DeclaringType==type&&m.Name=="Layout"),owner.Name+" receives one icon layout");
                var oldCalls=((IEnumerable)input).Cast<object>().Select(i=>i.GetType().GetField("operand")!.GetValue(i)).OfType<MethodInfo>().Where(m=>m.Name!="FillableBar").ToArray();
                Check.Equal(string.Join("|",oldCalls.Select(m=>m.ToString())),string.Join("|",operands.Where(m=>m.DeclaringType!=type).Select(m=>m.ToString())),"all other native calls retained in order");
                Check.Equal(true,operands.Any(m=>m.Name=="DrawBarThreshold"),owner.Name+" keeps native thresholds");
                Check.Equal(true,operands.Any(m=>m.Name=="DrawBarInstantMarkerAt"),owner.Name+" keeps native marker");
            }
            var active=typeof(ModsConfig).GetField("activeModsHashSet",BindingFlags.NonPublic|BindingFlags.Static)!;
            var old=active.GetValue(null);
            try{active.SetValue(null,new HashSet<string>());Check.Equal(false,(bool)type.GetMethod("Prepare",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,null)!,"no target leaves rendering untouched");}
            finally{active.SetValue(null,old);}
        });
    }
}
