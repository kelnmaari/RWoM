using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using RimWorld;
using TorannMagic;
using Verse;

namespace RWoM.RegressionTests;

// Reflection keeps the RED packet executable against the previously installed Content API.
internal static class WeaponSpecializationIntegrationTests
{
    static Assembly Integrations => Assembly.LoadFrom(Environment.GetEnvironmentVariable("RWOM_INTEGRATIONS_ASSEMBLY")!);
    static Type Model(string name) => Check.NotNull(Integrations.GetType("TorannMagic.Integrations." + name), "approved integration model missing: " + name);
    static Type Content => Check.NotNull(typeof(MagicData).Assembly.GetType("TorannMagic.ClassProgression.SuperSoldierWeapons"), "shared Content weapon API missing");
    static object? Call(Type type, string method, params object?[] args) => type.GetMethod(method, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, args);
    static T Field<T>(object value, string name) => (T)value.GetType().GetField(name)!.GetValue(value)!;
    static object Category(string name) => Enum.Parse(Check.NotNull(typeof(MagicData).Assembly.GetType("TorannMagic.ClassProgression.SuperSoldierWeaponCategory"), "category API missing"), name);
    static bool Set(string name, string category) => (bool)Call(Model("WeaponSpecializationSettings"), "Set", name, Category(category))!;
    static string Get(string? name) => Call(Model("WeaponSpecializationSettings"), "Get", name)!.ToString()!;
    static object Preview(ThingDef def, string school, int rank, int index = 0) => Call(Model("WeaponSpecializationPreview"), "Build", def, school, rank, index)!;
    static void Near(float expected, float actual, string message)
    {
        if (Math.Abs(expected - actual) > .00001f) throw new InvalidOperationException($"{message}: expected {expected}, got {actual}");
    }

    public static IEnumerable<TestCase> Cases()
    {
        yield return new("WeaponSpecializationIntegration.SettingsScribeRoundtripAndMissingMod", ScribeRoundtrip);
        yield return new("WeaponSpecializationIntegration.SettingsNormalizationAndReset", Normalization);
        yield return new("WeaponSpecializationIntegration.OverridePatchControlsRealMatching", OverrideMatching);
        yield return new("WeaponSpecializationIntegration.CatalogEligibilityAndSearch", Catalog);
        yield return new("WeaponSpecializationIntegration.PreviewLiteralSchoolValuesAndImmutability", PreviewValues);
        yield return new("WeaponSpecializationIntegration.PreviewInactiveAndRankBounds", PreviewInactive);
        yield return new("WeaponSpecializationIntegration.PreviewOriginalVerbIndexAndCustomWarning", PreviewVerbs);
        yield return new("WeaponSpecializationIntegration.PreviewNativeStatLimitsAfterRawEnhancement", PreviewStatLimits);
        yield return new("WeaponSpecializationIntegration.PreviewSparseDefinitionsNeverThrow", PreviewSparse);
        yield return new("WeaponSpecializationIntegration.IndependentWindowWithoutFinder", IndependentWindow);
        yield return new("WeaponSpecializationIntegration.LoadedLocalizationKeyParity", Localization);
    }

    static void ScribeRoundtrip(RuntimeFixture f)
    {
        using var scope = new SettingsScope();
        Check.Equal(true, Set("Absent_Mod_Weapon", "Shotgun"), "missing mod can be configured");
        Check.Equal(true, Set("TestWeapon", "Disabled"), "disabled persisted independently");
        var pack = LoadedModManager.RunningModsListForReading[0];
        bool added = !pack.assemblies.loadedAssemblies.Contains(Integrations);
        if (added) pack.assemblies.loadedAssemblies.Add(Integrations);
        try
        {
            ModSettings settings = (ModSettings)scope.Current;
            var path = Path.Combine(f.WorkingDirectory, "integration-settings.xml");
            try { Scribe.saver.InitSaving(path, "regression"); Scribe_Deep.Look(ref settings, "settings"); Scribe.saver.FinalizeSaving(); }
            finally { Scribe.ForceStop(); }
            scope.Current = Activator.CreateInstance(Model("IntegrationSettings"))!;
            settings = null!;
            try { Scribe.loader.InitLoading(path); Scribe_Deep.Look(ref settings, "settings"); Scribe.loader.FinalizeLoading(); }
            finally { Scribe.ForceStop(); }
            scope.Current = Check.NotNull(settings, "settings loaded by actual Scribe");
            Check.Equal("Shotgun", Get("Absent_Mod_Weapon"), "absent defs retained across actual save/load");
            Check.Equal("Disabled", Get("TestWeapon"), "disabled retained across actual save/load");
            Check.Equal("Auto", Get("UnconfiguredWeapon"), "unconfigured default remains Auto");
            var corruptPath = Path.Combine(f.WorkingDirectory, "corrupt-settings.xml");
            new XDocument(new XElement("regression", new XElement("settings",
                new XAttribute("Class", "TorannMagic.Integrations.IntegrationSettings"),
                new XElement("weaponCategories",
                    new XElement("keys", new XElement("li", "StillAbsent"), new XElement("li", "BadText"), new XElement("li", "BadNumber"),
                        new XElement("li", "NullValue"), new XElement("li", "AutoSaved"), new XElement("li", new XAttribute("IsNull", "True"))),
                    new XElement("values", new XElement("li", "Rifle"), new XElement("li", "not-a-category"), new XElement("li", "999"),
                        new XElement("li", new XAttribute("IsNull", "True")), new XElement("li", "Auto"), new XElement("li", "Pistol")))))).Save(corruptPath);
            settings = null!;
            try { Scribe.loader.InitLoading(corruptPath); Scribe_Deep.Look(ref settings, "settings"); Scribe.loader.FinalizeLoading(); }
            finally { Scribe.ForceStop(); }
            scope.Current = Check.NotNull(settings, "hand-authored corrupt settings still load");
            Check.Equal("Rifle", Get("StillAbsent"), "valid missing def retained in corrupt payload");
            Check.Equal(1, Field<IDictionary>(scope.Current, "weaponCategories").Count, "unknown enum/text, null value/key and Auto removed without losing valid override");
        }
        finally { if (added) pack.assemblies.loadedAssemblies.Remove(Integrations); }
    }

    static void Normalization(RuntimeFixture f)
    {
        using var scope = new SettingsScope();
        var field = Model("IntegrationSettings").GetField("weaponCategories");
        Check.NotNull(field, "settings dictionary is exposed to the UI");
        var dictionary = (IDictionary)field!.GetValue(scope.Current)!;
        dictionary["UnknownDef"] = Category("Pistol");
        dictionary["AutoSaved"] = Category("Auto");
        dictionary["BadSaved"] = Enum.ToObject(Category("Auto").GetType(), 999);
        dictionary[""] = Category("Rifle");
        try { Scribe.mode = LoadSaveMode.PostLoadInit; ((ModSettings)scope.Current).ExposeData(); }
        finally { Scribe.ForceStop(); }
        Check.Equal(1, ((IDictionary)field.GetValue(scope.Current)!).Count, "post-load drops Auto, invalid enum and empty key, not unknown defs");
        Check.Equal("Pistol", Get("UnknownDef"), "unknown defs survive normalization");
        Check.Equal(false, Set("UnknownDef", "Pistol"), "identical edits are not changes");
        Check.Equal(false, Set(null!, "Pistol"), "null key safely ignored");
        Check.Equal(false, Set("", "Rifle"), "empty key safely ignored");
        Check.Equal("Auto", Get(null), "null lookup is Auto");
        Check.Equal(true, (bool)Call(Model("WeaponSpecializationSettings"), "Reset", "UnknownDef")!, "selected reset removes explicit category");
        Check.Equal(false, (bool)Call(Model("WeaponSpecializationSettings"), "Reset", "UnknownDef")!, "repeated reset is unchanged");
        Set("First", "Rifle"); Set("Second", "Shotgun");
        Check.Equal(true, Set("First", "Auto"), "Auto removes stored override");
        Check.Equal("Auto", Get("First"), "Auto defaults after reset");
        Check.Equal(true, (bool)Call(Model("WeaponSpecializationSettings"), "ResetAll")!, "all reset removes remaining entries");
        Check.Equal(false, (bool)Call(Model("WeaponSpecializationSettings"), "ResetAll")!, "empty all reset is unchanged");
        field.SetValue(scope.Current, null);
        try { Scribe.mode = LoadSaveMode.PostLoadInit; ((ModSettings)scope.Current).ExposeData(); }
        finally { Scribe.ForceStop(); }
        Check.Equal("Auto", Get("Any"), "null saved dictionary is safe");
        Check.Equal(true, Set("Restored", "Pistol"), "writes recover from null dictionary");
        Check.Equal(false, (bool)Call(Model("WeaponSpecializationSettings"), "Set", "Invalid", Enum.ToObject(Category("Auto").GetType(), -1))!, "invalid explicit category is never stored");
    }

    static void OverrideMatching(RuntimeFixture f)
    {
        using var scope = new SettingsScope();
        using var categories = new SavedDefinitions<WeaponCategoryList>();
        DefDatabase<WeaponCategoryList>.Clear();
        DefDatabase<WeaponCategoryList>.Add(new WeaponCategoryList { defName = "TM_Category_Rifles", weaponDefNames = ["*"] });
        var def = Weapon("IntegrationAutopistol");
        Check.Equal(true, (bool)Call(Content, "Matches", def, "TM_RifleSpec")!, "Auto retains literal wildcard");
        using (var hooks = new OverrideHooks())
        {
            Set(def.defName, "Shotgun");
            Check.Equal(false, (bool)Call(Content, "Matches", def, "TM_PistolSpec")!, "override beats pistol name");
            Check.Equal(false, (bool)Call(Content, "Matches", def, "TM_RifleSpec")!, "override beats wildcard");
            Check.Equal(true, (bool)Call(Content, "Matches", def, "TM_ShotgunSpec")!, "explicit school matches");
            Set(def.defName, "Disabled");
            foreach (string school in Schools) Check.Equal(false, (bool)Call(Content, "Matches", def, school)!, "disabled rejects " + school);
            Call(Model("WeaponSpecializationSettings"), "Reset", def.defName);
            Check.Equal(true, (bool)Call(Content, "Matches", def, "TM_RifleSpec")!, "reset restores automatic wildcard");
        }
        Set(def.defName, "Disabled");
        Check.Equal(true, (bool)Call(Content, "Matches", def, "TM_RifleSpec")!, "removing integration hook restores Content-only behavior");
    }

    static readonly string[] Schools = ["TM_PistolSpec", "TM_RifleSpec", "TM_ShotgunSpec"];
    static readonly string[] StatNames = ["RangedWeapon_DamageMultiplier", "RangedWeapon_Cooldown", "AccuracyTouch", "AccuracyShort", "AccuracyMedium", "AccuracyLong"];
    static readonly string[] RowNames = ["Damage", "Cooldown", "Touch", "Short", "Medium", "Long", "Range", "Warmup", "Burst", "Interval"];
    static readonly float[] Baseline = [2, 3, .5f, .6f, .7f, .8f, 20, 2, 5, 10];

    static void Catalog(RuntimeFixture f)
    {
        using var definitions = new SavedDefinitions<ThingDef>();
        DefDatabase<ThingDef>.Clear();
        var pistol = Weapon("IntegrationPistol"); pistol.label = "Silver sidearm";
        var rifle = Weapon("IntegrationRifle"); rifle.label = "Amber carbine";
        var pack = (ModContentPack)RuntimeHelpers.GetUninitializedObject(typeof(ModContentPack));
        foreach (var (name, value) in new[] { ("nameInt", "Fixture Arsenal"), ("packageIdInt", "fixture.arsenal"), ("packageIdPlayerFacingInt", "fixture.arsenal") })
            Check.NotNull(typeof(ModContentPack).GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic), "mod metadata fixture field " + name).SetValue(pack, value);
        rifle.modContentPack = pack;
        var proxy = Weapon("TM_RifleSpec_Base999");
        var copy = Weapon("OrdinaryLookingCopy"); copy.comps = [new CompProperties_TechnoWeaponCopy()];
        var oldCopy = Weapon("TM_TechnoWeapon_Base7");
        var melee = Weapon("IntegrationSword");
        typeof(ThingDef).GetField("verbs", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(melee, new List<VerbProperties> { new() { verbClass = typeof(Verb_MeleeAttackDamage) } });
        var nonEquipment = Weapon("IntegrationTurret"); nonEquipment.equipmentType = EquipmentType.None;
        var nonPrimary = Weapon("IntegrationOffhand"); nonPrimary.equipmentType = (EquipmentType)255;
        var disposable = Weapon("IntegrationSingleShot"); disposable.destroyOnDrop = true;
        var subclassCopy = Weapon("IntegrationSubclassCopy"); subclassCopy.comps = [new CompProperties { compClass = typeof(CustomCopy) }];
        foreach (var def in new[] { pistol, rifle, proxy, copy, oldCopy, melee, nonEquipment, nonPrimary, disposable, subclassCopy }) DefDatabase<ThingDef>.Add(def);
        var entries = (IList)Call(Model("WeaponSpecializationCatalog"), "Entries")!;
        var actualDefinitions = entries.Cast<object>().Select(entry => Field<ThingDef>(entry, "Definition")).ToArray();
        Check.Equal(true, actualDefinitions.Contains(disposable), "legitimate disposable third-party weapon is not a temporary techno copy");
        Check.Equal(false, actualDefinitions.Contains(subclassCopy), "assignable techno copy component remains excluded");
        Check.Equal(false, actualDefinitions.Contains(nonPrimary), "only Primary equipment matches shared policy");
        Check.Equal(3, entries.Count, "only ordinary ranged equipment, never proxies or techno copies");
        object Filter(string? search, string? modId) => Call(Model("WeaponSpecializationCatalog"), "Filter", entries, search, modId)!;
        foreach (var search in new[] { "AMBER", "integrationrifle", "ARSENAL", "FIXTURE.ARSENAL" })
        {
            var found = (IList)Filter(search, null);
            Check.Equal(1, found.Count, "search matches label/def/mod/id ignoring case: " + search);
            Check.Same(rifle, Field<ThingDef>(found[0]!, "Definition"), "search preserves def identity");
        }
        Check.Equal(3, ((IList)Filter(null, "")).Count, "null search and empty mod allow all");
        Check.Equal(1, ((IList)Filter("", "fixture.arsenal")).Count, "mod filter narrows entries");
        Check.Equal(0, ((IList)Filter("Silver", "fixture.arsenal")).Count, "search and mod filter intersect");
        Check.Equal(0, ((IList)Filter("", "unknown.mod")).Count, "unknown mod gives no entries");
        Check.Equal(3, entries.Count, "filter does not mutate catalog");
        var nullComps = Weapon("IntegrationNullComps"); nullComps.comps = null;
        var sparse = Weapon("IntegrationSparseVerbs"); sparse.Verbs.Insert(0, null!); sparse.comps = [null!];
        DefDatabase<ThingDef>.Add(nullComps); DefDatabase<ThingDef>.Add(sparse);
        Check.Equal(5, ((IList)Call(Model("WeaponSpecializationCatalog"), "Entries")!).Count, "null comp lists and sparse entries are safe");
    }

    static void PreviewValues(RuntimeFixture f)
    {
        using var scope = new SettingsScope(); using var stats = new StatsScope(); using var hooks = new OverrideHooks();
        var def = Weapon("IntegrationForecast");
        var verb = def.Verbs[0]; var statBases = def.statBases; var statValues = statBases.Select(x => x.value).ToArray();
        float[][] expected = [
            [2.24f, 2.7f, .5f, .636f, .714f, .8f, 20.8f, 1.8f, 5, 9],
            [2.16f, 2.88f, .5f, .624f, .728f, .832f, 21.6f, 1.92f, 6, 9],
            [2.16f, 2.64f, .52f, .636f, .714f, .8f, 20.8f, 1.76f, 5, 9]
        ];
        for (int i = 0; i < Schools.Length; i++)
        {
            Set(def.defName, new[] { "Pistol", "Rifle", "Shotgun" }[i]);
            for (int repeat = 0; repeat < 3; repeat++)
            {
                var result = Preview(def, Schools[i], 4);
                Check.Equal(true, Field<bool>(result, "Applies"), "matching preview applies");
                Check.Equal(false, Field<bool>(result, "Unsupported"), "plain Verb_Shoot is verifiable");
                Check.Equal("RWOMI_WeaponReason_Eligible", Field<string>(result, "Reason"), "eligible reason");
                Check.Equal(15, Field<int>(result, "MaxRank"), "real school Power maximum");
                Rows(result, expected[i]);
                Check.Equal(i == 0, Field<bool>(result, "RoundedBurst"), "fractional pistol burst rounds to unchanged count");
                Check.Equal(false, Field<bool>(result, "RoundedInterval"), "interval actually changes at rank four");
            }
        }
        Check.Same(verb, def.Verbs[0], "source verb reference unchanged");
        Check.Same(statBases, def.statBases, "source stat list reference unchanged");
        Check.Equal(true, statValues.SequenceEqual(def.statBases.Select(x => x.value)), "stat bases not overwritten");
        Near(20, verb.range, "baseline range unchanged"); Near(2, verb.warmupTime, "baseline warmup unchanged");
        Check.Equal(5, verb.burstShotCount, "baseline burst unchanged"); Check.Equal(10, verb.ticksBetweenBurstShots, "baseline interval unchanged");
        var defaults = Weapon("DefaultStatsPistol"); defaults.statBases = [];
        foreach (var name in StatNames) ((StatDef)typeof(StatDefOf).GetField(name)!.GetValue(null)!).defaultBaseValue = 1.25f;
        var defaultPreview = Preview(defaults, "TM_PistolSpec", 0);
        foreach (var row in ((IEnumerable)Field<object>(defaultPreview, "Rows")).Cast<object>().Take(6)) Near(1.25f, Field<float>(row, "Before"), "missing statBases uses definition default, not a Thing");
    }

    static void PreviewInactive(RuntimeFixture f)
    {
        using var scope = new SettingsScope(); using var stats = new StatsScope(); using var hooks = new OverrideHooks();
        var def = Weapon("IntegrationPistol");
        foreach (var (school, rank, category, reason) in new[] {
            ("TM_PistolSpec", 0, "Pistol", "RankZero"), ("TM_RifleSpec", 4, "Pistol", "Mismatch"),
            ("TM_PistolSpec", 4, "Disabled", "Disabled"), ("unknown", 4, "Pistol", "None") })
        {
            Set(def.defName, category); var result = Preview(def, school, rank);
            Check.Equal(false, Field<bool>(result, "Applies"), "inactive forecast never applies: " + reason);
            Check.Equal("RWOMI_WeaponReason_" + reason, Field<string>(result, "Reason"), "specific inactivity reason");
            Rows(result, Baseline);
        }
        Set(def.defName, "Pistol");
        Check.Equal(0, Field<int>(Preview(def, "TM_PistolSpec", -4), "Rank"), "negative simulation rank clamps to zero");
        var capped = Preview(def, "TM_PistolSpec", 999);
        Check.Equal(15, Field<int>(capped, "Rank"), "simulation clamps to actual maximum");
        Near(2.9f, Field<float>(((IList)Field<object>(capped, "Rows"))[0]!, "After"), "rank cap controls actual formula");
        def.Verbs[0].burstShotCount = 1; def.Verbs[0].ticksBetweenBurstShots = 1;
        var rounded = Preview(def, "TM_PistolSpec", 1);
        Check.Equal(true, Field<bool>(rounded, "RoundedBurst"), "unchanged rounded burst explained");
        Check.Equal(true, Field<bool>(rounded, "RoundedInterval"), "unchanged rounded interval explained");
    }

    static void PreviewVerbs(RuntimeFixture f)
    {
        using var scope = new SettingsScope(); using var stats = new StatsScope(); using var hooks = new OverrideHooks();
        var def = Weapon("IntegrationRifle");
        def.Verbs.Insert(0, new VerbProperties { verbClass = typeof(Verb_MeleeAttackDamage) });
        def.Verbs.Add(new VerbProperties { verbClass = typeof(Verb_Shoot), range = 40, warmupTime = 4, burstShotCount = 1, ticksBetweenBurstShots = 1 });
        var second = Preview(def, "TM_RifleSpec", 4, 2);
        var range = ((IEnumerable)Field<object>(second, "Rows")).Cast<object>().Single(row => Field<string>(row, "Key") == "RWOMI_WeaponStat_Range");
        Near(40, Field<float>(range, "Before"), "original verb index selects second attack"); Near(43.2f, Field<float>(range, "After"), "selected verb uses shared formula");
        foreach (int index in new[] { -1, 0, 99 })
        {
            var result = Preview(def, "TM_RifleSpec", 4, index);
            Check.Equal(true, Field<bool>(result, "Unsupported"), "bad/melee verb selection warned, never silently picks another");
            Check.Equal(false, Field<bool>(result, "Applies"), "unusable verb does not fabricate forecast");
        }
        def.Verbs[1].verbClass = typeof(CustomShoot);
        var custom = Preview(def, "TM_RifleSpec", 4, 1);
        Check.Equal(true, Field<bool>(custom, "Unsupported"), "custom firing mechanics unverifiable");
        Check.Equal("RWOMI_WeaponReason_Unsupported", Field<string>(custom, "Reason"), "custom warning surfaced");
        Check.Equal(false, Field<bool>(custom, "Applies"), "custom mechanics never claimed exact");
        Rows(custom, Baseline);
    }

    static void PreviewStatLimits(RuntimeFixture f)
    {
        using var scope = new SettingsScope(); using var stats = new StatsScope(); using var hooks = new OverrideHooks();
        var def = Weapon("IntegrationPumpShotgun");
        var accuracy = StatDefOf.AccuracyShort; accuracy.minValue = .01f; accuracy.maxValue = 1;
        def.statBases.Single(modifier => modifier.stat == accuracy).value = .87f;
        var result = Preview(def, "TM_ShotgunSpec", 15);
        var row = ((IEnumerable)Field<object>(result, "Rows")).Cast<object>().Single(value => Field<string>(value, "Key") == "RWOMI_WeaponStat_Short");
        Near(.87f, Field<float>(row, "Before"), "shotgun definition short accuracy baseline");
        Near(1, Field<float>(row, "After"), "native accuracy maximum caps shotgun rank fifteen");
        Near(.13f, Field<float>(row, "After") - Field<float>(row, "Before"), "capped short accuracy delta is thirteen percent");
        Near(.87f, def.statBases.Single(modifier => modifier.stat == accuracy).value, "stat limit forecast leaves raw baseline untouched");

        // Cooldown reduces raw 3 to 1.65. Capping the raw baseline to 2 first
        // would wrongly predict 1.1, so before/after must be finalized separately.
        var cooldown = StatDefOf.RangedWeapon_Cooldown; cooldown.minValue = 1; cooldown.maxValue = 2;
        row = ((IEnumerable)Field<object>(Preview(def, "TM_ShotgunSpec", 15), "Rows")).Cast<object>()
            .Single(value => Field<string>(value, "Key") == "RWOMI_WeaponStat_Cooldown");
        Near(2, Field<float>(row, "Before"), "baseline respects native maximum");
        Near(1.65f, Field<float>(row, "After"), "raw baseline is multiplied before final limits");
        cooldown.minValue = 1.8f;
        row = ((IEnumerable)Field<object>(Preview(def, "TM_ShotgunSpec", 15), "Rows")).Cast<object>()
            .Single(value => Field<string>(value, "Key") == "RWOMI_WeaponStat_Cooldown");
        Near(1.8f, Field<float>(row, "After"), "enhanced value respects native minimum");
        Set(def.defName, "Disabled");
        row = ((IEnumerable)Field<object>(Preview(def, "TM_ShotgunSpec", 15), "Rows")).Cast<object>()
            .Single(value => Field<string>(value, "Key") == "RWOMI_WeaponStat_Cooldown");
        Near(2, Field<float>(row, "Before"), "disabled baseline remains capped");
        Near(2, Field<float>(row, "After"), "disabled forecast remains unchanged after limits");
    }

    static void PreviewSparse(RuntimeFixture f)
    {
        using var scope = new SettingsScope(); using var stats = new StatsScope(); using var hooks = new OverrideHooks();
        var def = Weapon("IntegrationSparseRifle"); def.Verbs.Insert(0, null!); def.comps = [null!];
        var result = Preview(def, "TM_RifleSpec", 4, 1);
        Check.Equal(true, Field<bool>(result, "Applies"), "usable original-index ranged entry survives sparse definition");
        Check.Equal(false, Field<bool>(result, "Unsupported"), "unselected null entry does not invalidate native selected verb");
        result = Preview(def, "TM_RifleSpec", 4, 0);
        Check.Equal(true, Field<bool>(result, "Unsupported"), "selected null entry is warned without throwing");
        Check.Equal(false, Field<bool>(result, "Applies"), "selected null entry never fabricates forecast");
        def.Verbs.Clear(); def.Verbs.Add(null!);
        result = Preview(def, "TM_RifleSpec", 4, 0);
        Check.Equal(false, Field<bool>(result, "Applies"), "all-null definition returns safely without a forecast");
    }

    static void IndependentWindow(RuntimeFixture f)
    {
        Check.Equal(false, (bool)Call(Model("GizmoFinderAdapter"), "Available")!, "fixture has no Gizmo Finder");
        var window = (Window)Activator.CreateInstance(Model("Window_WeaponSpecialization"))!;
        Check.NotNull(window, "weapon window constructs without Finder or weapon mods");
    }

    static void Localization(RuntimeFixture f)
    {
        var root = Path.Combine(f.Repository, "TorannMagic.Integrations", "v1.7", "Languages");
        var en = Keys("English"); var ru = Keys("Russian");
        var required = RowNames.Select(x => "RWOMI_WeaponStat_" + x).Concat(new[] { "None", "Disabled", "Mismatch", "RankZero", "Unsupported", "Eligible" }.Select(x => "RWOMI_WeaponReason_" + x));
        Check.Equal(true, required.All(en.ContainsKey), "all forecast keys supplied in loaded English root");
        Check.Equal(true, en.Keys.Order().SequenceEqual(ru.Keys.Order()), "loaded RU includes every new weapon UI/model key");
        foreach (var language in Directory.GetDirectories(root).Select(Path.GetFileName).Where(x => x != "English"))
        {
            var translated = Keys(language!);
            Check.Equal(true, en.Keys.Order().SequenceEqual(translated.Keys.Order()), "bundled language has complete weapon-key parity: " + language);
            Check.Equal(true, translated.Values.All(x => !string.IsNullOrWhiteSpace(x)), "translations are nonempty: " + language);
        }
        Dictionary<string, string> Keys(string language) => Directory.GetFiles(Path.Combine(root, language, "Keyed"), "*.xml", SearchOption.AllDirectories)
            .SelectMany(path => XDocument.Load(path).Root!.Elements()).Where(x => x.Name.LocalName.StartsWith("RWOMI_Weapon", StringComparison.Ordinal))
            .ToDictionary(x => x.Name.LocalName, x => x.Value);
    }

    static void Rows(object preview, float[] expected)
    {
        var rows = ((IEnumerable)Field<object>(preview, "Rows")).Cast<object>().ToArray();
        Check.Equal(10, rows.Length, "all definition-only forecast rows, no fabricated DPS");
        for (int i = 0; i < rows.Length; i++)
        {
            Check.Equal("RWOMI_WeaponStat_" + RowNames[i], Field<string>(rows[i], "Key"), "stable row key");
            Near(Baseline[i], Field<float>(rows[i], "Before"), "literal baseline " + RowNames[i]);
            Near(expected[i], Field<float>(rows[i], "After"), "literal forecast " + RowNames[i]);
            Check.Equal(i >= 8, Field<bool>(rows[i], "Integer"), "only firing counts are integer");
        }
    }

    static ThingDef Weapon(string name)
    {
        var def = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
        def.defName = name; def.label = name; def.category = ThingCategory.Item; def.equipmentType = EquipmentType.Primary;
        def.thingClass = typeof(ThingWithComps); def.comps = [];
        typeof(ThingDef).GetField("verbs", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(def,
            new List<VerbProperties> { new() { verbClass = typeof(Verb_Shoot), range = 20, warmupTime = 2, burstShotCount = 5, ticksBetweenBurstShots = 10 } });
        def.statBases = StatNames.Select((name, i) => new StatModifier { stat = (StatDef)typeof(StatDefOf).GetField(name)!.GetValue(null)!, value = Baseline[i] }).ToList();
        return def;
    }

    sealed class StatsScope : IDisposable
    {
        readonly Dictionary<FieldInfo, object?> old = new();
        public StatsScope()
        {
            foreach (string name in StatNames)
            {
                var field = typeof(StatDefOf).GetField(name)!; old[field] = field.GetValue(null);
                var stat = (StatDef)RuntimeHelpers.GetUninitializedObject(typeof(StatDef));
                stat.defName = name; stat.defaultBaseValue = 1; stat.minValue = -9999999; stat.maxValue = 9999999;
                field.SetValue(null, stat);
            }
        }
        public void Dispose() { foreach (var pair in old) pair.Key.SetValue(null, pair.Value); }
    }
    sealed class SettingsScope : IDisposable
    {
        readonly FieldInfo field = Model("IntegrationSettings").GetField("Current")!;
        readonly object? old;
        public object Current { get => this.field.GetValue(null)!; set => this.field.SetValue(null, value); }
        public SettingsScope() { old = field.GetValue(null); Current = Activator.CreateInstance(Model("IntegrationSettings"))!; }
        public void Dispose() => field.SetValue(null, old);
    }
    sealed class OverrideHooks : IDisposable
    {
        readonly Type harmonyType = Assembly.Load("0Harmony").GetType("HarmonyLib.Harmony")!;
        readonly object harmony;
        readonly string id = "rwom.tests.weapon-settings." + Guid.NewGuid();
        public OverrideHooks()
        {
            harmony = Activator.CreateInstance(harmonyType, id)!;
            var patch = Model("WeaponSpecializationOverridePatch");
            var processor = harmonyType.GetMethod("CreateClassProcessor")!.Invoke(harmony, [patch])!;
            processor.GetType().GetMethod("Patch")!.Invoke(processor, null);
        }
        public void Dispose() => harmonyType.GetMethod("UnpatchAll")!.Invoke(harmony, [id]);
    }
    sealed class CustomShoot : Verb_Shoot { }
    sealed class CustomCopy : CompTechnoWeaponCopy { }
}
