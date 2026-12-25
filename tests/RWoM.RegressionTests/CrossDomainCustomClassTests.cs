using System.Reflection;
using System.Runtime.CompilerServices;
using AbilityUser;
using RimWorld;
using TorannMagic;
using TorannMagic.ClassProgression;
using TorannMagic.ModOptions;
using TorannMagic.TMDefs;
using Verse;

namespace RWoM.RegressionTests;

internal static class CrossDomainCustomClassTests
{
    public static IEnumerable<TestCase> Cases()
    {
        yield return new("CrossDomainCustom.ModClassOptionsConflicts", ModClassOptionsConflicts);
        yield return new("CrossDomainCustom.EditorClassicCoexistence", EditorClassicCoexistence);
        yield return new("CrossDomainCustom.EditorBetaCoexistence", EditorBetaCoexistence);
        yield return new("CrossDomainCustom.BetaLegacyDualImport", BetaLegacyDualImport);
    }

    private static (TM_CustomClass mage, TM_CustomClass fighter, TM_CustomClass otherMage, TM_CustomClass hybrid, TM_CustomClass advanced)
        BuildFixtures(RuntimeFixture f)
    {
        GrimoireProgressionTests.LoadBaseDefinitions(f);
        var abMage = DefDatabase<TMAbilityDef>.GetNamedSilentFail("TM_TestCrossMageSpell") ?? f.AddAbility("TM_TestCrossMageSpell");
        abMage.abilityClass = typeof(PawnAbility);
        abMage.shouldInitialize = true;
        var abMight = DefDatabase<TMAbilityDef>.GetNamedSilentFail("TM_TestCrossMightSkill") ?? f.AddAbility("TM_TestCrossMightSkill");
        abMight.abilityClass = typeof(PawnAbility);
        abMight.shouldInitialize = true;
        var abOther = DefDatabase<TMAbilityDef>.GetNamedSilentFail("TM_TestCrossOtherSpell") ?? f.AddAbility("TM_TestCrossOtherSpell");
        abOther.abilityClass = typeof(PawnAbility);
        abOther.shouldInitialize = true;

        TraitDef EnsureTrait(string name, int degree = 4)
        {
            var existing = DefDatabase<TraitDef>.GetNamedSilentFail(name);
            if (existing != null)
            {
                existing.conflictingTraits ??= new List<TraitDef>();
                existing.conflictingTraits.Clear();
                return existing;
            }
            var td = new TraitDef
            {
                defName = name,
                label = name,
                conflictingTraits = new List<TraitDef>(),
                degreeDatas = new List<TraitDegreeData> { new TraitDegreeData { degree = degree, label = name } }
            };
            DefDatabase<TraitDef>.Add(td);
            return td;
        }

        var starseekerTrait = EnsureTrait("TM_TestStarseeker", 4);
        var aspirantTrait = EnsureTrait("TM_TestAspirant", 4);
        var otherMageTrait = EnsureTrait("TM_TestOtherMage", 4);
        var hybridTrait = EnsureTrait("TM_TestHybridCustom", 4);
        var advTrait = EnsureTrait("TM_TestAdvCustom", 4);

        var mage = new TM_CustomClass
        {
            classTrait = starseekerTrait,
            traitDegree = 4,
            isMage = true,
            isFighter = false,
            isAdvancedClass = false,
            classMageAbilities = new List<TMAbilityDef> { abMage },
            classFighterAbilities = new List<TMAbilityDef>(),
            learnableSpells = new List<ThingDef>(),
            learnableSkills = new List<ThingDef>()
        };
        var fighter = new TM_CustomClass
        {
            classTrait = aspirantTrait,
            traitDegree = 4,
            isMage = false,
            isFighter = true,
            isAdvancedClass = false,
            classMageAbilities = new List<TMAbilityDef>(),
            classFighterAbilities = new List<TMAbilityDef> { abMight },
            learnableSpells = new List<ThingDef>(),
            learnableSkills = new List<ThingDef>()
        };
        var otherMage = new TM_CustomClass
        {
            classTrait = otherMageTrait,
            traitDegree = 4,
            isMage = true,
            isFighter = false,
            isAdvancedClass = false,
            classMageAbilities = new List<TMAbilityDef> { abOther },
            classFighterAbilities = new List<TMAbilityDef>(),
            learnableSpells = new List<ThingDef>(),
            learnableSkills = new List<ThingDef>()
        };
        var hybrid = new TM_CustomClass
        {
            classTrait = hybridTrait,
            traitDegree = 4,
            isMage = true,
            isFighter = true,
            isAdvancedClass = false,
            classMageAbilities = new List<TMAbilityDef> { abMage },
            classFighterAbilities = new List<TMAbilityDef> { abMight },
            learnableSpells = new List<ThingDef>(),
            learnableSkills = new List<ThingDef>()
        };
        var advanced = new TM_CustomClass
        {
            classTrait = advTrait,
            traitDegree = 4,
            isMage = false,
            isFighter = true,
            isAdvancedClass = true,
            classMageAbilities = new List<TMAbilityDef>(),
            classFighterAbilities = new List<TMAbilityDef> { abMight },
            learnableSpells = new List<ThingDef>(),
            learnableSkills = new List<ThingDef>()
        };

        return (mage, fighter, otherMage, hybrid, advanced);
    }

    private static void ClearConflicts(params TraitDef[] traits)
    {
        foreach (var t in traits)
        {
            if (t == null) continue;
            t.conflictingTraits ??= new List<TraitDef>();
            t.conflictingTraits.Clear();
        }
    }

    private static void ModClassOptionsConflicts(RuntimeFixture f)
    {
        var (mage, fighter, otherMage, hybrid, advanced) = BuildFixtures(f);
        var builtInFire = TorannMagicDefOf.InnerFire;
        var builtInLich = TorannMagicDefOf.Lich;
        builtInFire.conflictingTraits ??= new List<TraitDef>();
        builtInLich.conflictingTraits ??= new List<TraitDef>();

        var customList = new List<TM_CustomClass> { mage, fighter, otherMage, hybrid, advanced };
        var allClassTraits = new List<TraitDef>
        {
            builtInFire, builtInLich,
            mage.classTrait, fighter.classTrait, otherMage.classTrait, hybrid.classTrait, advanced.classTrait
        };

        var applyConflicts = typeof(EditorClassChange).Assembly
            .GetType("TorannMagic.ModOptions.ModClassOptions", true)!
            .GetMethod("ApplyCustomClassConflicts", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;

        var origFire = builtInFire.conflictingTraits.ToList();
        var origLich = builtInLich.conflictingTraits.ToList();
        try
        {
            ClearConflicts(mage.classTrait, fighter.classTrait, otherMage.classTrait, hybrid.classTrait, advanced.classTrait, builtInFire, builtInLich);
            applyConflicts.Invoke(null, new object[] { customList, allClassTraits, 2 });

            Check.Equal(false, mage.classTrait.conflictingTraits.Contains(mage.classTrait), "no self conflict");
            Check.Equal(false, mage.classTrait.conflictingTraits.Contains(fighter.classTrait), "pure mage and pure fighter custom do not conflict when maxClasses>=2");
            Check.Equal(false, fighter.classTrait.conflictingTraits.Contains(mage.classTrait), "symmetric: fighter does not conflict with mage");
            Check.Equal(false, fighter.classTrait.conflictingTraits.Contains(builtInFire), "pure fighter custom and built-in mage do not conflict when maxClasses>=2");
            Check.Equal(false, builtInFire.conflictingTraits.Contains(fighter.classTrait), "symmetric: built-in mage does not conflict with pure fighter custom");

            Check.Equal(true, mage.classTrait.conflictingTraits.Contains(otherMage.classTrait), "same-domain custom mages still conflict");
            Check.Equal(true, otherMage.classTrait.conflictingTraits.Contains(mage.classTrait), "symmetric same-domain conflict");
            Check.Equal(true, mage.classTrait.conflictingTraits.Contains(hybrid.classTrait), "hybrid custom class still conflicts with pure mage");
            Check.Equal(true, fighter.classTrait.conflictingTraits.Contains(hybrid.classTrait), "hybrid custom class still conflicts with pure fighter");
            Check.Equal(true, mage.classTrait.conflictingTraits.Contains(advanced.classTrait), "advanced custom class still conflicts with pure mage");
            Check.Equal(true, builtInLich.conflictingTraits.Contains(fighter.classTrait), "Lich still conflicts with custom fighter");
            Check.Equal(true, mage.classTrait.conflictingTraits.Contains(builtInFire), "same-domain custom mage and built-in mage still conflict");

            // Idempotent: no duplicate entries
            int countBefore = mage.classTrait.conflictingTraits.Count;
            applyConflicts.Invoke(null, new object[] { customList, allClassTraits, 2 });
            Check.Equal(countBefore, mage.classTrait.conflictingTraits.Count, "no duplicate conflicts on re-run");

            // When maxClassesPerPawn == 1, even pure opposite domains conflict
            ClearConflicts(mage.classTrait, fighter.classTrait, otherMage.classTrait, hybrid.classTrait, advanced.classTrait, builtInFire, builtInLich);
            applyConflicts.Invoke(null, new object[] { customList, allClassTraits, 1 });
            Check.Equal(true, mage.classTrait.conflictingTraits.Contains(fighter.classTrait), "maxClasses=1 restores conflict between pure mage and fighter");
            Check.Equal(true, fighter.classTrait.conflictingTraits.Contains(builtInFire), "maxClasses=1 restores conflict between custom fighter and built-in mage");
        }
        finally
        {
            builtInFire.conflictingTraits = origFire;
            builtInLich.conflictingTraits = origLich;
        }
    }

    private static void EditorClassicCoexistence(RuntimeFixture f)
    {
        var (mage, fighter, otherMage, _, _) = BuildFixtures(f);
        var origCustom = TM_ClassUtility.CustomClasses.ToList();
        var origBeta = ClassProgressionFeature.Enabled;
        Settings.Instance ??= new Settings();
        var origMax = Settings.Instance.maxClassesPerPawn;
        var invalidate = typeof(CustomClassProgression).GetMethod("InvalidateCache", BindingFlags.Static | BindingFlags.NonPublic)!;
        try
        {
            ClassProgressionFeature.Enabled = false;
            Settings.Instance.maxClassesPerPawn = 2;
            TM_ClassUtility.CustomClasses.AddRange(new[] { mage, fighter, otherMage });
            invalidate.Invoke(null, null);

            var p = GrimoireProgressionTests.PawnWithComps(false, false);

            // 1. Grant Starseeker
            var snap = EditorClassChange.Capture(p.pawn);
            p.pawn.story.traits.allTraits.Add(new Trait(mage.classTrait, mage.traitDegree));
            Check.Equal(true, EditorClassChange.Apply(p.pawn, snap, out var err), "grant starseeker: " + err);
            Check.Equal(true, p.magic.IsMagicUser, "magic active");
            Check.Equal(false, p.might.IsMightUser, "might inactive");
            p.magic.MagicData.MagicUserLevel = 8;
            p.magic.MagicData.MagicUserXP = 500;

            // 2. Add Aspirant alongside Starseeker
            snap = EditorClassChange.Capture(p.pawn);
            p.pawn.story.traits.allTraits.Add(new Trait(fighter.classTrait, fighter.traitDegree));
            Check.Equal(true, EditorClassChange.Apply(p.pawn, snap, out err), "add aspirant alongside starseeker: " + err);
            Check.Equal(true, p.pawn.story.traits.HasTrait(mage.classTrait), "starseeker trait retained");
            Check.Equal(true, p.pawn.story.traits.HasTrait(fighter.classTrait), "aspirant trait retained");
            Check.Equal(true, p.magic.IsMagicUser, "magic remains active");
            Check.Equal(true, p.might.IsMightUser, "might becomes active");
            Check.Same(mage, p.magic.customClass, "magic customClass is starseeker");
            Check.Same(fighter, p.might.customClass, "might customClass is aspirant");
            Check.Equal(8, p.magic.MagicData.MagicUserLevel, "starseeker level preserved");
            Check.Equal(500, p.magic.MagicData.MagicUserXP, "starseeker XP preserved");
            Check.Equal(0, p.might.MightData.MightUserLevel, "aspirant starts at level 0");

            // 3. Remove Aspirant -> Starseeker remains with investments
            snap = EditorClassChange.Capture(p.pawn);
            p.pawn.story.traits.allTraits.RemoveAll(t => t.def == fighter.classTrait);
            Check.Equal(true, EditorClassChange.Apply(p.pawn, snap, out err), "remove aspirant: " + err);
            Check.Equal(true, p.pawn.story.traits.HasTrait(mage.classTrait), "starseeker stays after removing aspirant");
            Check.Equal(false, p.pawn.story.traits.HasTrait(fighter.classTrait), "aspirant removed");
            Check.Equal(true, p.magic.IsMagicUser, "magic stays active");
            Check.Equal(false, p.might.IsMightUser, "might becomes inactive");
            Check.Equal(8, p.magic.MagicData.MagicUserLevel, "starseeker level preserved after removing aspirant");

            // 4. Add same-domain otherMage -> replaces Starseeker and resets level
            snap = EditorClassChange.Capture(p.pawn);
            p.pawn.story.traits.allTraits.Add(new Trait(otherMage.classTrait, otherMage.traitDegree));
            Check.Equal(true, EditorClassChange.Apply(p.pawn, snap, out err), "same-domain replaces: " + err);
            Check.Equal(false, p.pawn.story.traits.HasTrait(mage.classTrait), "starseeker replaced by same-domain mage");
            Check.Equal(true, p.pawn.story.traits.HasTrait(otherMage.classTrait), "otherMage active");
            Check.Equal(0, p.magic.MagicData.MagicUserLevel, "same-domain replacement resets level");

            // 5. With maxClassesPerPawn = 1, opposite domain also replaces
            Settings.Instance.maxClassesPerPawn = 1;
            snap = EditorClassChange.Capture(p.pawn);
            p.pawn.story.traits.allTraits.Add(new Trait(fighter.classTrait, fighter.traitDegree));
            Check.Equal(true, EditorClassChange.Apply(p.pawn, snap, out err), "maxClasses=1 replaces: " + err);
            Check.Equal(false, p.pawn.story.traits.HasTrait(otherMage.classTrait), "mage replaced when maxClasses=1");
            Check.Equal(true, p.pawn.story.traits.HasTrait(fighter.classTrait), "fighter active when maxClasses=1");
        }
        finally
        {
            TM_ClassUtility.CustomClasses.Clear();
            TM_ClassUtility.CustomClasses.AddRange(origCustom);
            ClassProgressionFeature.Enabled = origBeta;
            Settings.Instance.maxClassesPerPawn = origMax;
            invalidate.Invoke(null, null);
        }
    }

    private static void EditorBetaCoexistence(RuntimeFixture f)
    {
        var (mage, fighter, _, _, _) = BuildFixtures(f);
        var origCustom = TM_ClassUtility.CustomClasses.ToList();
        var origBeta = ClassProgressionFeature.Enabled;
        Settings.Instance ??= new Settings();
        var origMax = Settings.Instance.maxClassesPerPawn;
        var invalidate = typeof(CustomClassProgression).GetMethod("InvalidateCache", BindingFlags.Static | BindingFlags.NonPublic)!;
        try
        {
            ClassProgressionFeature.Enabled = true;
            Settings.Instance.maxClassesPerPawn = 2;
            TM_ClassUtility.CustomClasses.AddRange(new[] { mage, fighter });
            invalidate.Invoke(null, null);

            foreach (var vName in new[] { "TM_VocationMage", "TM_VocationWarrior", "TM_VocationWarriorMage" })
                if (DefDatabase<TraitDef>.GetNamedSilentFail(vName) == null)
                    DefDatabase<TraitDef>.Add(new TraitDef { defName = vName, degreeDatas = new List<TraitDegreeData> { new TraitDegreeData { label = vName } } });

            var p = GrimoireProgressionTests.PawnWithComps(false, false);
            var prog = new CompClassProgression { parent = p.pawn };
            p.pawn.AllComps.Add(prog);

            Check.Equal(true, CustomClassProgression.TryGrantStartingFoundation(p.pawn, mage.classTrait), "grant beta starseeker");
            Check.Equal(Vocation.Mage, prog.State.Vocation, "initial vocation is Mage");
            p.magic.MagicData.MagicUserLevel = 6;
            p.magic.MagicData.MagicUserXP = 200;

            var snap = EditorClassChange.Capture(p.pawn);
            p.pawn.story.traits.allTraits.Add(new Trait(fighter.classTrait, fighter.traitDegree));
            Check.Equal(true, EditorClassChange.Apply(p.pawn, snap, out var err), "add beta aspirant alongside starseeker: " + err);

            Check.Equal(Vocation.WarriorMage, prog.State.Vocation, "vocation upgraded to WarriorMage");
            Check.NotNull(prog.State.Find(CustomClassProgression.ProfileIdFor(mage.classTrait)), "starseeker discipline kept");
            Check.NotNull(prog.State.Find(CustomClassProgression.ProfileIdFor(fighter.classTrait)), "aspirant discipline added");
            Check.Equal(false, p.pawn.story.traits.HasTrait(fighter.classTrait), "raw custom trait removed in beta mode");
            Check.Equal(true, p.pawn.story.traits.HasTrait(DefDatabase<TraitDef>.GetNamed("TM_VocationWarriorMage")), "TM_VocationWarriorMage synced");
            Check.Equal(6, p.magic.MagicData.MagicUserLevel, "beta magic level preserved");
            Check.Equal(200, p.magic.MagicData.MagicUserXP, "beta magic XP preserved");
            Check.Equal(true, p.might.IsMightUser, "might enabled after adding aspirant");
        }
        finally
        {
            TM_ClassUtility.CustomClasses.Clear();
            TM_ClassUtility.CustomClasses.AddRange(origCustom);
            ClassProgressionFeature.Enabled = origBeta;
            Settings.Instance.maxClassesPerPawn = origMax;
            invalidate.Invoke(null, null);
        }
    }

    private static void BetaLegacyDualImport(RuntimeFixture f)
    {
        var (mage, fighter, otherMage, _, _) = BuildFixtures(f);
        var origCustom = TM_ClassUtility.CustomClasses.ToList();
        var origBeta = ClassProgressionFeature.Enabled;
        var invalidate = typeof(CustomClassProgression).GetMethod("InvalidateCache", BindingFlags.Static | BindingFlags.NonPublic)!;
        try
        {
            ClassProgressionFeature.Enabled = true;
            TM_ClassUtility.CustomClasses.AddRange(new[] { mage, fighter, otherMage });
            invalidate.Invoke(null, null);

            // 1. Dual pure opposite-domain custom base classes -> imported as WarriorMage
            var p = GrimoireProgressionTests.PawnWithComps(true, true);
            p.pawn.story.traits.allTraits.Add(new Trait(mage.classTrait, mage.traitDegree));
            p.pawn.story.traits.allTraits.Add(new Trait(fighter.classTrait, fighter.traitDegree));
            var prog = new CompClassProgression { parent = p.pawn };
            p.pawn.AllComps.Add(prog);

            var tryImport = typeof(CustomClassProgression).GetMethod("TryImportLegacy", BindingFlags.Static | BindingFlags.NonPublic)!;
            Check.Equal(true, (bool)tryImport.Invoke(null, new object[] { p.pawn, prog })!, "dual cross-domain custom import succeeds");
            Check.Equal(Vocation.WarriorMage, prog.State.Vocation, "imported vocation is WarriorMage");
            Check.NotNull(prog.State.Find(CustomClassProgression.ProfileIdFor(mage.classTrait)), "mage discipline imported");
            Check.NotNull(prog.State.Find(CustomClassProgression.ProfileIdFor(fighter.classTrait)), "fighter discipline imported");

            // 2. Same-domain pair -> refused
            var pSame = GrimoireProgressionTests.PawnWithComps(true, true);
            pSame.pawn.story.traits.allTraits.Add(new Trait(mage.classTrait, mage.traitDegree));
            pSame.pawn.story.traits.allTraits.Add(new Trait(otherMage.classTrait, otherMage.traitDegree));
            var progSame = new CompClassProgression { parent = pSame.pawn };
            pSame.pawn.AllComps.Add(progSame);
            Check.Equal(false, (bool)tryImport.Invoke(null, new object[] { pSame.pawn, progSame })!, "same-domain pair refused by legacy import");

            // 3. Three custom traits -> refused
            var pThree = GrimoireProgressionTests.PawnWithComps(true, true);
            pThree.pawn.story.traits.allTraits.Add(new Trait(mage.classTrait, mage.traitDegree));
            pThree.pawn.story.traits.allTraits.Add(new Trait(fighter.classTrait, fighter.traitDegree));
            pThree.pawn.story.traits.allTraits.Add(new Trait(otherMage.classTrait, otherMage.traitDegree));
            var progThree = new CompClassProgression { parent = pThree.pawn };
            pThree.pawn.AllComps.Add(progThree);
            Check.Equal(false, (bool)tryImport.Invoke(null, new object[] { pThree.pawn, progThree })!, "three custom traits refused by legacy import");
        }
        finally
        {
            TM_ClassUtility.CustomClasses.Clear();
            TM_ClassUtility.CustomClasses.AddRange(origCustom);
            ClassProgressionFeature.Enabled = origBeta;
            invalidate.Invoke(null, null);
        }
    }
}
