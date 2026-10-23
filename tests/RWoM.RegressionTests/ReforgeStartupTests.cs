using System.Reflection;
using System.Xml;
using TorannMagic.ModOptions;
using Verse;

namespace RWoM.RegressionTests;

internal static class ReforgeStartupTests
{
    static readonly Assembly Mod = typeof(Settings).Assembly;
    static Type Required(string name) => Check.NotNull(Mod.GetType("TorannMagic.Reforge." + name), "Reforge foundation type " + name);
    static object Startup() => Activator.CreateInstance(Required("StartupConfiguration"))!;
    static string Active(object state) => (string)state.GetType().GetProperty("ActiveMode")!.GetValue(state)!;
    static void Request(Settings settings, string mode) => Check.NotNull(typeof(Settings).GetField("requestedReforgeMode"), "Persisted startup preference").SetValue(settings, mode);
    static void Capture(object state, Settings settings, bool multiplayer = false) => state.GetType().GetMethod("Capture")!.Invoke(state, [settings, multiplayer]);
    static string? Validate(string xml, string mode)
    {
        var doc = new XmlDocument(); doc.LoadXml(xml);
        return (string?)Required("CampaignBoundary").GetMethod("Validate")!.Invoke(null, [doc.DocumentElement, mode]);
    }
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("Reforge.DefaultClassic", f => { var state = Startup(); Capture(state, new Settings()); Check.Equal("Classic", Active(state), "Unconfigured process remains Classic"); });
        yield return new("Reforge.PendingCannotHotSwitch", f => {
            var settings = new Settings(); var state = Startup(); Capture(state, settings); Request(settings, "Reforge"); Capture(state, settings);
            Check.Equal("Classic", Active(state), "Repeated capture cannot apply pending mode");
            var restarted = Startup(); Capture(restarted, settings); Check.Equal("Reforge", Active(restarted), "Independent restarted process captures request");
        });
        yield return new("Reforge.InvalidPreferenceFailsClassic", f => { var settings = new Settings(); Request(settings, "unknown"); var state = Startup(); Capture(state, settings); Check.Equal("Classic", Active(state), "Unknown preference fails safely"); });
        yield return new("Reforge.MultiplayerDisablesExperimentalStartup", f => { var settings = new Settings(); Request(settings, "Reforge"); var state = Startup(); Capture(state, settings, true); Check.Equal("Classic", Active(state), "MP cannot activate unsupported Reforge"); Check.Equal(true, (bool)state.GetType().GetProperty("MultiplayerBlocked")!.GetValue(state)!, "Fallback carries explicit reason"); });
        yield return new("Reforge.MultiplayerPresenceSurvivesClassicBoot", f => {
            var state = Startup(); var settings = new Settings(); Capture(state, settings, true); Request(settings, "Reforge");
            Check.Equal(true, (bool)Check.NotNull(state.GetType().GetProperty("MultiplayerPresent"), "MP presence available to pending UI").GetValue(state)!, "Pending request can show MP blocker without recapture");
        });
        yield return new("Reforge.HarmonyDirectLoaderRefusesBeforeConstructors", f => {
            using var language = new Language(f); using var patches = new Patches(); patches.Add(Required("CampaignDirectLoadPatch"));
            string path = Path.Combine(f.WorkingDirectory, "direct.rws"); File.WriteAllText(path, "<savegame>" + Marker("Reforge") + "</savegame>");
            var previous = Current.Game;
            try { SavedGameLoaderNow.LoadGameFromSaveFileNow(Path.ChangeExtension(path, null)); throw new Exception("Direct load entered original"); }
            catch (InvalidOperationException e) { Check.Equal(true, e.Message.Contains("TM_ReforgeMismatch"), "Direct refusal reports reason"); }
            Check.Equal(true, ReferenceEquals(previous, Current.Game), "Direct loader cannot construct replacement before refusal");
        });
        yield return new("Reforge.LegacyIsClassic", f => { Check.Equal<string?>(null, Validate("<game/>", "Classic"), "Classic accepts legacy"); Check.Equal("TM_ReforgeLegacyRefused", Validate("<game/>", "Reforge"), "Legacy is never implicitly converted"); });
        yield return new("Reforge.HarmonyLoadRefusalPreservesCurrentGame", f => {
            using var language = new Language(f); using var patches = new Patches(); patches.Add(Required("CampaignLoadPatch"));
            string path = Path.Combine(f.WorkingDirectory, "wrong.rws"); File.WriteAllText(path, "<savegame>" + Marker("Reforge") + "</savegame>");
            byte[] before = File.ReadAllBytes(path); var previous = Current.Game;
            try { GameDataSaveLoader.LoadGame(Path.ChangeExtension(path, null)); throw new Exception("Wrong-profile load entered original"); }
            catch (InvalidOperationException e) { Check.Equal(true, e.Message.Contains("TM_ReforgeMismatch"), "Headless refusal is actionable"); }
            Check.Equal(true, before.SequenceEqual(File.ReadAllBytes(path)), "Refusal never rewrites source"); Check.Equal(true, ReferenceEquals(previous, Current.Game), "Preflight keeps existing game");
        });
        yield return new("Reforge.HarmonyComponentGuardStopsBeforeDeserialization", f => {
            using var language = new Language(f); using var patches = new Patches(); patches.Add(Required("CampaignScribePatch"));
            var doc = new XmlDocument(); doc.LoadXml(Marker("Reforge")); Scribe.loader.curXmlParent = doc.DocumentElement; Scribe.mode = LoadSaveMode.LoadingVars;
            var game = (Game)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Game));
            try { typeof(Game).GetMethod("ExposeSmallComponents", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(game, null); throw new Exception("Components were not refused"); }
            catch (TargetInvocationException e) { Check.Equal("TorannMagic.Reforge.ProfileLoadException", e.InnerException!.GetType().FullName, "Guard aborts before engine touches null components"); }
            Check.Equal(LoadSaveMode.Inactive, Scribe.mode, "Refused alternate path clears Scribe");
        });
        yield return new("Reforge.HarmonySaveHookWritesMarker", f => {
            using var language = new Language(f); using var patches = new Patches(); patches.Add(Required("CampaignScribePatch"));
            string path = Path.Combine(f.WorkingDirectory, "hook.xml"); Scribe.saver.InitSaving(path, "game");
            // Execute the discovered prefix as Harmony dispatches it, then skip the engine body:
            // an uninitialized Game has no story/quest managers in this headless host.
            patches.SkipSmallComponents();
            typeof(Game).GetMethod("ExposeSmallComponents", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Game)), null);
            Scribe.saver.FinalizeSaving(); var doc = new XmlDocument(); doc.Load(path);
            Check.Equal("Classic", doc.SelectSingleNode("/game/TM_ReforgeProfile/mode")!.InnerText, "Actual save-boundary patch writes active marker");
        });
        foreach (string mode in new[] { "Classic", "Reforge" })
            yield return new("Reforge.MatchingMarker." + mode, f => Check.Equal<string?>(null, Validate(Marker(mode), mode), "Matching foundation marker accepted"));
        yield return new("Reforge.WrongModeRefused", f => Check.Equal("TM_ReforgeMismatch", Validate(Marker("Reforge"), "Classic"), "Wrong mode refused"));
        yield return new("Reforge.UnknownSchemaRefused", f => Check.Equal("TM_ReforgeUnsupported", Validate(Marker("Classic", "9"), "Classic"), "Future schema cannot be guessed"));
        yield return new("Reforge.MalformedMarkerRefused", f => {
            foreach (string xml in new[] { "<game><TM_ReforgeProfile/></game>", Marker("bogus"), Marker("Classic", "x"), Marker("Classic").Replace("foundation-classic-v1", "future-policy"), "<game><TM_ReforgeProfile/><TM_ReforgeProfile/></game>" })
                Check.Equal("TM_ReforgeUnsupported", Validate(xml, "Classic"), "Malformed explicit markers cannot become legacy");
        });
        foreach(string field in new[]{"marker","schema","mode","policy"})
        foreach(string kind in new[]{"null-true","null-false","null-garbage","nested"}) {
        foreach(bool file in new[]{false,true}) {
            string target=field,mutation=kind;
            bool inspect=file;
            yield return new("Reforge.MarkerShape."+(inspect?"InspectFile.":"Validate.")+target+"."+mutation,f=>{
                foreach(string mode in new[]{"Classic","Reforge"}) {
                    var doc=new XmlDocument();doc.LoadXml(Marker(mode));var marker=doc.DocumentElement!["TM_ReforgeProfile"]!;var node=target=="marker"?marker:marker[target]!;
                    if(mutation=="nested") {if(target=="marker") {var wrapper=doc.CreateElement("value");while(node.HasChildNodes)wrapper.AppendChild(node.FirstChild!);node.AppendChild(wrapper);}else {var value=doc.CreateElement("value");value.InnerText=node.InnerText;node.InnerText="";node.AppendChild(value);}}
                    else node.SetAttribute("IsNull",mutation=="null-true"?"True":mutation=="null-false"?"False":"garbage");
                    if(!inspect) Check.Equal("TM_ReforgeUnsupported",Validate(doc.OuterXml,mode),"Pure preflight refuses malformed "+target+" "+mutation);
                    else {string path=Path.Combine(f.WorkingDirectory,"shape-"+mode+".rws");File.WriteAllText(path,"<savegame>"+doc.OuterXml+"</savegame>");var before=File.ReadAllBytes(path);
                    Check.Equal("TM_ReforgeUnsupported",(string?)Required("CampaignBoundary").GetMethod("InspectFile")!.Invoke(null,[path,mode]),"File preflight refuses malformed marker");Check.Equal(true,before.SequenceEqual(File.ReadAllBytes(path)),"File refusal preserves archive");}
                }
            });
        }
        }
        yield return new("Reforge.RealScribeSettingsRoundTrip", f => {
            var settings = new Settings(); Request(settings, "Reforge"); string path = Path.Combine(f.WorkingDirectory, "settings.xml");
            Scribe.saver.InitSaving(path, "settings"); settings.ExposeData(); Scribe.saver.FinalizeSaving();
            var loaded = new Settings(); Scribe.loader.InitLoading(path); loaded.ExposeData(); Scribe.loader.FinalizeLoading();
            var state = Startup(); Capture(state, loaded); Check.Equal("Reforge", Active(state), "Real Scribe retains next-start request");
        });
        yield return new("Reforge.RealScribeMarkerUsesCapturedMode", f => {
            var settings = new Settings(); var state = Startup(); Capture(state, settings); Request(settings, "Reforge");
            string path = Path.Combine(f.WorkingDirectory, "campaign.xml"); Scribe.saver.InitSaving(path, "game");
            Required("CampaignBoundary").GetMethod("WriteMarker")!.Invoke(null, [Active(state)]); Scribe.saver.FinalizeSaving();
            var doc = new XmlDocument(); doc.Load(path); Check.Equal("Classic", doc.SelectSingleNode("/game/TM_ReforgeProfile/mode")!.InnerText, "Pending request cannot leak into campaign");
            Check.Equal<string?>(null, Validate(doc.OuterXml, "Classic"), "Written Scribe marker passes preflight");
            Scribe.loader.InitLoading(path); object marker = Activator.CreateInstance(Required("CampaignProfile"))!;
            Scribe.EnterNode("TM_ReforgeProfile"); ((IExposable)marker).ExposeData(); Scribe.ExitNode(); Scribe.loader.FinalizeLoading();
            Check.Equal("Classic", (string)marker.GetType().GetField("mode")!.GetValue(marker)!, "Real marker round trip");
        });
    }
    sealed class Language : IDisposable
    {
        readonly LoadedLanguage previous = LanguageDatabase.activeLanguage, previousDefault = LanguageDatabase.defaultLanguage;
        public Language(RuntimeFixture f) {
            var language = (LoadedLanguage)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(LoadedLanguage));
            language.folderName = "English";
            typeof(LoadedLanguage).GetField("dataIsLoaded", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(language, true);
            typeof(LoadedLanguage).GetField("workerInt", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(language, new LanguageWorker_English());
            language.keyedReplacements = System.Xml.Linq.XDocument.Load(Path.Combine(f.Repository, "Languages/English/Keyed/TM_Reforge.xml")).Root!.Elements()
                .ToDictionary(e => e.Name.LocalName, e => new LoadedLanguage.KeyedReplacement { key = e.Name.LocalName, value = e.Value });
            LanguageDatabase.activeLanguage = LanguageDatabase.defaultLanguage = language;
        }
        public void Dispose() { LanguageDatabase.activeLanguage = previous; LanguageDatabase.defaultLanguage = previousDefault; }
    }
    static bool SkipBody() => false;
    sealed class Patches : IDisposable
    {
        readonly Assembly assembly = Assembly.Load("0Harmony");
        readonly object harmony;
        readonly string id = "rwom.reforge-test." + Guid.NewGuid();
        public Patches() => harmony = Activator.CreateInstance(assembly.GetType("HarmonyLib.Harmony")!, id)!;
        public void Add(Type type) { var processor = harmony.GetType().GetMethod("CreateClassProcessor")!.Invoke(harmony, [type])!; processor.GetType().GetMethod("Patch")!.Invoke(processor, null); }
        public void SkipSmallComponents() {
            var hook = Activator.CreateInstance(assembly.GetType("HarmonyLib.HarmonyMethod")!, typeof(ReforgeStartupTests).GetMethod(nameof(SkipBody), BindingFlags.NonPublic | BindingFlags.Static)!)!;
            // Run after the production prefix so a skipped engine body still tests marker output.
            hook.GetType().GetField("priority")!.SetValue(hook, -1000);
            harmony.GetType().GetMethod("Patch")!.Invoke(harmony, [typeof(Game).GetMethod("ExposeSmallComponents", BindingFlags.Instance | BindingFlags.NonPublic)!, hook, null, null, null]);
        }
        public void Dispose() => harmony.GetType().GetMethod("UnpatchAll")!.Invoke(harmony, [id]);
    }
    static string Marker(string mode, string schema = "1") => "<game><TM_ReforgeProfile><schema>" + schema + "</schema><mode>" + mode + "</mode><policy>foundation-classic-v1</policy></TM_ReforgeProfile></game>";
}



