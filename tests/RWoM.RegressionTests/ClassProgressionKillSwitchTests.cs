using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using TorannMagic.ClassProgression;
using Verse;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

// Contract for the "new progression (beta)" kill switch: with
// ClassProgressionFeature.Enabled = false the mod must behave like the classic
// system. Program.Main enables the flag for the whole suite, so every case here
// disables it locally and restores it via a finally block.
internal static class ClassProgressionKillSwitchTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("KillSwitch.BootstrapReadsControllerSettingsBeforeItsConstructor", BootstrapSettings);
        yield return new("KillSwitch.StartupChoiceHandlesWriteFailureWithoutSoftLock", StartupChoiceFailureHandling);
        yield return new("KillSwitch.ControllerPostWriteHooksAreIsolated", PostWriteHooksIsolated);
        yield return new("KillSwitch.DisabledSaveRetainsProgression", EnsureCompSkips);
        yield return new("KillSwitch.IdentityFallsBackToClassicTraits", IdentityFallback);
        yield return new("KillSwitch.AuraChainAppliesClassicSeverity", AuraSeverity);
        yield return new("KillSwitch.GravitySlowStillApplied", GravitySlow);
        yield return new("KillSwitch.WeatherTransitionStillNative", WeatherNative);
        yield return new("KillSwitch.SpellAccessClassicDefaults", SpellAccessDefaults);
    }

    private static void BootstrapSettings(RuntimeFixture f)
    {
        // Match the two Mod instances and the real filename discriminator RimWorld uses.
        var path=typeof(GenFilePaths).GetField("saveDataPath",BindingFlags.Static|BindingFlags.NonPublic)!;
        var previous=path.GetValue(null);var original=TorannMagic.ModOptions.Settings.Instance;var enabled=ClassProgressionFeature.Enabled;
        try
        {
            var profile=Path.Combine(f.WorkingDirectory,"profile");
            Directory.CreateDirectory(Path.Combine(profile,"Config"));path.SetValue(null,profile);
            var pack=(ModContentPack)RuntimeHelpers.GetUninitializedObject(typeof(ModContentPack));
            Set(pack,"rootDirInt",new DirectoryInfo(Path.Combine(f.WorkingDirectory,"SampleRWoM")));
            var bootstrap=(TorannMagicMod)RuntimeHelpers.GetUninitializedObject(typeof(TorannMagicMod));
            Set(bootstrap,"intContent",pack);
            var file = Path.Combine(profile, "Config", "Mod_SampleRWoM_Controller.xml");
            void ReadSettings()
            {
                TorannMagic.ModOptions.Settings.Instance = null;
                ClassProgressionFeature.SnapshotFromSettings(bootstrap);
            }
            ReadSettings();
            Check.Equal(true, ClassProgressionFeature.Enabled, "first launch enables beta before other mods patch");
            var pending = typeof(TorannMagic.ModOptions.Settings).GetField("progressionStartupChoicePending",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
            bool PromptPending() => (bool)pending.GetValue(TorannMagic.ModOptions.Settings.Instance)!;
            Check.Equal(true, PromptPending(), "first launch has a pending main menu choice");

            foreach (var (savedFields, expectedBeta, expectedPrompt) in new[]
            {
                ("", false, false),
                ("<newProgressionBeta>False</newProgressionBeta>", false, false),
                ("<newProgressionBeta>True</newProgressionBeta>", true, false),
                ("<newProgressionBeta>True</newProgressionBeta><progressionStartupChoicePending>True</progressionStartupChoicePending>", true, true)
            })
            {
                File.WriteAllText(file, "<SettingsBlock><ModSettings Class=\"TorannMagic.ModOptions.Settings\"><xpMultiplier>1.25</xpMultiplier>"
                    + savedFields + "</ModSettings></SettingsBlock>");
                ReadSettings();
                Check.Equal(expectedBeta,ClassProgressionFeature.Enabled,"early bootstrap preserves the saved beta state");
                Check.Equal(expectedPrompt, PromptPending(), "only a new profile with an unfinished choice receives the prompt");
                Check.Equal(1.25f, TorannMagic.ModOptions.Settings.Instance.xpMultiplier, "other saved settings are retained");
            }
            TorannMagic.ModOptions.Settings.Instance.newProgressionBeta=false;
            ClassProgressionFeature.SnapshotFromSettings(bootstrap);
            Check.Equal(false,ClassProgressionFeature.Enabled,"constructed settings owner takes precedence");
        }
        finally {path.SetValue(null,previous);TorannMagic.ModOptions.Settings.Instance=original;ClassProgressionFeature.Enabled=enabled;}
    }

    private static void StartupChoiceFailureHandling(RuntimeFixture f)
    {
        var pathField = typeof(GenFilePaths).GetField("saveDataPath", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previousPath = pathField.GetValue(null);
        var originalSettings = TorannMagic.ModOptions.Settings.Instance;
        var choiceType = typeof(TorannMagic.ModOptions.Controller).Assembly.GetType("TorannMagic.ModOptions.ClassProgressionStartupChoice", throwOnError: true)!;
        var trySave = choiceType.GetMethod("TrySaveChoice", BindingFlags.Static | BindingFlags.NonPublic)!;
        var resetState = choiceType.GetMethod("ResetSessionStateForTests", BindingFlags.Static | BindingFlags.NonPublic)!;
        var dismissedProp = choiceType.GetProperty("DismissedForSession", BindingFlags.Static | BindingFlags.NonPublic)!;
        var pendingField = typeof(TorannMagic.ModOptions.Settings).GetField("progressionStartupChoicePending", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;

        bool Dismissed() => (bool)dismissedProp.GetValue(null)!;
        bool Pending(TorannMagic.ModOptions.Settings s) => (bool)pendingField.GetValue(s)!;

        try
        {
            var profile = Path.Combine(f.WorkingDirectory, "startup-choice-profile");
            Directory.CreateDirectory(Path.Combine(profile, "Config"));
            pathField.SetValue(null, profile);

            // 1. Disable + genuine write failure => restore flags, no restart loop, dismiss for session, show reason + folder.
            resetState.Invoke(null, null);
            var settings = new TorannMagic.ModOptions.Settings { newProgressionBeta = true };
            pendingField.SetValue(settings, true);
            int restarts = 0;
            string? message = null;
            bool ok = (bool)trySave.Invoke(null, new object?[]
            {
                settings,
                false,
                (Action)(() => throw new UnauthorizedAccessException("Access denied")),
                (Action)(() => restarts++),
                (Action<string>)(msg => message = msg)
            })!;
            Check.Equal(false, ok, "write failure reports false");
            Check.Equal(true, settings.newProgressionBeta, "disable write failure keeps beta enabled for current session");
            Check.Equal(true, Pending(settings), "write failure leaves choice pending on disk");
            Check.Equal(0, restarts, "write failure must not restart into a loop");
            Check.Equal(true, Dismissed(), "write failure dismisses prompt for current session to avoid soft-lock");
            Check.Equal(true, message != null && message.Contains("UnauthorizedAccessException", StringComparison.Ordinal),
                "failure dialog includes exception type");
            Check.Equal(true, message != null && message.Contains("Access denied", StringComparison.Ordinal),
                "failure dialog includes exception message");
            Check.Equal(true, message != null && message.Contains(Path.Combine(profile, "Config"), StringComparison.OrdinalIgnoreCase),
                "failure dialog includes config folder path");

            // 2. Keep + write failure => same non-blocking behavior.
            resetState.Invoke(null, null);
            settings = new TorannMagic.ModOptions.Settings { newProgressionBeta = true };
            pendingField.SetValue(settings, true);
            restarts = 0;
            message = null;
            ok = (bool)trySave.Invoke(null, new object?[]
            {
                settings,
                true,
                (Action)(() => throw new IOException("Read-only file")),
                (Action)(() => restarts++),
                (Action<string>)(msg => message = msg)
            })!;
            Check.Equal(false, ok, "keep write failure reports false");
            Check.Equal(true, settings.newProgressionBeta, "keep write failure preserves beta enabled");
            Check.Equal(true, Pending(settings), "keep write failure leaves choice pending");
            Check.Equal(0, restarts, "keep never restarts");
            Check.Equal(true, Dismissed(), "keep write failure dismisses prompt for session");
            Check.Equal(true, message != null && message.Contains("IOException", StringComparison.Ordinal),
                "keep failure dialog includes IOException");

            // 3. Disable + write success => persists false, clears pending, triggers restart once.
            resetState.Invoke(null, null);
            settings = new TorannMagic.ModOptions.Settings { newProgressionBeta = true };
            pendingField.SetValue(settings, true);
            restarts = 0;
            message = null;
            bool wrote = false;
            ok = (bool)trySave.Invoke(null, new object?[]
            {
                settings,
                false,
                (Action)(() => wrote = true),
                (Action)(() => restarts++),
                (Action<string>)(msg => message = msg)
            })!;
            Check.Equal(true, ok, "successful disable returns true");
            Check.Equal(true, wrote, "successful disable calls write");
            Check.Equal(false, settings.newProgressionBeta, "successful disable sets beta false");
            Check.Equal(false, Pending(settings), "successful disable clears pending");
            Check.Equal(1, restarts, "successful disable restarts once");
            Check.Equal(true, Dismissed(), "successful disable marks session dismissed");
            Check.Equal(null, message, "successful disable shows no error dialog");
            RuntimeLog.AcceptExpectedProblems(2,
                msg => msg.StartsWith("RWoM could not save the progression startup choice:", StringComparison.Ordinal),
                "StartupChoiceFailureHandling");
        }
        finally
        {
            resetState.Invoke(null, null);
            pathField.SetValue(null, previousPath);
            TorannMagic.ModOptions.Settings.Instance = originalSettings;
        }

        // 4. All 9 localization files must parse cleanly and include TM_ProgressionStartupSaveFailedDetails with {0} and {1}.
        var langRoot = Path.Combine(f.Repository, "v1.7", "Languages");
        var files = Directory.GetFiles(langRoot, "TM_ProgressionStartupChoice.xml", SearchOption.AllDirectories);
        Check.Equal(9, files.Length, "all 9 TM_ProgressionStartupChoice.xml files present");
        foreach (var xmlFile in files)
        {
            var doc = System.Xml.Linq.XDocument.Load(xmlFile);
            var details = doc.Root?.Element("TM_ProgressionStartupSaveFailedDetails")?.Value;
            Check.Equal(true, !string.IsNullOrWhiteSpace(details) && details.Contains("{0}") && details.Contains("{1}"),
                $"valid TM_ProgressionStartupSaveFailedDetails in {xmlFile}");
        }
    }

    private static void PostWriteHooksIsolated(RuntimeFixture f)
    {
        var controllerType = typeof(TorannMagic.ModOptions.Controller);
        var apply = controllerType.GetMethod("ApplyPostWriteHooks", BindingFlags.Static | BindingFlags.NonPublic, null,
            new[] { typeof(Action), typeof(Action), typeof(Action), typeof(Action), typeof(Action) }, null)!;
        var observerField = controllerType.GetField("PostWriteHookErrorObserver", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previousObserver = observerField.GetValue(null);
        var originalSettings = TorannMagic.ModOptions.Settings.Instance;
        var previousEnabled = ClassProgressionFeature.Enabled;

        try
        {
            var errors = new List<string>();
            observerField.SetValue(null, (Action<string, Exception>)((name, _) => errors.Add(name)));
            var settings = new TorannMagic.ModOptions.Settings { newProgressionBeta = true };
            TorannMagic.ModOptions.Settings.Instance = settings;
            ClassProgressionFeature.Enabled = false;

            var executed = new List<string>();
            apply.Invoke(null, new object[]
            {
                (Action)(() => { executed.Add("colonist"); throw new InvalidOperationException("colonist boom"); }),
                (Action)(() => { executed.Add("aether"); throw new InvalidOperationException("aether boom"); }),
                (Action)(() => { executed.Add("patches"); throw new InvalidOperationException("patches boom"); }),
                (Action)(() => { executed.Add("tomes"); throw new InvalidOperationException("tomes boom"); }),
                (Action)(() => { executed.Add("reconcile"); throw new InvalidOperationException("reconcile boom"); })
            });

            Check.Equal(true, ClassProgressionFeature.Enabled, "beta flag updated even when earlier post-write hooks fail");
            Check.Equal(5, executed.Count, "all 5 post-write hooks still execute after earlier failures");
            Check.Equal(5, errors.Count, "all 5 post-write hook errors were caught and observed without throwing");
            RuntimeLog.AcceptExpectedProblems(5,
                msg => msg.StartsWith("[RWoM] Post-write settings hook '", StringComparison.Ordinal),
                "PostWriteHooksIsolated");
        }
        finally
        {
            observerField.SetValue(null, previousObserver);
            TorannMagic.ModOptions.Settings.Instance = originalSettings;
            ClassProgressionFeature.Enabled = previousEnabled;
        }
    }

    private sealed class Flag : IDisposable
    {
        public Flag() => ClassProgressionFeature.Enabled = false;
        public void Dispose() => ClassProgressionFeature.Enabled = true;
    }

    // Minimal game shell (same pattern as IceTrialTests.Fixture) so HealthUtility
    // and the weather manager can run headless.
    private sealed class GameEnv : IDisposable
    {
        readonly Game previous = Current.Game;
        public GameEnv()
        {
            Current.Game = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
            Set(Current.Game, "tickManager", new TickManager());
            Set(Current.Game, "uniqueIDsManager", new UniqueIDsManager());
            Set(Find.TickManager, "gameStartAbsTick", 1);
            Set(Current.Game, "battleLog", new BattleLog());
            var world = (RimWorld.Planet.World)RuntimeHelpers.GetUninitializedObject(typeof(RimWorld.Planet.World));
            world.factionManager = new FactionManager();
            Set(Current.Game, "worldInt", world);
            Set(Current.Game, "maps", new List<Map> { (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map)) });
        }
        public void Dispose() => Current.Game = previous;
    }

    private static ThingDef HumanDef()
    {
        var def = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
        def.defName = "KillSwitchHuman";
        def.category = ThingCategory.Pawn; def.thingClass = typeof(Pawn);
        def.race = new RaceProperties { intelligence = Intelligence.Humanlike };
        return def;
    }

    private static bool HasProgressionComp(ThingDef def)
        => def.comps?.Any(c => c?.compClass == typeof(CompClassProgression)) == true;

    private static void EnsureCompSkips(RuntimeFixture f)
    {
        LoadBaseDefinitions(f);
        // Positive control: with the suite default (enabled) the comp is injected.
        var enabledDef = HumanDef();
        ClassProgressionBootstrap.EnsureComp(enabledDef);
        Check.Equal(true, HasProgressionComp(enabledDef), "enabled feature injects the progression comp");

        using (new Flag())
        {
            var def = HumanDef();
            ClassProgressionBootstrap.EnsureComp(def);
            Check.Equal(true, HasProgressionComp(def), "disabled feature keeps the save carrier");
            Check.Equal(false, new CompClassProgression().BeginNewProgression(Vocation.Mage), "disabled enrollment");
        }
        var original = new Carrier();
        original.Comp.BeginNewProgression(Vocation.Mage);
        original.Comp.State.TryAddFoundation("rwom.fire", DisciplineDomain.Magic);
        original.Comp.State.TryChooseNoviceSpell("rwom.first");
        original.Comp.DelayNextTomeQuest(123);
        string path = System.IO.Path.Combine(f.WorkingDirectory, "beta.xml");
        void Save(Carrier value)
        {
            Scribe.saver.InitSaving(path, "regression");
            Scribe_Deep.Look(ref value, "carrier");
            Scribe.saver.FinalizeSaving();
        }
        Carrier Load()
        {
            Carrier value = null;
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref value, "carrier");
            Scribe.loader.FinalizeLoading();
            return value;
        }
        Save(original);
        using (new Flag())
        {
            var paused = Load();
            paused.Comp.CompTick();
            Save(paused);
        }
        var restored = Load();
        Check.Equal(InitiationStage.Foundation, restored.Comp.State.Find("rwom.fire").Stage, "discipline survives disabled resave");
        Check.Equal("rwom.first", restored.Comp.State.NoviceSpells.Single(), "novice choice survives disabled resave");
        Check.Equal(60123, restored.Comp.TomeQuestAvailableAtTick, "quest timer survives disabled resave");
    }

    public sealed class Carrier : IExposable
    {
        public CompClassProgression Comp = new();
        public void ExposeData() => Comp.PostExposeData();
    }

    private static void IdentityFallback(RuntimeFixture f)
    {
        LoadBaseDefinitions(f);
        var traitPawn = PawnWithComps(true, false).pawn;
        traitPawn.story.traits.allTraits.Add(new Trait(TorannMagicDefOf.Priest));

        // No progression state anywhere: the classic trait fallback applies either way.
        Check.Equal(true, ClassIdentity.IsPriest(traitPawn), "trait fallback works while enabled");
        using (new Flag())
        {
            Check.Equal(true, ClassIdentity.IsPriest(traitPawn), "trait fallback preserved while disabled");
        }

        // A pawn with ONLY progression state (no legacy trait) must resolve classic
        // (not a priest) while disabled, and as a priest again once enabled.
        var statePawn = PawnWithComps(true, false).pawn;
        var progression = new CompClassProgression { parent = statePawn };
        statePawn.AllComps.Add(progression);
        progression.BeginNewProgression(Vocation.Mage);
        progression.State.TryAddFoundation("rwom.priest", DisciplineDomain.Magic);
        Check.Equal(true, ClassIdentity.IsPriest(statePawn), "state counts while enabled");
        using (new Flag())
        {
            Check.Equal(false, ClassIdentity.IsPriest(statePawn), "disabled flag ignores progression state");
        }
        Check.Equal(true, ClassIdentity.IsPriest(statePawn), "state counts again once the flag is restored");
    }

    private static void AuraSeverity(RuntimeFixture f)
    {
        LoadBaseDefinitions(f);
        var previousAura = TorannMagicDefOf.TM_SoothingBreeze_AuraHD;
        var previousEffect = TorannMagicDefOf.SoothingBreeze;
        try
        {
            TorannMagicDefOf.TM_SoothingBreeze_AuraHD = new HediffDef { defName = "KillSwitchAura", hediffClass = typeof(Hediff) };
            TorannMagicDefOf.SoothingBreeze = new HediffDef { defName = "KillSwitchSoothing", hediffClass = typeof(Hediff), maxSeverity = 1 };
            using var env = new GameEnv();
            var caster = PawnWithComps(true, false).pawn;  // no progression comp: the trial path is null
            var target = PawnWithComps(false, false).pawn;
            // A detached source hediff: no aura tag exists, so the trial path is null
            // and only the classic mutation must run.
            var source = new Hediff { def = TorannMagicDefOf.TM_SoothingBreeze_AuraHD, pawn = caster };
            var effect = new Hediff { def = TorannMagicDefOf.SoothingBreeze, pawn = target };
            target.health.hediffSet.hediffs.Add(effect);
            Set(effect, "severityInt", 0f);
            using (new Flag())
            {
                // The chain head runs: the classic mutation inside IceTrials.ApplyAura
                // must still fire even though no trial can be recorded.
                PaladinTrials.ApplyAura(source, target, effect.def);
            }
            Check.Equal(1f, effect.Severity, "classic aura severity still applied while disabled");
        }
        finally
        {
            TorannMagicDefOf.TM_SoothingBreeze_AuraHD = previousAura;
            TorannMagicDefOf.SoothingBreeze = previousEffect;
        }
    }

    private static void GravitySlow(RuntimeFixture f)
    {
        LoadBaseDefinitions(f);
        var previousSlow = TorannMagicDefOf.TM_GravitySlowHD;
        try
        {
            TorannMagicDefOf.TM_GravitySlowHD = new HediffDef { defName = "KillSwitchGravity", hediffClass = typeof(Hediff), maxSeverity = 1 };
            using var env = new GameEnv();
            var victim = PawnWithComps(false, false).pawn;
            var slow = new Hediff { def = TorannMagicDefOf.TM_GravitySlowHD, pawn = victim };
            victim.health.hediffSet.hediffs.Add(slow);
            Set(slow, "severityInt", 0f);
            using (new Flag())
            {
                DemonTrials.AdjustSlow(null, victim, 0.4f);
            }
            Check.Equal(0.4f, slow.Severity, "classic gravity slow severity still applied while disabled");
        }
        finally { TorannMagicDefOf.TM_GravitySlowHD = previousSlow; }
    }

    private static void WeatherNative(RuntimeFixture f)
    {
        LoadBaseDefinitions(f);
        RuntimeLog.EnsureHeadlessDefOfInitialized(typeof(WeatherDefOf));
        var clear = new WeatherDef { defName = "KillSwitchClear" };
        var rain = new WeatherDef { defName = "KillSwitchRain" };
        using var env = new GameEnv();
        var caster = PawnWithComps(true, false).pawn;
        var map = Find.Maps[0];
        map.weatherManager = new WeatherManager(map) { curWeather = clear };
        using (new Flag())
        {
            IceTrials.TransitionWeather(caster, map, rain);
        }
        Check.Same(rain, map.weatherManager.curWeather, "native weather transition still runs while disabled");
    }

    private static void SpellAccessDefaults(RuntimeFixture f)
    {
        LoadBaseDefinitions(f);
        var (pawn, magic, _) = PawnWithComps(true, false);
        var power = magic.MagicData.AllMagicPowersWithSkills.First(p => !p.learned);
        power.learned = false;
        using (new Flag())
        {
            Check.Equal(true, ClassSpellAccess.CanLearn(pawn, power), "disabled flag keeps classic learnability");
            Check.Equal(false, ClassSpellAccess.RestoreLearned(magic), "disabled flag defers to the classic restore path");
        }
        Check.Equal(true, ClassSpellAccess.CanLearn(pawn, power), "learnability unchanged after restore");
    }
}
