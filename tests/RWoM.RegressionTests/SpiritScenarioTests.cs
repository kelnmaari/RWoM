using System.Xml.Linq;
using System.Xml;
using RimWorld;
using Verse;
using TorannMagic;
using TorannMagic.ClassProgression;
namespace RWoM.RegressionTests;
internal static class SpiritScenarioTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("SpiritScenario.Definitions",Definitions);
        yield return new("SpiritScenario.BetaRequirement",BetaRequirement);
    }
    static void BetaRequirement(RuntimeFixture f)
    {
        var enabled=ClassProgressionFeature.Enabled;
        try
        {
            var part=new ScenPart_SpiritStart();
            ClassProgressionFeature.Enabled=false;
            bool rejected=false;try{part.PreMapGenerate();}catch(InvalidOperationException){rejected=true;}
            Check.Equal(true,rejected,"disabled beta refuses map generation");
            Check.Equal(false,ClassProgressionFeature.Enabled,"scenario does not enable global beta");
            Check.Equal(1,part.GetConfigPages().Count(),"requirement page shown before setup");
            ClassProgressionFeature.Enabled=true;part.PreMapGenerate();
            Check.Equal(true,ClassProgressionFeature.Enabled,"enabled beta retained");
        }
        finally{ClassProgressionFeature.Enabled=enabled;}
    }
    static void Definitions(RuntimeFixture f)
    {
        var file=Path.Combine(f.Repository,"v1.7/Defs/Scenarios/SpiritStarts.xml");
        Check.Equal(true,File.Exists(file),"spirit scenario definitions exist");
        var root=XDocument.Load(file).Root!;
        var native=new XmlDocument();native.Load(file);
        foreach(XmlNode part in native.SelectNodes("Defs/ScenarioDef/scenario/parts/li")!)
            Check.Equal(true,DirectXmlToObject.ObjectFromXml<ScenPart>(part,false)!=null,"native scenario part deserialization");
        foreach(var pair in new[]{("TM_LoneSpirit",1,false),("TM_VillageGraveyardSpirits",3,true)})
        {
            var scenario=root.Elements("ScenarioDef").Single(x=>(string?)x.Element("defName")==pair.Item1);
            var parts=scenario.Element("scenario")!.Element("parts")!.Elements("li").ToList();
            var config=parts.Single(x=>(string?)x.Attribute("Class")=="ScenPart_ConfigPage_ConfigureStartingPawns");
            Check.Equal(pair.Item2,(int)config.Element("pawnCount")!,"selected spirit count");
            var start=parts.Single(x=>(string?)x.Attribute("Class")=="TorannMagic.ScenPart_SpiritStart");
            Check.Equal(pair.Item3,(bool)start.Element("graveyard")!,"only cemetery supplies bodies");
            Check.Equal(true,parts.IndexOf(start)<parts.IndexOf(config),"beta requirement page precedes pawn selection");
            Check.Equal("Standing",(string)parts.Single(x=>(string?)x.Attribute("Class")=="ScenPart_PlayerPawnsArriveMethod").Element("method")!,"no transport or living arrival injury");
            Check.Equal(false,parts.Any(x=>(string?)x.Attribute("Class")=="ScenPart_ForcedTrait"),"no legacy spirit-trait substitute");
        }
    }
}
