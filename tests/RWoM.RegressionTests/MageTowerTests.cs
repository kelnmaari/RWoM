using System.Reflection;
using System.Xml.Linq;
using TorannMagic;
namespace RWoM.RegressionTests;
internal static class MageTowerTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("MageTower.ServiceAccess",r=>{
            var assembly=typeof(CompAbilityUserMagic).Assembly;
            var archive=assembly.GetType("TorannMagic.Building_TowerArchive")!;
            Check.Equal(true,archive.GetMethod("OpenServicePassage")!=null,"read archives in existing saves can open the service passage");
            var instance=Activator.CreateInstance(archive)!;
            Check.Equal(false,(bool)archive.GetProperty("Read")!.GetValue(instance)!,"unread archive cannot grant access");
            Check.Equal(null,archive.GetMethod("OpenServicePassage")!.Invoke(instance,null),"unread/unspawned archive creates no passage");
        });
        yield return new("MageTower.ClueProgress",r=>{
            var type=typeof(CompAbilityUserMagic).Assembly.GetType("TorannMagic.Building_TowerClue");
            Check.Equal(true,type!=null,"searchable library traces exist");
            var clue=Activator.CreateInstance(type!)!;
            var study=type!.GetMethod("Study")!;
            Check.Equal(false,(bool)study.Invoke(clue,new object[]{float.PositiveInfinity})!,"nonfinite search ignored");
            Check.Equal(false,(bool)study.Invoke(clue,new object[]{599f})!,"interrupted search is partial");
            Check.Equal(true,(bool)study.Invoke(clue,new object[]{1f})!,"search completes at required work");
            Check.Equal(false,(bool)study.Invoke(clue,new object[]{600f})!,"completed search cannot award twice");
        });
        yield return new("MageTower.Definitions",r=>{
            var file=Path.Combine(r.Repository,"v1.7/Defs/Scenarios/MageTower.xml");
            Check.Equal(true,File.Exists(file),"shared tower definitions remain available");
            var root=XDocument.Load(file).Root!;
            Check.Equal(false,root.Elements("ScenarioDef").Any(),"retired tower is absent from the new-game scenario list");
            Check.Equal(true,root.Elements("ThingDef").Any(d=>(string?)d.Element("defName")=="TM_TowerLamp"),"Academy wardlight remains available");
            Check.Equal(3,root.Elements("MapGeneratorDef").Count(),"three tower floors: living, library and service");
            Check.Equal(false,root.Descendants().Attributes("MayRequire").Any(),"base scenario has no DLC requirement");
        });
        yield return new("MageTower.SealProgress",r=>{
            var type=typeof(CompAbilityUserMagic).Assembly.GetType("TorannMagic.Building_MageTowerStair");
            Check.Equal(true,type!=null,"tower stair exists");
            var stair=Activator.CreateInstance(type!)!;
            var study=type!.GetMethod("Study");
            object Call(float amount)=>study!.Invoke(stair,new object[]{amount})!;
            var unlocked=type.GetProperty("Unlocked")!;
            Check.Equal(false,(bool)unlocked.GetValue(stair)!,"library starts locked");
            Check.Equal(false,(bool)Call(float.NaN),"invalid work ignored");
            Check.Equal(false,(bool)Call(-100),"negative work ignored");
            Check.Equal(false,(bool)Call(2499),"partial work stays locked");
            Check.Equal(true,(bool)Call(1),"last tick opens seal once");
            Check.Equal(true,(bool)unlocked.GetValue(stair)!,"seal stays open");
            Check.Equal(false,(bool)Call(2500),"repeated completion has no second reward");
        });
    }
}

