using System.Reflection;
using System.Runtime.CompilerServices;
using AbilityUser;
using RimWorld;
using TorannMagic;
using TorannMagic.ClassProgression;
using TorannMagic.FleshDevelopment;
using TorannMagic.ModOptions;
using Verse;
using static RWoM.RegressionTests.GrimoireProgressionTests;

namespace RWoM.RegressionTests;

internal static class TrelloBugFixesTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("TrelloBugFixes.UndeadAutoEquipDefaultOffAndPersists", UndeadAutoEquipDefaultOffAndPersists);
        yield return new("TrelloBugFixes.RaiseUndeadPreservesProstheticsWithoutNullRemove", RaiseUndeadPreservesProstheticsWithoutNullRemove);
        yield return new("TrelloBugFixes.ModFactionTechLevelOverridesAndReset", ModFactionTechLevelOverridesAndReset);
        yield return new("TrelloBugFixes.SuperSoldierRifleMasterGrantsSuppressingFireAndMk203GLForChargeRifle", SuperSoldierRifleMasterGrantsSuppressingFireAndMk203GLForChargeRifle);
    }

    private static void UndeadAutoEquipDefaultOffAndPersists(RuntimeFixture f)
    {
        var fresh = new FleshProgress();
        Check.Equal(false, fresh.AutoEquip, "AutoEquip defaults to off");
        Check.Equal(true, fresh.AutoDevour, "AutoDevour remains on by default");

        fresh.AutoEquip = true;
        string path = Path.Combine(f.WorkingDirectory, "flesh-autoequip.xml");
        try
        {
            Scribe.saver.InitSaving(path, "test");
            Scribe_Deep.Look(ref fresh, "progress");
            Scribe.saver.FinalizeSaving();
        }
        finally { Scribe.ForceStop(); }

        FleshProgress loaded = null!;
        try
        {
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref loaded, "progress");
            Scribe.loader.FinalizeLoading();
        }
        finally { Scribe.ForceStop(); }

        Check.NotNull(loaded, "FleshProgress loaded");
        Check.Equal(true, loaded.AutoEquip, "AutoEquip=true persists across save/load");
    }

    private static Pawn? raiseTestPawn;
    private static bool SkipHeadlessHealthSideEffects(Pawn ___pawn) => ___pawn != raiseTestPawn;
    private static bool RefreshMissingPartsOnly(HediffSet __instance, Pawn ___pawn)
    {
        if (___pawn != raiseTestPawn) return true;
        typeof(HediffSet).GetMethod("CacheMissingPartsCommonAncestors", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(__instance, null);
        return false;
    }

    private static void RaiseUndeadPreservesProstheticsWithoutNullRemove(RuntimeFixture f)
    {
        var race = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
        race.race = new RaceProperties();
        var torso = new BodyPartRecord { def = new BodyPartDef { defName = "Torso" }, coverageAbsWithChildren = 1f };
        var arm = new BodyPartRecord { def = new BodyPartDef { defName = "Arm" }, parent = torso, coverageAbsWithChildren = 0.2f };
        var leg = new BodyPartRecord { def = new BodyPartDef { defName = "Leg" }, parent = torso, coverageAbsWithChildren = 0.25f };
        var foot = new BodyPartRecord { def = new BodyPartDef { defName = "Foot" }, parent = leg, coverageAbsWithChildren = 0.1f };
        torso.parts = [arm, leg];
        leg.parts = [foot];
        race.race.body = new BodyDef { defName = "RaiseTestBody", corePart = torso };
        race.race.body.ResolveReferences();

        var pawn = new Pawn { def = race };
        pawn.health = new Pawn_HealthTracker(pawn);

        var prosthetic = new Hediff_AddedPart { pawn = pawn, Part = leg, def = new HediffDef { defName = "BionicLeg", addedPartProps = new() } };
        var missingUnderProsthetic = new Hediff_MissingPart { pawn = pawn, Part = foot, def = new HediffDef { defName = "MissingBodyPart" } };
        var naturalMissingArm = new Hediff_MissingPart { pawn = pawn, Part = arm, def = new HediffDef { defName = "MissingBodyPart" } };
        var scar = new Hediff_Injury { pawn = pawn, Part = torso, def = new HediffDef { defName = "Cut" } };
        var permanent = new HediffComp_GetsPermanent { parent = scar, props = new HediffCompProperties_GetsPermanent() };
        scar.comps = [permanent];

        pawn.health.hediffSet.hediffs.AddRange([prosthetic, missingUnderProsthetic, naturalMissingArm, scar]);

        var assembly = Assembly.Load("0Harmony");
        var harmonyType = assembly.GetType("HarmonyLib.Harmony")!;
        var harmonyId = "rwom.regression.raise-prosthetic." + Guid.NewGuid();
        var harmony = Activator.CreateInstance(harmonyType, harmonyId)!;
        var prefix = Activator.CreateInstance(assembly.GetType("HarmonyLib.HarmonyMethod")!,
            typeof(TrelloBugFixesTests).GetMethod(nameof(SkipHeadlessHealthSideEffects), BindingFlags.NonPublic | BindingFlags.Static)!)!;
        var dirtyPrefix = Activator.CreateInstance(assembly.GetType("HarmonyLib.HarmonyMethod")!,
            typeof(TrelloBugFixesTests).GetMethod(nameof(RefreshMissingPartsOnly), BindingFlags.NonPublic | BindingFlags.Static)!)!;
        var patch = harmonyType.GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5);
        raiseTestPawn = pawn;
        try
        {
            patch.Invoke(harmony, [typeof(HediffSet).GetMethod("DirtyCache"), dirtyPrefix, null, null, null]);
            patch.Invoke(harmony, [typeof(Pawn_HealthTracker).GetMethod("CheckForStateChange"), prefix, null, null, null]);
            permanent.IsPermanent = true;
            typeof(HediffSet).GetMethod("CacheMissingPartsCommonAncestors", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(pawn.health.hediffSet, null);

            var projType = typeof(TorannMagicDefOf).Assembly.GetType("TorannMagic.Projectile_RaiseUndead", true)!;
            var method = projType.GetMethod("RemoveHediffsAddictionsAndPermanentInjuries", BindingFlags.Public | BindingFlags.Static)!;
            method.Invoke(null, [pawn]);

            var remaining = pawn.health.hediffSet.hediffs;
            Check.Equal(false, remaining.Contains(naturalMissingArm), "natural missing part restored");
            Check.Equal(false, remaining.Contains(scar), "permanent scar removed");
            Check.Equal(true, remaining.Contains(prosthetic), "prosthetic preserved");
            Check.Equal(true, remaining.Contains(missingUnderProsthetic), "missing natural part under prosthetic does not crash or vanish");
        }
        finally
        {
            raiseTestPawn = null;
            harmonyType.GetMethod("UnpatchAll")!.Invoke(harmony, [harmonyId]);
        }
    }

    private static void ModFactionTechLevelOverridesAndReset(RuntimeFixture f)
    {
        var priorSettings = Settings.Instance;
        var seers = new FactionDef { defName = "Seers", label = "arcane fold", techLevel = TechLevel.Neolithic };
        var coven = new FactionDef { defName = "TM_DarkCoven", label = "dark coven", techLevel = TechLevel.Industrial };
        var hunters = new FactionDef { defName = "TM_MageHunters", label = "mage hunters", techLevel = TechLevel.Industrial };
        var skeletal = new FactionDef { defName = "TM_SkeletalFaction", label = "Skeletal", techLevel = TechLevel.Neolithic, hidden = true };

        var added = new List<FactionDef>();
        void Ensure(FactionDef def)
        {
            if (DefDatabase<FactionDef>.GetNamedSilentFail(def.defName) == null)
            {
                DefDatabase<FactionDef>.Add(def);
                added.Add(def);
            }
        }

        try
        {
            Ensure(seers); Ensure(coven); Ensure(hunters); Ensure(skeletal);
            seers = DefDatabase<FactionDef>.GetNamed("Seers");
            coven = DefDatabase<FactionDef>.GetNamed("TM_DarkCoven");
            hunters = DefDatabase<FactionDef>.GetNamed("TM_MageHunters");
            skeletal = DefDatabase<FactionDef>.GetNamed("TM_SkeletalFaction");
            seers.techLevel = TechLevel.Neolithic;
            coven.techLevel = TechLevel.Industrial;
            hunters.techLevel = TechLevel.Industrial;
            skeletal.techLevel = TechLevel.Neolithic;
            skeletal.hidden = true;

            var resetCache = typeof(ModFactionTechSettings).GetMethod("ResetOriginalCacheForTests", BindingFlags.NonPublic | BindingFlags.Static)!;
            resetCache.Invoke(null, null);
            Settings.Instance = new Settings();
            ModFactionTechSettings.ApplyAll();

            Check.Equal(TechLevel.Neolithic, seers.techLevel, "Seers default preserved");
            Check.Equal(TechLevel.Industrial, coven.techLevel, "Dark Coven default preserved");

            ModFactionTechSettings.SetOverride("TM_DarkCoven", TechLevel.Medieval);
            Check.Equal(TechLevel.Medieval, coven.techLevel, "Single override applies immediately");
            Check.Equal(TechLevel.Medieval, ModFactionTechSettings.GetOverride("TM_DarkCoven"), "Override stored");

            ModFactionTechSettings.SetAllVisible(TechLevel.Medieval);
            Check.Equal(TechLevel.Medieval, seers.techLevel, "Visible Seers set to Medieval");
            Check.Equal(TechLevel.Medieval, hunters.techLevel, "Visible Mage Hunters set to Medieval");
            Check.Equal(TechLevel.Neolithic, skeletal.techLevel, "Hidden faction left untouched by SetAllVisible");

            string savePath = Path.Combine(f.WorkingDirectory, "faction-tech-settings.xml");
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

            Settings.Instance = loaded;
            coven.techLevel = TechLevel.Industrial;
            ModFactionTechSettings.ApplyAll();
            Check.Equal(TechLevel.Medieval, coven.techLevel, "Saved override reapplies after reload");

            ModFactionTechSettings.ResetAll();
            Check.Equal(TechLevel.Neolithic, seers.techLevel, "Reset restores Seers to Neolithic");
            Check.Equal(TechLevel.Industrial, coven.techLevel, "Reset restores Dark Coven to Industrial");
            Check.Equal(TechLevel.Industrial, hunters.techLevel, "Reset restores Mage Hunters to Industrial");
            Check.Equal(0, Settings.Instance.FactionTechLevelOverrides.Count, "Reset clears overrides");
        }
        finally
        {
            typeof(ModFactionTechSettings).GetMethod("ResetOriginalCacheForTests", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);
            Settings.Instance = priorSettings;
        }
    }

    private static void SuperSoldierRifleMasterGrantsSuppressingFireAndMk203GLForChargeRifle(RuntimeFixture f)
    {
        LoadBaseDefinitions(f);
        bool priorBeta = ClassProgressionFeature.Enabled;
        ClassProgressionFeature.Enabled = true;

        var oldDefs = new Dictionary<TMAbilityDef, Type>();
        foreach (string name in new[] { "TM_SuperSoldierFieldDressing", "TM_CQC", "TM_PistolSpec", "TM_RifleSpec", "TM_ShotgunSpec", "TM_PistolWhip", "TM_SuppressingFire", "TM_Mk203GL", "TM_Buckshot", "TM_BreachingCharge" })
        {
            var def = DefDatabase<TMAbilityDef>.GetNamedSilentFail(name) ?? f.AddAbility(name);
            oldDefs[def] = def.abilityClass;
            def.abilityClass = typeof(PawnAbility);
        }

        try
        {
            var pathType = typeof(ClassIdentity).Assembly.GetType("TorannMagic.ClassProgression.SuperSoldierMartialPath", true)!;
            var profileType = typeof(ClassIdentity).Assembly.GetType("TorannMagic.ClassProgression.SuperSoldierWeaponProfile", true)!;

            // 1. Rifle Master gets BOTH TM_SuppressingFire and TM_Mk203GL, and Gun_ChargeRifle matches
            var (pawn, _, might) = PawnWithComps(false, true);
            var prog = new CompClassProgression { parent = pawn };
            pawn.AllComps.Add(prog);
            var state = new ClassProgressionState(Vocation.Warrior);
            Check.Equal(true, state.TryAddFoundation("rwom.supersoldier", DisciplineDomain.Might), "foundation added");
            var disc = state.Find("rwom.supersoldier")!;
            Set(prog, "state", state);
            Set(disc, "stage", InitiationStage.Master);
            var training = pathType.GetMethod("Training", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [disc])!;
            Set(training, "School", "TM_RifleSpec");

            var instance = Activator.CreateInstance(pathType, true)!;
            var restore = pathType.GetMethod("Restore", BindingFlags.NonPublic | BindingFlags.Instance)!;
            restore.Invoke(instance, [might, disc]);
            restore.Invoke(instance, [might, disc]); // idempotent

            Check.Equal(true, might.skill_SuppressingFire, "Rifle Master sets skill_SuppressingFire");
            Check.Equal(true, might.skill_Mk203GL, "Rifle Master sets skill_Mk203GL");
            Check.Equal(1, might.AbilityData.Powers.Count(p => p.Def.defName == "TM_SuppressingFire"), "TM_SuppressingFire granted once");
            Check.Equal(1, might.AbilityData.Powers.Count(p => p.Def.defName == "TM_Mk203GL"), "TM_Mk203GL granted once");

            // Equip a Charge Rifle and verify SuperSoldierWeaponProfile recognizes it
            var tracker = new Pawn_EquipmentTracker(pawn);
            Set(pawn, "equipment", tracker);
            var chargeDef = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
            chargeDef.defName = "Gun_ChargeRifle";
            chargeDef.category = ThingCategory.Item;
            chargeDef.equipmentType = EquipmentType.Primary;
            chargeDef.thingClass = typeof(ThingWithComps);
            chargeDef.comps = [new CompProperties { compClass = typeof(CompEquippable) }];
            Set(chargeDef, "verbs", new List<VerbProperties> { new VerbProperties { verbClass = typeof(Verb_Shoot), range = 25.9f } });
            var gun = new ThingWithComps { def = chargeDef, stackCount = 1 };
            var held = (ThingOwner<ThingWithComps>)tracker.GetDirectlyHeldThings();
            var innerList = (List<ThingWithComps>)typeof(ThingOwner<ThingWithComps>).GetField("innerList", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(held)!;
            innerList.Add(gun);
            gun.holdingOwner = held;

            Check.Equal(true, SuperSoldierWeapons.Matches(chargeDef, "TM_RifleSpec"), "Gun_ChargeRifle matches TM_RifleSpec");
            Check.Equal(true, (bool)profileType.GetMethod("ReadyWeapon", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [pawn])!, "SuperSoldierWeaponProfile.ReadyWeapon accepts Gun_ChargeRifle");

            // 2. Shotgun Master gets BOTH TM_Buckshot and TM_BreachingCharge
            var (pawn2, _, might2) = PawnWithComps(false, true);
            var prog2 = new CompClassProgression { parent = pawn2 };
            pawn2.AllComps.Add(prog2);
            var state2 = new ClassProgressionState(Vocation.Warrior);
            state2.TryAddFoundation("rwom.supersoldier", DisciplineDomain.Might);
            var disc2 = state2.Find("rwom.supersoldier")!;
            Set(prog2, "state", state2);
            Set(disc2, "stage", InitiationStage.Master);
            var training2 = pathType.GetMethod("Training", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [disc2])!;
            Set(training2, "School", "TM_ShotgunSpec");

            restore.Invoke(instance, [might2, disc2]);
            Check.Equal(true, might2.skill_Buckshot, "Shotgun Master sets skill_Buckshot");
            Check.Equal(true, might2.skill_BreachingCharge, "Shotgun Master sets skill_BreachingCharge");
            Check.Equal(1, might2.AbilityData.Powers.Count(p => p.Def.defName == "TM_Buckshot"), "TM_Buckshot granted once");
            Check.Equal(1, might2.AbilityData.Powers.Count(p => p.Def.defName == "TM_BreachingCharge"), "TM_BreachingCharge granted once");
        }
        finally
        {
            ClassProgressionFeature.Enabled = priorBeta;
            foreach (var kv in oldDefs) kv.Key.abilityClass = kv.Value;
        }
    }
}
