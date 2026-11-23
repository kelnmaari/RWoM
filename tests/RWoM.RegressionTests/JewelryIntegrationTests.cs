using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using RimWorld;
using TorannMagic;
using Verse;
namespace RWoM.RegressionTests;
internal static class JewelryIntegrationTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("Jewelry.LegacyBillFilterMigration", f =>
        {
            var asm=Assembly.LoadFrom(Environment.GetEnvironmentVariable("RWOM_INTEGRATIONS_ASSEMBLY")!);
            var extensionType=asm.GetType("TorannMagic.Integrations.JewelryRecipeExtension",true)!;
            var adapter=asm.GetType("TorannMagic.Integrations.JewelryBillMigration",true)!;
            var migrate=adapter.GetMethod("Migrate",BindingFlags.Static|BindingFlags.NonPublic)!;
            var prior=DefDatabase<ThingDef>.AllDefsListForReading.ToArray();
            try
            {
                var jade=DefDatabase<ThingDef>.GetNamedSilentFail("Jade")??Material("Jade");
                if(!prior.Contains(jade))DefDatabase<ThingDef>.Add(jade);
                var diamond=Material("Diamond");
                var recipe=new RecipeDef { modExtensions=new(){(DefModExtension)Activator.CreateInstance(extensionType)!} };
                var bill=(Bill_ProductionWithUft)RuntimeHelpers.GetUninitializedObject(typeof(Bill_ProductionWithUft));
                bill.recipe=recipe;bill.ingredientFilter=new ThingFilter();
                migrate.Invoke(null,new object[]{bill,false});
                Check.Equal(true,bill.ingredientFilter.Allows(jade),"old fixed jade remains usable");
                Check.Equal(false,bill.ingredientFilter.Allows(diamond),"migration does not spend newly allowed gems without player choice");
                bill.ingredientFilter.SetAllow(jade,false);
                migrate.Invoke(null,new object[]{bill,true});
                Check.Equal(false,bill.ingredientFilter.Allows(jade),"current saved filter choice preserved");
                recipe.modExtensions=null;
                migrate.Invoke(null,new object[]{bill,false});
                Check.Equal(false,bill.ingredientFilter.Allows(jade),"unrelated recipe untouched");
            }
            finally { DefDatabase<ThingDef>.Clear();foreach(var def in prior)DefDatabase<ThingDef>.Add(def); }
        });
        yield return new("Jewelry.NativeRecipePatchScopeAndCounts", f =>
        {
            var document=new XmlDocument();document.LoadXml("<Defs/>");
            foreach(string path in Directory.GetFiles(Path.Combine(f.Repository,"v1.7/Defs"),"*.xml",SearchOption.AllDirectories))
            {
                var source=new XmlDocument();source.Load(path);
                foreach(XmlNode node in source.SelectNodes("/Defs/RecipeDef | /Defs/TorannMagic.MagicRecipeDef")!)document.DocumentElement!.AppendChild(document.ImportNode(node,true));
            }
            foreach(string name in new[]{"Diamond","Ruby","Sapphire"})
            {
                var d=new XmlDocument();d.LoadXml("<ThingDef><defName>"+name+"</defName><modExtensions><li Class='UnrelatedExtension'/></modExtensions></ThingDef>");
                document.DocumentElement!.AppendChild(document.ImportNode(d.DocumentElement!,true));
            }
            var unrelated=new XmlDocument();unrelated.LoadXml("<RecipeDef><defName>OtherMod_Jade</defName><ingredients><li><filter><thingDefs><li>Jade</li></thingDefs></filter><count>7</count></li></ingredients></RecipeDef>");
            document.DocumentElement!.AppendChild(document.ImportNode(unrelated.DocumentElement!,true));
            var counts=document.SelectNodes("/Defs/*/ingredients/li/count")!.Cast<XmlNode>().Select(x=>x.OuterXml).ToArray();
            var patch=new XmlDocument();patch.Load(Path.Combine(f.Repository,"TorannMagic.Integrations/v1.7/JewelryCompat/Patches/RWoM_Jewelry.xml"));
            foreach(XmlNode node in patch.SelectNodes("/Patch/Operation")!)Check.Equal(true,DirectXmlToObject.ObjectFromXml<PatchOperation>(node,false).Apply(document),"real XML patch applies");
            Check.Equal(44,document.SelectNodes("/Defs/*/ingredients/li/filter/thingDefs[li='Jade' and li='Diamond' and li='Ruby' and li='Sapphire']")!.Count,"all explicit RWoM jade recipes extended");
            Check.Equal(44,document.SelectNodes("/Defs/*/fixedIngredientFilter/thingDefs[li='Jade' and li='Diamond' and li='Ruby' and li='Sapphire']")!.Count,"recipe-wide filters preserve jade and admit alternatives");
            Check.Equal(44,document.SelectNodes("/Defs/*/modExtensions/li[@Class='TorannMagic.Integrations.JewelryRecipeExtension']")!.Count,"migration limited to explicit recipe set");
            Check.Equal(string.Join('|',counts),string.Join('|',document.SelectNodes("/Defs/*/ingredients/li/count")!.Cast<XmlNode>().Select(x=>x.OuterXml)),"every ingredient amount unchanged");
            Check.Equal(1,document.SelectNodes("/Defs/RecipeDef[defName='OtherMod_Jade']/ingredients/li/filter/thingDefs/li")!.Count,"other mod untouched");
            Check.Equal(3,document.SelectNodes("/Defs/ThingDef/modExtensions/li[@Class='UnrelatedExtension']")!.Count,"existing extensions preserved");
            Check.Equal(3,document.SelectNodes("/Defs/ThingDef/modExtensions/li[@Class='TorannMagic.TM_CircleMaterialExtension']/jadeSpellSuccess[text()='true']")!.Count,"three material flags supplied");
        });
        yield return new("Jewelry.CircleMaterialParity", f =>
        {
            var extensionType=typeof(TMAbilityDef).Assembly.GetType("TorannMagic.TM_CircleMaterialExtension",true)!;
            var previous=DefDatabase<ThingDef>.AllDefsListForReading.ToArray();
            try
            {
                var jade=DefDatabase<ThingDef>.GetNamedSilentFail("Jade")??Material("Jade");
                var uranium=DefDatabase<ThingDef>.GetNamedSilentFail("Uranium")??Material("Uranium");
                if(!previous.Contains(jade))DefDatabase<ThingDef>.Add(jade);
                if(!previous.Contains(uranium))DefDatabase<ThingDef>.Add(uranium);
                foreach(string name in new[]{"Silver","Gold"})if(DefDatabase<ThingDef>.GetNamedSilentFail(name)==null)DefDatabase<ThingDef>.Add(Material(name));
                var stuff=typeof(Thing).GetField("stuffInt",BindingFlags.Instance|BindingFlags.NonPublic)!;
                foreach(var type in new[]{typeof(Building_TMMagicCircleBase),typeof(Building_TMSmallMagicCircle),typeof(Building_TMMagicCircle)})
                {
                    var circle=(Building_TMMagicCircleBase)RuntimeHelpers.GetUninitializedObject(type);
                    stuff.SetValue(circle,jade);float expected=circle.SpellSuccessModifier;
                    foreach(string name in new[]{"Diamond","Ruby","Sapphire"})
                    {
                        var gem=Material(name);stuff.SetValue(circle,gem);
                        Check.Equal(0f,circle.SpellSuccessModifier,"same name alone does not grant bonus without integration");
                        var extension=(DefModExtension)Activator.CreateInstance(extensionType)!;
                        extensionType.GetField("jadeSpellSuccess")!.SetValue(extension,true);gem.modExtensions=new(){extension};
                        Check.Equal(expected,circle.SpellSuccessModifier,type.Name+" keeps jade bonus for "+name);
                        Check.Equal(0f,circle.MaterialCostModifier,"gem does not gain a metal material-cost bonus");
                    }
                }
            }
            finally{DefDatabase<ThingDef>.Clear();foreach(var def in previous)DefDatabase<ThingDef>.Add(def);}
        });
    }
    static ThingDef Material(string name){var def=(ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));def.defName=name;def.virtualDefs=new();return def;}
}


