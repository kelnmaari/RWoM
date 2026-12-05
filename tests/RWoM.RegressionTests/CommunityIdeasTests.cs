using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using TorannMagic;
using TorannMagic.ClassProgression;
using TorannMagic.ModOptions;
using Verse;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

internal static class CommunityIdeasTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("CommunityIdeas.CorpseChildClassedDonorOffersSinglePick", CorpseChildClassedDonorOffersSinglePick);
        yield return new("CommunityIdeas.CorpseChildClassicTraitHostileDonorFallback", CorpseChildClassicTraitHostileDonorFallback);
        yield return new("CommunityIdeas.AbilityBarHideLoadoutsCycleAndPersist", AbilityBarHideLoadoutsCycleAndPersist);
        yield return new("CommunityIdeas.ManaAllergyBlocksMagicLearningAndResurrection", ManaAllergyBlocksMagicLearningAndResurrection);
        yield return new("CommunityIdeas.HardModeHealingDiminishingReturnsAndToggle", HardModeHealingDiminishingReturnsAndToggle);
        yield return new("CommunityIdeas.ArcaneGrowthVatRunsOnRawMagicyteWithoutPowerGrid", ArcaneGrowthVatRunsOnRawMagicyteWithoutPowerGrid);
        yield return new("CommunityIdeas.IndoorInfrastructureAndTargetSelfWorkUnderThickRoof", IndoorInfrastructureAndTargetSelfWorkUnderThickRoof);
        yield return new("CommunityIdeas.RaiderBetaScalingFollowsColonyStageAndCombatPower", RaiderBetaScalingFollowsColonyStageAndCombatPower);
    }

    private static void CorpseChildClassedDonorOffersSinglePick(RuntimeFixture f)
    {
        var type = typeof(CompClassProgression).Assembly.GetType("TorannMagic.ClassProgression.CorpseChildRules", true)!;
        var calc = type.GetMethod("Calculate", BindingFlags.Static | BindingFlags.NonPublic)!;
        var low = ((int xp, int picks, double activeChance, double passiveChance))calc.Invoke(null, [true, true, 0, 0])!;
        Check.Equal(240, low.xp, "classed donor keeps 240 XP");
        Check.Equal(1, low.picks, "classed donor grants at most one active pick");
        Check.Equal(0.25d, low.activeChance, "base chance remains 25%");
        Check.Equal(0.125d, low.passiveChance, "passive chance remains half of active");
    }

    private static void CorpseChildClassicTraitHostileDonorFallback(RuntimeFixture f)
    {
        GrimoireProgressionTests.LoadBaseDefinitions(f);
        TorannMagicDefOf.TM_Firebolt.shouldInitialize = true;
        TorannMagicDefOf.TM_Firebolt.canCopy = true;
        var corpseChild = GrimoireProgressionTests.PawnWithComps(true, false);
        var ccComp = new CompClassProgression { parent = corpseChild.pawn };
        corpseChild.pawn.AllComps.Add(ccComp);
        ccComp.BeginNewProgression(Vocation.Mage);
        typeof(ClassProgressionState).GetMethod("ChooseCorpseChild", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(ccComp.State, [Vocation.Mage]);
        var ccPath = ccComp.State.Find("rwom.wanderer");

        // Classic-trait hostile donor with uninitialized MagicData (no learned flags set)
        var donor = GrimoireProgressionTests.PawnWithComps(true, false);
        donor.pawn.story.traits.allTraits.Add(new Trait(TorannMagicDefOf.InnerFire, 2));
        foreach (var p in donor.magic.MagicData.AllMagicPowersWithSkills) p.learned = false;

        var ccType = typeof(CompClassProgression).Assembly.GetType("TorannMagic.ClassProgression.CorpseChild", true)!;
        var candMethod = ccType.GetMethod("Candidates", BindingFlags.Static | BindingFlags.NonPublic)!;
        var candidates = ((IEnumerable<string>)candMethod.Invoke(null, [corpseChild.pawn, ccPath, donor.pawn, true, true])!).ToList();
        Check.Equal(true, candidates.Contains("M/TM_Firebolt"), "classic-trait hostile donor still offers its class spells to Corpse Child");
    }

    private static void IndoorInfrastructureAndTargetSelfWorkUnderThickRoof(RuntimeFixture f)
    {
        var policyType = typeof(TMAbilityDef).Assembly.GetType("TorannMagic.Compatibility.AbilityImpactRoofPolicy", true)!;
        var isIndoor = policyType.GetMethod("IsIndoorEffect", BindingFlags.Static | BindingFlags.NonPublic)!;

        foreach (var projType in new[] { typeof(Projectile_Heater), typeof(Projectile_Cooler), typeof(Projectile_PowerNode), typeof(Projectile_ChargeBattery) })
        {
            var proj = (AbilityUser.Projectile_AbilityBase)RuntimeHelpers.GetUninitializedObject(projType);
            Check.Equal(true, (bool)isIndoor.Invoke(null, [proj])!, projType.Name + " must work under overhead mountain roof");
        }

        var beltPouch = (TMAbilityDef)RuntimeHelpers.GetUninitializedObject(typeof(TMAbilityDef));
        beltPouch.defName = "TM_BeltPouch";
        beltPouch.MainVerb = new AbilityUser.VerbProperties_Ability { AbilityTargetCategory = AbilityUser.AbilityTargetCategory.TargetSelf };
        var defaultProj = (AbilityUser.Projectile_Ability)RuntimeHelpers.GetUninitializedObject(typeof(AbilityUser.Projectile_Ability));
        var def = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
        def.defName = "Projectile_Default";
        defaultProj.def = def;
        defaultProj.localAbilityDef = beltPouch;
        Check.Equal(true, (bool)isIndoor.Invoke(null, [defaultProj])!, "TargetSelf Projectile_Default (TM_BeltPouch) must work under overhead mountain roof");
    }

    private static void RaiderBetaScalingFollowsColonyStageAndCombatPower(RuntimeFixture f)
    {
        var scaleType = typeof(RaiderBetaScaling);
        var rollMethod = scaleType.GetMethod("RollTargetStage", BindingFlags.Static | BindingFlags.NonPublic)!;
        InitiationStage Roll(InitiationStage colony, float cp, float r) => (InitiationStage)rollMethod.Invoke(null, [colony, cp, r])!;

        // Foundation colony keeps all raiders at Foundation
        Check.Equal(InitiationStage.Foundation, Roll(InitiationStage.Foundation, 200f, 0.99f), "early colony keeps raiders at Foundation");
        // Adept colony rolls Foundation or Adept
        Check.Equal(InitiationStage.Foundation, Roll(InitiationStage.Adept, 75f, 0.2f), "adept colony low roll -> Foundation");
        Check.Equal(InitiationStage.Adept, Roll(InitiationStage.Adept, 75f, 0.8f), "adept colony high roll -> Adept");
        // Master colony rolls up to Master; weak combatPower caps at Adept; elite nudges up
        Check.Equal(InitiationStage.Master, Roll(InitiationStage.Master, 75f, 0.9f), "master colony high roll -> Master");
        Check.Equal(InitiationStage.Adept, Roll(InitiationStage.Master, 40f, 0.99f), "weak raider caps at Adept");
        Check.Equal(InitiationStage.Master, Roll(InitiationStage.Master, 150f, 0.5f), "elite raider nudges Adept -> Master");
        // Ascended colony can spawn Ascended raiders
        Check.Equal(InitiationStage.Ascended, Roll(InitiationStage.Ascended, 150f, 0.8f), "ascended colony elite -> Ascended");
    }

    private static void AbilityBarHideLoadoutsCycleAndPersist(RuntimeFixture f)
    {
        var profile = new AbilityBarProfile();
        Check.Equal(true, profile.IsEmpty, "fresh profile is empty");

        TMAbilityDef MakeDef(string name)
        {
            var d = (TMAbilityDef)RuntimeHelpers.GetUninitializedObject(typeof(TMAbilityDef));
            d.defName = name;
            return d;
        }
        var firebolt = MakeDef("TM_Firebolt");
        var fireboltII = MakeDef("TM_Firebolt_II");
        var heal = MakeDef("TM_Heal");

        Check.Equal(true, profile.ShouldShow(firebolt), "visible by default");
        profile.SetHidden(AbilityBarProfile.CanonicalKey(firebolt), true);
        Check.Equal(false, profile.ShouldShow(firebolt), "hidden base spell");
        Check.Equal(false, profile.ShouldShow(fireboltII), "upgraded tier inherits hidden state");
        Check.Equal(true, profile.ShouldShow(heal), "other spell remains visible");

        int combat = profile.CreateLoadout("Combat", [AbilityBarProfile.CanonicalKey(firebolt)]);
        int support = profile.CreateLoadout("Support", [AbilityBarProfile.CanonicalKey(heal)]);
        profile.SelectLoadout(combat);
        Check.Equal(true, profile.ShouldShow(fireboltII), "loadout whitelist shows upgraded tier even if hidden in All");
        Check.Equal(false, profile.ShouldShow(heal), "loadout hides non-member");

        profile.CycleLoadout();
        Check.Equal(support, profile.ActiveLoadoutIndex, "cycle advances to Support");
        Check.Equal(true, profile.ShouldShow(heal), "Support shows Heal");
        Check.Equal(false, profile.ShouldShow(firebolt), "Support hides Firebolt");

        string savePath = Path.Combine(f.WorkingDirectory, "ability-bar-profile.xml");
        try
        {
            Scribe.saver.InitSaving(savePath, "test");
            Scribe_Deep.Look(ref profile, "profile");
            Scribe.saver.FinalizeSaving();
        }
        finally { Scribe.ForceStop(); }

        AbilityBarProfile loaded = null!;
        try
        {
            Scribe.loader.InitLoading(savePath);
            Scribe_Deep.Look(ref loaded, "profile");
            Scribe.loader.FinalizeLoading();
        }
        finally { Scribe.ForceStop(); }

        Check.NotNull(loaded, "profile loaded");
        Check.Equal(support, loaded.ActiveLoadoutIndex, "active loadout persisted");
        Check.Equal(true, loaded.IsHidden("TM_Firebolt"), "hidden ability persisted");
        Check.Equal(2, loaded.Loadouts.Count, "both loadouts persisted");

        loaded.DeleteLoadout(support);
        Check.Equal(-1, loaded.ActiveLoadoutIndex, "deleting active loadout falls back to All");
    }

    private static void ManaAllergyBlocksMagicLearningAndResurrection(RuntimeFixture f)
    {
        LoadBaseDefinitions(f);
        var (pawn, _, _) = PawnWithComps(false, false);
        var allergyDef = new TraitDef { defName = ManaAllergy.TraitDefName, degreeDatas = [new TraitDegreeData { degree = 0, label = "mana allergy" }] };
        var allergyTrait = new Trait(allergyDef, 0, false);

        Check.Equal(false, ManaAllergy.HasManaAllergy(pawn), "normal pawn has no mana allergy");
        var canBestow = typeof(ClassEnrollment).GetMethod("CanBestow", BindingFlags.Static | BindingFlags.NonPublic)!;
        Check.Equal(true, (bool)canBestow.Invoke(null, [pawn, true])!, "normal pawn can receive magic bestowal");

        pawn.story.traits.allTraits.Add(allergyTrait);
        Check.Equal(true, ManaAllergy.HasManaAllergy(pawn), "trait detected");
        Check.Equal(false, (bool)canBestow.Invoke(null, [pawn, true])!, "mana allergy blocks magic bestowal");
        Check.Equal(true, (bool)canBestow.Invoke(null, [pawn, false])!, "mana allergy still allows martial bestowal");

        var use = new CompUseEffect_LearnMagic();
        Check.Equal(false, use.CanBeUsedBy(pawn).Accepted, "mana allergy blocks magic class book");
    }

    private static Pawn? healTestPawn;
    private static bool SkipHealCache(Pawn ___pawn) => ___pawn != healTestPawn;

    private static void HardModeHealingDiminishingReturnsAndToggle(RuntimeFixture f)
    {
        var priorSettings = Settings.Instance;
        var priorGame = Current.Game;
        if (Current.Game == null)
        {
            Current.Game = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
        }
        if (Current.Game.uniqueIDsManager == null)
        {
            Current.Game.uniqueIDsManager = new UniqueIDsManager();
        }
        if (Current.Game.tickManager == null)
        {
            Current.Game.tickManager = new TickManager();
        }
        var fatigueDef = DefDatabase<HediffDef>.GetNamedSilentFail(HardModeHealing.FatigueHediffDefName);
        if (fatigueDef == null)
        {
            fatigueDef = new HediffDef
            {
                defName = HardModeHealing.FatigueHediffDefName,
                hediffClass = typeof(Hediff),
                initialSeverity = 0.25f,
                maxSeverity = 1.0f
            };
            DefDatabase<HediffDef>.Add(fatigueDef);
        }

        var race = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
        race.race = new RaceProperties();
        var pawn = new Pawn { def = race };
        pawn.health = new Pawn_HealthTracker(pawn);

        var assembly = Assembly.Load("0Harmony");
        var harmonyType = assembly.GetType("HarmonyLib.Harmony")!;
        var harmonyId = "rwom.regression.hardmode-heal." + Guid.NewGuid();
        var harmony = Activator.CreateInstance(harmonyType, harmonyId)!;
        var prefix = Activator.CreateInstance(assembly.GetType("HarmonyLib.HarmonyMethod")!,
            typeof(CommunityIdeasTests).GetMethod(nameof(SkipHealCache), BindingFlags.NonPublic | BindingFlags.Static)!)!;
        var patch = harmonyType.GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5);
        healTestPawn = pawn;

        try
        {
            patch.Invoke(harmony, [typeof(HediffSet).GetMethod("DirtyCache"), prefix, null, null, null]);
            patch.Invoke(harmony, [typeof(Pawn_HealthTracker).GetMethod("CheckForStateChange"), prefix, null, null, null]);

            Settings.Instance = new Settings { hardModeHealing = false };
            Check.Equal(20f, HardModeHealing.AdjustHealAmount(pawn, 20f, 0.25f), "disabled hard mode keeps 100% heal");
            Check.Equal(false, pawn.health.hediffSet.HasHediff(fatigueDef), "disabled hard mode adds no fatigue");

            Settings.Instance.hardModeHealing = true;
            float first = HardModeHealing.AdjustHealAmount(pawn, 20f, 0.25f);
            Check.Equal(true, Math.Abs(first - 9f) < 0.01f, "first hard mode heal is 45% (9 of 20)");
            Check.Equal(true, pawn.health.hediffSet.HasHediff(fatigueDef), "first heal applies fatigue hediff");

            float second = HardModeHealing.AdjustHealAmount(pawn, 20f, 0.50f);
            Check.Equal(true, second < first, "second heal diminishes due to fatigue");

            float third = HardModeHealing.AdjustHealAmount(pawn, 20f, 0.50f);
            Check.Equal(true, third < second, "third heal diminishes further");

            float saturated = HardModeHealing.AdjustHealAmount(pawn, 20f, 0.25f);
            Check.Equal(true, Math.Abs(saturated - 2f) < 0.05f, "saturated fatigue clamps at 10% floor (2 of 20)");

            string savePath = Path.Combine(f.WorkingDirectory, "hardmode-heal-settings.xml");
            var saving = Settings.Instance;
            try
            {
                Scribe.saver.InitSaving(savePath, "test");
                Scribe_Deep.Look(ref saving, "settings");
                Scribe.saver.FinalizeSaving();
            }
            finally { Scribe.ForceStop(); }

            Settings loaded = null!;
            try
            {
                Scribe.loader.InitLoading(savePath);
                Scribe_Deep.Look(ref loaded, "settings");
                Scribe.loader.FinalizeLoading();
            }
            finally { Scribe.ForceStop(); }

            Check.Equal(true, loaded.hardModeHealing, "hardModeHealing setting persists");
        }
        finally
        {
            healTestPawn = null;
            harmonyType.GetMethod("UnpatchAll")!.Invoke(harmony, [harmonyId]);
            Settings.Instance = priorSettings;
            Current.Game = priorGame;
        }
    }

    private static bool SkipSolidColorMaterial(ref UnityEngine.Material? __result) { __result = null; return false; }
    private static bool SkipTextureGet(ref UnityEngine.Texture2D? __result) { __result = null; return false; }
    private static Thing? arcaneVatTestTarget;
    private static bool SkipVatOverlays(CompPowerTrader __instance) => __instance?.parent != arcaneVatTestTarget;

    private static void ArcaneGrowthVatRunsOnRawMagicyteWithoutPowerGrid(RuntimeFixture f)
    {
        var assembly = Assembly.Load("0Harmony");
        var harmonyType = assembly.GetType("HarmonyLib.Harmony")!;
        var harmonyId = "rwom.regression.arcane-vat." + Guid.NewGuid();
        var harmony = Activator.CreateInstance(harmonyType, harmonyId)!;
        var matPrefix = Activator.CreateInstance(assembly.GetType("HarmonyLib.HarmonyMethod")!,
            typeof(CommunityIdeasTests).GetMethod(nameof(SkipSolidColorMaterial), BindingFlags.NonPublic | BindingFlags.Static)!)!;
        var texPrefix = Activator.CreateInstance(assembly.GetType("HarmonyLib.HarmonyMethod")!,
            typeof(CommunityIdeasTests).GetMethod(nameof(SkipTextureGet), BindingFlags.NonPublic | BindingFlags.Static)!)!;
        var overlayPrefix = Activator.CreateInstance(assembly.GetType("HarmonyLib.HarmonyMethod")!,
            typeof(CommunityIdeasTests).GetMethod(nameof(SkipVatOverlays), BindingFlags.NonPublic | BindingFlags.Static)!)!;
        var patch = harmonyType.GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5);
        try
        {
            patch.Invoke(harmony, [typeof(SolidColorMaterials).GetMethod("SimpleSolidColorMaterial", [typeof(UnityEngine.Color), typeof(bool)]), matPrefix, null, null, null]);
            patch.Invoke(harmony, [typeof(ContentFinder<UnityEngine.Texture2D>).GetMethod("Get", [typeof(string), typeof(bool)]), texPrefix, null, null, null]);
            patch.Invoke(harmony, [typeof(CompPowerTrader).GetMethod("UpdateOverlays", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic), overlayPrefix, null, null, null]);

            var vatDef = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
            vatDef.defName = "TM_ArcaneGrowthVat";
            vatDef.thingClass = typeof(Building_ArcaneGrowthVat);
            vatDef.comps =
            [
                new CompProperties_MagicyteGrowthPower { transmitsPower = false },
                new CompProperties_Refuelable { fuelCapacity = 60f, fuelConsumptionRate = 4f, consumeFuelOnlyWhenUsed = true },
                new CompProperties_Flickable()
            ];

            var vat = (Building_ArcaneGrowthVat)RuntimeHelpers.GetUninitializedObject(typeof(Building_ArcaneGrowthVat));
            vat.def = vatDef;
            arcaneVatTestTarget = vat;
            var power = new CompMagicyteGrowthPower { parent = vat, props = vatDef.comps[0] };
            var fuel = new CompRefuelable { parent = vat, props = vatDef.comps[1] };
            var flick = new CompFlickable { parent = vat, props = vatDef.comps[2] };
            Set(flick, "switchOnInt", true);
            Set(flick, "wantSwitchOn", true);
            Set(vat, "comps", new List<ThingComp> { power, fuel, flick });

            power.SyncPowerState();
            Check.Equal(false, power.PowerOn, "unfueled arcane growth vat is off");
            Check.Equal(true, power.PowerNet == null, "no power grid required");

            Set(fuel, "fuel", 10f);
            power.SyncPowerState();
            Check.Equal(true, power.PowerOn, "refueled arcane growth vat powers on without electricity");
            Check.Equal(0f, power.PowerOutput, "no electricity drawn or generated");
            Check.Equal(true, power.CompInspectStringExtra() == null, "suppresses vanilla power-not-connected inspect text");
            Check.Equal(0, power.CompGetGizmosExtra().Count(), "suppresses vanilla reconnect power gizmo");

            Set(flick, "switchOnInt", false);
            power.ReceiveCompSignal("FlickedOff");
            Check.Equal(false, power.PowerOn, "flicking off disables power");

            Set(flick, "switchOnInt", true);
            Set(fuel, "fuel", 0f);
            power.ReceiveCompSignal("RanOutOfFuel");
            Check.Equal(false, power.PowerOn, "empty magicyte turns power off");
        }
        finally
        {
            arcaneVatTestTarget = null;
            harmonyType.GetMethod("UnpatchAll")!.Invoke(harmony, [harmonyId]);
        }
    }
}
