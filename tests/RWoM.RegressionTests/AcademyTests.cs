using System.Reflection;
using System.Xml.Linq;
using TorannMagic;
namespace RWoM.RegressionTests;
internal static class AcademyTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("Academy.Geometry",r=>{
            var type=typeof(CompAbilityUserMagic).Assembly.GetType("TorannMagic.AcademyLayout");Check.Equal(true,type!=null,"academy layout exists");
            bool Call(string name,int x,int z)=>(bool)type!.GetMethod(name)!.Invoke(null,new object[]{x,z})!;
            Check.Equal(false,Call("Roofed",0,0),"central garden open to sky");
            Check.Equal(false,Call("Roofed",15,10),"garden quadrants unroofed");
            Check.Equal(true,Call("Roofed",27,0),"ring corridor roofed");
            Check.Equal(true,Call("Roofed",40,0),"outer rooms roofed");
            Check.Equal(false,Call("Roofed",60,0),"exterior remains outdoors");
            Check.Equal(true,Call("Wall",48,0),"outer perimeter enclosed");
            Check.Equal(true,Call("Wall",31,0),"room ring isolated from corridor");
        });
        yield return new("Academy.SealProgress",r=>{
            var type=typeof(CompAbilityUserMagic).Assembly.GetType("TorannMagic.Building_AcademySeal");Check.Equal(true,type!=null,"sealed doors exist");
            var gate=Activator.CreateInstance(type!)!;var study=type!.GetMethod("Study")!;
            Check.Equal(false,(bool)study.Invoke(gate,new object[]{float.NaN})!,"invalid work ignored");
            Check.Equal(false,(bool)study.Invoke(gate,new object[]{1199f})!,"partial seal remains locked");
            Check.Equal(true,(bool)study.Invoke(gate,new object[]{1f})!,"opens once");
            Check.Equal(false,(bool)study.Invoke(gate,new object[]{1200f})!,"repeat cannot regenerate contents");
        });
        yield return new("Academy.Scenario",r=>{
            var path=Path.Combine(r.Repository,"v1.7/Defs/Scenarios/Academy.xml");Check.Equal(true,File.Exists(path),"academy is separately selectable");
            var root=XDocument.Load(path).Root!;
            Check.Equal("TM_AbandonedAcademy",(string)root.Elements("ScenarioDef").Single().Element("defName")!,"stable separate scenario identity");
            Check.Equal(false,root.Elements("MapGeneratorDef").Any(),"academy stays on a normal map");
            var crew=root.Elements("ScenarioDef").Single().Element("scenario")!.Element("parts")!.Elements("li")
                .SingleOrDefault(part=>(string?)part.Element("def")=="TM_MagicalCrew");
            Check.Equal("TorannMagic.ScenPart_MagicalCrew",(string?)crew?.Attribute("Class"),"Academy uses the shared magical crew initializer");
            var shared=XDocument.Load(Path.Combine(r.Repository,"v1.7/Defs/Scenarios/MagicalCrew.xml"));
            Check.Equal("TM_MagicalCrew",(string?)shared.Root?.Element("ScenPartDef")?.Element("defName"),"initializer is available without Odyssey");
            foreach(var wall in root.Elements("ThingDef")) Check.Equal("0",(string)wall.Element("statBases")!.Element("Flammability")!,"indestructible wards cannot burn forever");
        });
    }
}
