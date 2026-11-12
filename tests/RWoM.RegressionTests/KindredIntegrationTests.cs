using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using System.Xml.Linq;
using RimWorld;
using Verse;

namespace RWoM.RegressionTests;

// The vendor's priority-0 postfix and vanilla both consult the mutant whitelist.
// This adapter may remove that one restriction; it must not grant needs or undo
// the pawn's ordinary enabler/disabler checks.
internal static class KindredIntegrationTests
{
    private const string PackageId = "tanyavonhart.kindred";
    private const string RelativeRoot = "v1.7/KindredCompat";
    private const string PatchName = "Kindred_RisenNeeds.xml";
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static IEnumerable<TestCase> Cases()
    {
        yield return new("KindredIntegration.OptionalNativeLoadGate", OptionalNativeLoadGate);
        foreach (var (name, whitelist) in new[]
        {
            ("Empty", "<needWhitelist />"),
            ("Missing", ""),
            ("ExistingOtherNeed", "<needWhitelist><li>VendorEnergy</li></needWhitelist>"),
            ("ExistingMana", "<needWhitelist><li>TM_Mana</li><li>VendorEnergy</li></needWhitelist>"),
            ("AlreadyPatched", "<needWhitelist><li>TM_Mana</li><li>TM_Stamina</li></needWhitelist>")
        })
            yield return new("KindredIntegration.NativePatch." + name, f => NativePatch(f, whitelist));
        yield return new("KindredIntegration.AbsentTargetIsNoOp", AbsentTargetIsNoOp);
        yield return new("KindredIntegration.NativeNeedsRespectEnablersAndDisablers", NativeNeedsRespectEnablersAndDisablers);
    }

    private static string Root(RuntimeFixture f) => IntegrationPackageTests.Root(f);

    private static XmlDocument ReadXml(string path)
    {
        var document = new XmlDocument();
        document.Load(path);
        return document;
    }

    private static void ApplyPatch(RuntimeFixture f, XmlDocument definitions)
    {
        var patch = ReadXml(Path.Combine(Root(f), RelativeRoot, "Patches", PatchName));
        var operations = patch.SelectNodes("/Patch/Operation")!;
        Check.Equal(true, operations.Count > 0, "adapter has native patch operations");
        foreach (XmlNode node in operations)
            Check.Equal(true, DirectXmlToObject.ObjectFromXml<PatchOperation>(node, false).Apply(definitions),
                "native Kindred whitelist operation succeeds");
    }

    private static XmlDocument Mutants(string whitelist)
    {
        var definitions = new XmlDocument();
        definitions.LoadXml("<Defs><MutantDef><defName>Kindred_Risen</defName>" +
            "<disableNeeds>true</disableNeeds><canGainXP>true</canGainXP><canBeDrafted>true</canBeDrafted>" +
            "<hediff>Kindred_RisenServant</hediff><disableAging>true</disableAging>" + whitelist +
            "</MutantDef><MutantDef><defName>OtherMod_Undead</defName><disableNeeds>true</disableNeeds>" +
            "<needWhitelist><li>OtherResource</li></needWhitelist><canGainXP>false</canGainXP></MutantDef>" +
            "<HediffDef><defName>Kindred_GhoulBond</defName><stages><li><painFactor>0.8</painFactor></li></stages></HediffDef></Defs>");
        return definitions;
    }

    private static void NativePatch(RuntimeFixture f, string whitelist)
    {
        var definitions = Mutants(whitelist);
        var before = (XmlDocument)definitions.CloneNode(true);
        var previousEntries = definitions.SelectNodes("/Defs/MutantDef[defName='Kindred_Risen']/needWhitelist/li")!
            .Cast<XmlNode>().Select(x => x.InnerText).ToArray();
        ApplyPatch(f, definitions);
        var risen = definitions.SelectSingleNode("/Defs/MutantDef[defName='Kindred_Risen']")!;
        Check.Equal(1, risen.SelectNodes("needWhitelist")!.Count, "one whitelist even when vendor omitted it");
        Check.Equal(1, risen.SelectNodes("needWhitelist/li[text()='TM_Mana']")!.Count, "mana added once");
        Check.Equal(1, risen.SelectNodes("needWhitelist/li[text()='TM_Stamina']")!.Count, "stamina added once");
        var entries = risen.SelectNodes("needWhitelist/li")!.Cast<XmlNode>().Select(x => x.InnerText).ToArray();
        Check.Equal(true, previousEntries.All(entries.Contains), "pre-existing vendor needs retained");
        Check.Equal(true, entries.All(x => x is "TM_Mana" or "TM_Stamina" || previousEntries.Contains(x)),
            "no natural or unrelated need added");
        // Remove precisely the permitted field from both trees: all other
        // definitions and every unrelated field must be byte-for-byte unchanged.
        var withoutWhitelist = (XmlDocument)definitions.CloneNode(true);
        foreach (var document in new[] { before, withoutWhitelist })
        {
            var node = document.SelectSingleNode("/Defs/MutantDef[defName='Kindred_Risen']/needWhitelist");
            node?.ParentNode!.RemoveChild(node);
        }
        Check.Equal(before.OuterXml, withoutWhitelist.OuterXml, "only the target whitelist changes");
        string once = definitions.OuterXml;
        ApplyPatch(f, definitions);
        Check.Equal(once, definitions.OuterXml, "repeated native application is idempotent");
    }

    private static void AbsentTargetIsNoOp(RuntimeFixture f)
    {
        var definitions = Mutants("<needWhitelist />");
        var target = definitions.SelectSingleNode("/Defs/MutantDef[defName='Kindred_Risen']")!;
        target.ParentNode!.RemoveChild(target);
        string before = definitions.OuterXml;
        ApplyPatch(f, definitions);
        ApplyPatch(f, definitions);
        Check.Equal(before, definitions.OuterXml, "absent Kindred target does not modify another mutant or ghoul");
    }

    private static void OptionalNativeLoadGate(RuntimeFixture f)
    {
        var metadata = XDocument.Load(Path.Combine(Root(f), "About/About.xml")).Root!;
        Check.Equal(true, metadata.Element("loadAfter")!.Elements("li").Any(x => x.Value == PackageId),
            "Integrations loads after optional Kindred");
        Check.Equal(false, metadata.Element("modDependencies")!.Elements("li").Any(x => x.Element("packageId")?.Value == PackageId),
            "Kindred remains optional");
        var folders = new ModLoadFolders();
        folders.LoadDataFromXmlCustom(ReadXml(Path.Combine(Root(f), "LoadFolders.xml")).DocumentElement!);
        var folder = folders.FoldersForVersion("1.7").Single(x => x.folderName == Path.Combine("v1.7", "KindredCompat"));
        Check.Equal(PackageId, folder.requiredAnyOfPackageIds.Single(), "exact package gate, not translated display name");

        var mods = typeof(ModLister).GetField("mods", All)!;
        var index = typeof(ModLister).GetField("modsByPackageIdIgnorePostfix", All)!;
        var active = typeof(ModsConfig).GetField("activeModsHashSet", All)!;
        object? priorMods = mods.GetValue(null), priorIndex = index.GetValue(null), priorActive = active.GetValue(null);
        string directory = Path.Combine(f.WorkingDirectory, "kindred-provider");
        Directory.CreateDirectory(Path.Combine(directory, "About"));
        new XDocument(new XElement("ModMetaData", new XElement("name", "Deliberately unrelated display name"),
            new XElement("author", "Fixture"), new XElement("packageId", PackageId),
            new XElement("supportedVersions", new XElement("li", "1.7")))).Save(Path.Combine(directory, "About/About.xml"));
        try
        {
            var provider = new ModMetaData(directory);
            mods.SetValue(null, new List<ModMetaData> { provider });
            index.SetValue(null, new Dictionary<string, List<ModMetaData>> { [PackageId] = [provider] });
            foreach (var ids in new[] { Array.Empty<string>(), new[] { "unrelated.kindred" }, new[] { PackageId } })
            {
                active.SetValue(null, new HashSet<string>(ids));
                bool expected = ids.Contains(PackageId);
                Check.Equal(expected, folder.ShouldLoad, "native folder activation: " + string.Join(",", ids));
                var roots = folders.FoldersForVersion("1.7").Where(x => x.ShouldLoad)
                    .Select(x => Path.Combine(Root(f), x.folderName)).ToList();
                var files = ModContentPack.GetAllFilesForMod(null, "Patches/", null, roots).Values;
                Check.Equal(expected ? 1 : 0, files.Count(x => x.Name == PatchName), "native enumeration honors optional gate");
            }
            var contentFolders = new ModLoadFolders();
            contentFolders.LoadDataFromXmlCustom(ReadXml(Path.Combine(f.Repository, "LoadFolders.xml")).DocumentElement!);
            var contentFiles = ModContentPack.GetAllFilesForMod(null, "Patches/", null,
                contentFolders.FoldersForVersion("1.7").Select(x => Path.Combine(f.Repository, x.folderName)).ToList()).Values;
            Check.Equal(0, contentFiles.Count(x => x.Name == PatchName), "Content does not also own the vendor adapter");
        }
        finally
        {
            mods.SetValue(null, priorMods);
            index.SetValue(null, priorIndex);
            active.SetValue(null, priorActive);
        }
    }

    private static void NativeNeedsRespectEnablersAndDisablers(RuntimeFixture f)
    {
        using var scope = new NeedsScope();
        var mana = LoadNeed(f, "TM_Mana");
        var stamina = LoadNeed(f, "TM_Stamina");
        var food = new NeedDef { defName = "Food" };
        var rest = new NeedDef { defName = "Rest" };
        var mood = new NeedDef { defName = "Mood" };
        NeedDefOf.Food = food;
        NeedDefOf.Rest = rest;
        foreach (var need in new[] { food, rest, mood }) DefDatabase<NeedDef>.Add(need);

        var definitions = Mutants("<needWhitelist />");
        var risen = new MutantDef { defName = "Kindred_Risen", disableNeeds = true, needWhitelist = [] };
        DefDatabase<MutantDef>.Add(risen);
        var pawn = PolicyPawn(risen);
        var magic = LoadEnabler(f, "TM_Mana", mana);
        var might = LoadEnabler(f, "TM_Stamina", stamina);
        SetHediffs(pawn, magic, might);
        Check.Equal(false, ShouldHaveNeed(pawn, mana), "unpatched risen refuses mana despite valid enabler");
        Check.Equal(false, ShouldHaveNeed(pawn, stamina), "unpatched risen refuses stamina despite valid enabler");
        ApplyPatch(f, definitions);
        risen.needWhitelist = definitions.SelectNodes("/Defs/MutantDef[defName='Kindred_Risen']/needWhitelist/li")!
            .Cast<XmlNode>().Select(x => DefDatabase<NeedDef>.GetNamed(x.InnerText)).ToList();
        Check.Equal(true, ShouldHaveNeed(pawn, mana), "patched risen admits enabled mana through native policy");
        Check.Equal(true, ShouldHaveNeed(pawn, stamina), "patched risen admits enabled stamina through native policy");
        foreach (var need in new[] { food, rest, mood })
            Check.Equal(false, ShouldHaveNeed(pawn, need), "natural need still suppressed: " + need.defName);

        SetHediffs(pawn);
        Check.Equal(false, ShouldHaveNeed(pawn, mana), "whitelist alone does not enable mana");
        Check.Equal(false, ShouldHaveNeed(pawn, stamina), "whitelist alone does not enable stamina");
        SetHediffs(pawn, magic);
        Check.Equal(true, ShouldHaveNeed(pawn, mana), "magic enabler independently grants mana");
        Check.Equal(false, ShouldHaveNeed(pawn, stamina), "magic enabler cannot grant stamina");
        SetHediffs(pawn, might);
        Check.Equal(false, ShouldHaveNeed(pawn, mana), "might enabler cannot grant mana");
        Check.Equal(true, ShouldHaveNeed(pawn, stamina), "might enabler independently grants stamina");

        var blocker = new HediffDef { defName = "KindredTest_NeedBlocker", stages = [new HediffStage { disablesNeeds = [mana, stamina] }] };
        SetHediffs(pawn, magic, might, blocker);
        Check.Equal(false, ShouldHaveNeed(pawn, mana), "vanilla hediff disabler still beats mana enabler");
        Check.Equal(false, ShouldHaveNeed(pawn, stamina), "vanilla hediff disabler still beats stamina enabler");
        SetHediffs(pawn, magic, might);
        pawn.def.race.intelligence = Intelligence.Animal;
        foreach (var need in new[] { mana, stamina })
            Check.Equal(false, ShouldHaveNeed(pawn, need), "minimum intelligence still applies: " + need.defName);
        pawn.def.race.intelligence = Intelligence.Humanlike;
        var oldFilter = mana.developmentalStageFilter;
        mana.developmentalStageFilter = DevelopmentalStage.Child;
        Check.Equal(false, ShouldHaveNeed(pawn, mana), "developmental eligibility is not force-admitted");
        mana.developmentalStageFilter = oldFilter;

        Set(pawn.mutant, "def", new MutantDef { defName = "OtherMod_Undead", disableNeeds = true, needWhitelist = [] });
        Check.Equal(false, ShouldHaveNeed(pawn, mana), "another mutant's mana restriction remains");
        Check.Equal(false, ShouldHaveNeed(pawn, stamina), "another mutant's stamina restriction remains");
        pawn.mutant = null;
        Check.Equal(true, ShouldHaveNeed(pawn, mana), "ordinary enabled pawn keeps mana");
        Check.Equal(true, ShouldHaveNeed(pawn, stamina), "ordinary enabled pawn keeps stamina");
        foreach (var need in new[] { food, rest, mood })
            Check.Equal(true, ShouldHaveNeed(pawn, need), "natural need was blocked by mutant policy, not a broken fixture: " + need.defName);
        RuntimeLog.AssertClean();
    }

    private static NeedDef LoadNeed(RuntimeFixture f, string name)
    {
        var xml = ReadXml(Path.Combine(f.Repository, "v1.7/Defs/NeedDefs", name + ".xml"));
        var need = DirectXmlToObject.ObjectFromXml<NeedDef>(xml.SelectSingleNode("/Defs/NeedDef")!, false);
        Check.Equal(name, need.defName, "real shipped resource definition");
        Check.Equal(true, need.onlyIfCausedByHediff, "resource still requires its RWoM enabler");
        DefDatabase<NeedDef>.Add(need);
        return need;
    }

    private static HediffDef LoadEnabler(RuntimeFixture f, string resource, NeedDef need)
    {
        var xml = XDocument.Load(Path.Combine(f.Repository, "v1.7/Defs/NeedDefs", resource + ".xml"));
        var source = xml.Root!.Element("HediffDef")!;
        Check.Equal(resource, source.Element("stages")!.Element("li")!.Element("enablesNeeds")!.Element("li")!.Value,
            "shipped RWoM hediff enables the matching resource");
        // Use real health stages/cache logic without invoking graphics, injury
        // notifications or unrelated hediff comps; no enabler cache is faked.
        var enabler = new HediffDef { defName = source.Element("defName")!.Value, stages = [new HediffStage { enablesNeeds = [need] }] };
        DefDatabase<HediffDef>.Add(enabler);
        return enabler;
    }

    private static Pawn PolicyPawn(MutantDef mutant)
    {
        var race = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
        race.defName = "KindredTestPawn";
        race.race = new RaceProperties { intelligence = Intelligence.Humanlike, foodType = FoodTypeFlags.OmnivoreHuman, needsRest = true };
        var pawn = new Pawn { def = race };
        pawn.health = new Pawn_HealthTracker(pawn);
        pawn.mutant = new Pawn_MutantTracker(pawn);
        Set(pawn.mutant, "def", mutant);
        Set(pawn.mutant, "hasTurned", true);
        // The parameterless tracker avoids constructing needs/UI textures; the
        // production eligibility method itself is called unchanged. An absent
        // age tracker has vanilla DevelopmentalStage.Adult semantics.
        pawn.needs = new Pawn_NeedsTracker();
        Set(pawn.needs, "pawn", pawn);
        return pawn;
    }

    private static void SetHediffs(Pawn pawn, params HediffDef[] definitions)
    {
        pawn.health.hediffSet.hediffs.Clear();
        foreach (var definition in definitions)
            pawn.health.hediffSet.hediffs.Add(new Hediff { pawn = pawn, def = definition });
        typeof(HediffSet).GetMethod("CacheNeeds", All)!.Invoke(pawn.health.hediffSet, null);
    }

    private static bool ShouldHaveNeed(Pawn pawn, NeedDef need) =>
        (bool)typeof(Pawn_NeedsTracker).GetMethod("ShouldHaveNeed", All)!.Invoke(pawn.needs, [need])!;

    private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, All)!.SetValue(owner, value);

    private sealed class NeedsScope : IDisposable
    {
        private readonly Game? game = Current.Game;
        private readonly DatabaseSnapshot<NeedDef> needs = new();
        private readonly DatabaseSnapshot<HediffDef> hediffs = new();
        private readonly DatabaseSnapshot<MutantDef> mutants = new();
        private readonly (FieldInfo Field, object? Value)[] defOf;

        internal NeedsScope()
        {
            RuntimeLog.EnsureHeadlessDefOfInitialized(typeof(NeedDefOf));
            defOf = typeof(NeedDefOf).GetFields(BindingFlags.Static | BindingFlags.Public)
                .Select(x => (x, x.GetValue(null))).ToArray();
            DefDatabase<NeedDef>.Clear();
            DefDatabase<HediffDef>.Clear();
            DefDatabase<MutantDef>.Clear();
        }

        public void Dispose()
        {
            try
            {
                foreach (var (field, value) in defOf) field.SetValue(null, value);
                needs.Dispose();
                hediffs.Dispose();
                mutants.Dispose();
            }
            finally { Current.Game = game; }
        }
    }

    // Restore the native containers directly, including the short-hash index:
    // Clear/Add alone would silently discard that map or rewrite prior indices.
    private sealed class DatabaseSnapshot<T> : IDisposable where T : Def
    {
        private readonly T[] definitions = DefDatabase<T>.AllDefsListForReading.ToArray();
        private readonly IDictionary names = (IDictionary)typeof(DefDatabase<T>).GetField("defsByName", All)!.GetValue(null)!;
        private readonly IDictionary hashes = (IDictionary)typeof(DefDatabase<T>).GetField("defsByShortHash", All)!.GetValue(null)!;
        private readonly DictionaryEntry[] oldNames;
        private readonly DictionaryEntry[] oldHashes;

        internal DatabaseSnapshot()
        {
            oldNames = names.Keys.Cast<object>().Select(key => new DictionaryEntry(key, names[key])).ToArray();
            oldHashes = hashes.Keys.Cast<object>().Select(key => new DictionaryEntry(key, hashes[key])).ToArray();
        }

        public void Dispose()
        {
            var list = DefDatabase<T>.AllDefsListForReading;
            list.Clear();
            list.AddRange(definitions);
            names.Clear();
            foreach (var entry in oldNames) names.Add(entry.Key, entry.Value);
            hashes.Clear();
            foreach (var entry in oldHashes) hashes.Add(entry.Key, entry.Value);
        }
    }
}
