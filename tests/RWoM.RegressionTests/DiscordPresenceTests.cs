using System.Reflection;
using System.Xml.Linq;
using RimWorld;
using Verse;

namespace RWoM.RegressionTests;

internal static class DiscordPresenceTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("DiscordPresence.OptionalXmlAndResearchReferences", f =>
        {
            string root=Path.Combine(f.Repository,"TorannMagic.Integrations");
            var folders=XDocument.Load(Path.Combine(root,"LoadFolders.xml"));
            var entry=folders.Descendants("li").Single(x=>x.Value=="v1.7/DiscordPresenceCompat");
            Check.Equal("neko.discordpresence",(string)entry.Attribute("IfModActive")!,"vendor types load only with provider");
            var research=XDocument.Load(Path.Combine(f.Repository,"v1.7/Defs/ResearchDefs/ResearchProjects_Magic.xml")).Descendants("defName").Select(x=>x.Value).ToHashSet();
            var defs=Definitions(root);
            var translations=XDocument.Load(Path.Combine(root,"v1.7/DiscordPresenceCompat/Languages/Russian/DefInjected/PresenceTextDef/Presence.xml"));
            foreach(var def in defs)
            {
                Check.Equal(true,research.Contains(def.Element("requiredResearch")!.Element("li")!.Value),"real research reference");
                Check.Equal("InGame",def.Element("context")!.Value,"never override menu/setup");
                Check.Equal(true,(int)def.Element("priority")! < 40,"world map and threats take precedence");
                Check.Equal(true,translations.Root!.Element(def.Element("defName")!.Value+".state")!=null,"Russian state translation");
            }
        });
        string? vendor=Environment.GetEnvironmentVariable("RWOM_DISCORD_PRESENCE_DLL");
        yield return new("DiscordPresence.NativeOptionalRoot", f =>
        {
            var flags=BindingFlags.Static|BindingFlags.NonPublic;
            var mods=typeof(ModLister).GetField("mods",flags)!;
            var index=typeof(ModLister).GetField("modsByPackageIdIgnorePostfix",flags)!;
            var active=typeof(ModsConfig).GetField("activeModsHashSet",flags)!;
            var oldMods=mods.GetValue(null);var oldIndex=index.GetValue(null);var oldActive=active.GetValue(null);
            try
            {
                string directory=Path.Combine(f.WorkingDirectory,"discord-provider");Directory.CreateDirectory(Path.Combine(directory,"About"));
                new XDocument(new XElement("ModMetaData",new XElement("name","Discord test"),new XElement("author","Fixture"),new XElement("packageId","neko.discordpresence"),new XElement("supportedVersions",new XElement("li","1.7")))).Save(Path.Combine(directory,"About/About.xml"));
                var meta=new ModMetaData(directory);
                mods.SetValue(null,new List<ModMetaData>{meta});index.SetValue(null,new Dictionary<string,List<ModMetaData>>{{"neko.discordpresence",new(){meta}}});
                string root=Path.Combine(f.Repository,"TorannMagic.Integrations");
                var xml=new System.Xml.XmlDocument();xml.Load(Path.Combine(root,"LoadFolders.xml"));
                var folders=new ModLoadFolders();folders.LoadDataFromXmlCustom(xml.DocumentElement!);
                foreach(bool enabled in new[]{false,true})
                {
                    active.SetValue(null,new HashSet<string>(enabled?new[]{"neko.discordpresence"}:Array.Empty<string>()));
                    var roots=folders.FoldersForVersion("1.7").Where(x=>x.ShouldLoad).Select(x=>Path.Combine(root,x.folderName)).ToList();
                    var files=ModContentPack.GetAllFilesForMod(null,"Defs/",null,roots).Values;
                    Check.Equal(enabled?1:0,files.Count(x=>x.FullName.Contains("DiscordPresenceCompat")),"native provider root activation");
                }
            }
            finally{mods.SetValue(null,oldMods);index.SetValue(null,oldIndex);active.SetValue(null,oldActive);}
        });
        if(string.IsNullOrEmpty(vendor))yield break;
        yield return new("DiscordPresence.NativeResearchAndPriority", f =>
        {
            var asm=Assembly.LoadFrom(vendor);
            var type=asm.GetType("NekoDiscordPresence.PresenceTextDef",true)!;
            var match=type.GetMethod("Matches",BindingFlags.Instance|BindingFlags.NonPublic)!;
            var flags=BindingFlags.Static|BindingFlags.NonPublic;
            var active=typeof(ModsConfig).GetField("activeModsHashSet",flags)!;
            var previousActive=active.GetValue(null);var previousGame=Current.Game;
            try
            {
                active.SetValue(null,new HashSet<string>{"torann.arimworldofmagic","neko.discordpresence"});
                Current.Game=(Game)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Game));
                Current.Game.researchManager=new ResearchManager();
                foreach(var node in Definitions(Path.Combine(f.Repository,"TorannMagic.Integrations")))
                {
                    var instance=Activator.CreateInstance(type)!;
                    type.GetField("context")!.SetValue(instance,Enum.Parse(type.GetField("context")!.FieldType,node.Element("context")!.Value));
                    type.GetField("requiredMods")!.SetValue(instance,new List<string>{"Torann.ARimworldOfMagic"});
                    var research=new ResearchProjectDef{defName=node.Element("requiredResearch")!.Element("li")!.Value,baseCost=100};
                    type.GetField("requiredResearch")!.SetValue(instance,new List<ResearchProjectDef>{research});
                    Check.Equal(false,(bool)match.Invoke(instance,[true,null,0,false])!,"unfinished research must not claim unlock");
                    research.baseCost=0;
                    Check.Equal(true,(bool)match.Invoke(instance,[true,null,0,false])!,"finished research unlocks state");
                    Check.Equal(false,(bool)match.Invoke(instance,[false,null,0,false])!,"menu never matches");
                    active.SetValue(null,new HashSet<string>());
                    Check.Equal(false,(bool)match.Invoke(instance,[true,null,0,false])!,"missing RWoM does not match");
                    active.SetValue(null,new HashSet<string>{"torann.arimworldofmagic","neko.discordpresence"});
                    var slotType=asm.GetType("NekoDiscordPresence.PresenceBuilder+Slot",true)!;
                    var slot=Activator.CreateInstance(slotType,true)!;
                    var offer=slotType.GetMethod("Offer")!;
                    offer.Invoke(slot,["world map",40]);offer.Invoke(slot,[node.Element("state")!.Value,(int)node.Element("priority")!]);
                    Check.Equal("world map",(string)slotType.GetField("Text")!.GetValue(slot)!,"host priority wins using real slot");
                }
                // Invoke only the pure activity builder, never Tick/DiscordIpc.
                // A high-priority mod event must not leak through private mode.
                var api=asm.GetType("NekoDiscordPresence.PresenceAPI",true)!;
                var show=api.GetMethods().Single(m=>m.Name=="ShowEvent");
                var eventArgs=show.GetParameters().Select(p=>p.HasDefaultValue?p.DefaultValue:null).ToArray();
                eventArgs[0]="rwom.test.privacy";eventArgs[1]="RWoM_PRIVATE_SENTINEL";
                eventArgs[2]=Convert.ChangeType(45,show.GetParameters()[2].ParameterType);eventArgs[3]=999;
                show.Invoke(null,eventArgs);
                var previousLanguage=LanguageDatabase.activeLanguage;var previousDefault=LanguageDatabase.defaultLanguage;
                try
                {
                    var language=(LoadedLanguage)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(LoadedLanguage));
                    language.folderName="English";
                    typeof(LoadedLanguage).GetField("dataIsLoaded",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(language,true);
                    typeof(LoadedLanguage).GetField("workerInt",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(language,new LanguageWorker_English());
                    language.keyedReplacements=new Dictionary<string,LoadedLanguage.KeyedReplacement>{["NDP_MainMenu"]=new(){key="NDP_MainMenu",value="Main menu"}};
                    LanguageDatabase.activeLanguage=LanguageDatabase.defaultLanguage=language;
                    Current.Game=null;
                    var settingsType=asm.GetType("NekoDiscordPresence.PresenceSettings",true)!;
                    var settings=Activator.CreateInstance(settingsType)!;
                    settingsType.GetField("privateMode")!.SetValue(settings,true);
                    settingsType.GetField("showTimer")!.SetValue(settings,false);
                    settingsType.GetField("showButton")!.SetValue(settings,false);
                    var build=asm.GetType("NekoDiscordPresence.PresenceBuilder",true)!.GetMethod("BuildActivity",flags)!;
                    var json=(string)build.Invoke(null,[settings])!;
                    Check.Equal(false,json.Contains("RWoM_PRIVATE_SENTINEL"),"private host output excludes mod events");
                    Check.Equal(false,json.Contains("\"state\""),"private host output has no mod state");
                }
                finally{LanguageDatabase.activeLanguage=previousLanguage;LanguageDatabase.defaultLanguage=previousDefault;api.GetMethod("ClearEvent")!.Invoke(null,["rwom.test.privacy"]);}
            }
            finally{Current.Game=previousGame;active.SetValue(null,previousActive);}
        });
    }
    static IEnumerable<XElement> Definitions(string root)=>XDocument.Load(Path.Combine(root,"v1.7/DiscordPresenceCompat/Defs/Presence.xml")).Root!.Elements();
}
