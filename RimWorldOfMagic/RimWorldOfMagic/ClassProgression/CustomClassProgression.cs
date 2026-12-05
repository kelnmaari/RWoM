using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using TorannMagic.TMDefs;
using Verse;

namespace TorannMagic.ClassProgression
{
    // Generic Beta Class Progression bridge for third-party / addon TM_CustomClass
    // definitions (such as Kure's Rimworld of Magic Class Expansion Pack).
    // Synthesizes deterministic ClassDisciplineDef profiles without mutating
    // DefDatabase, preserves all existing classic learned/level data on import,
    // and supports Foundation -> Adept -> Master -> Ascended progression for
    // Mage, Might, and Dual (WarriorMage) custom classes.
    public static class CustomClassProgression
    {
        public const string Prefix = "custom.";

        private static List<TM_CustomClass> cachedSourceRef;
        private static int cachedSourceCount = -1;
        private static Dictionary<string, ClassDisciplineDef> cachedById;
        private static Dictionary<TraitDef, ClassDisciplineDef> cachedByTrait;
        private static List<ClassDisciplineDef> cachedAll;

        public static bool IsCustomProfileId(string id)
            => !string.IsNullOrEmpty(id) && id.StartsWith(Prefix, StringComparison.Ordinal);

        public static string ProfileIdFor(TraitDef trait)
            => trait == null ? null : Prefix + trait.defName;

        public static bool IsActiveBetaCustomClass(Pawn pawn, TraitDef trait)
            => trait != null && ClassIdentity.TryGetState(pawn, out var state)
                && state.Find(ProfileIdFor(trait)) != null;

        public static int RequiredLevelForNextStage(InitiationStage current)
        {
            switch (current)
            {
                case InitiationStage.Foundation: return 5;
                case InitiationStage.Adept: return 12;
                case InitiationStage.Master: return 20;
                default: return int.MaxValue;
            }
        }

        private static bool IsBuiltInTrait(TraitDef trait)
        {
            if (trait == null) return true;
            if (DefDatabase<ClassDisciplineDef>.AllDefsListForReading.Any(d => d?.legacyTrait == trait))
                return true;
            if (TM_ClassGroups.MagicEntriesField.Any(e => e.trait == trait.defName)
                || TM_ClassGroups.MightEntriesField.Any(e => e.trait == trait.defName))
                return true;
            return false;
        }

        private static void EnsureCache()
        {
            var source = TM_ClassUtility.CustomClasses;
            int count = source?.Count ?? 0;
            if (cachedAll != null && ReferenceEquals(source, cachedSourceRef) && count == cachedSourceCount)
                return;

            cachedSourceRef = source;
            cachedSourceCount = count;
            cachedById = new Dictionary<string, ClassDisciplineDef>(StringComparer.Ordinal);
            cachedByTrait = new Dictionary<TraitDef, ClassDisciplineDef>();
            cachedAll = new List<ClassDisciplineDef>();

            if (source == null) return;
            foreach (var cls in source)
            {
                if (cls?.classTrait == null || cls.isAdvancedClass) continue;
                if (!cls.isMage && !cls.isFighter) continue;
                if (IsBuiltInTrait(cls.classTrait)) continue;
                if (cachedByTrait.ContainsKey(cls.classTrait)) continue;

                var profile = BuildProfile(cls);
                cachedById[profile.profileId] = profile;
                cachedByTrait[cls.classTrait] = profile;
                cachedAll.Add(profile);
            }
        }

        internal static void InvalidateCache()
        {
            cachedAll = null;
            cachedById = null;
            cachedByTrait = null;
            cachedSourceRef = null;
            cachedSourceCount = -1;
        }

        public static IReadOnlyList<ClassDisciplineDef> AllProfiles()
        {
            EnsureCache();
            return cachedAll;
        }

        public static ClassDisciplineDef Profile(string id)
        {
            if (!IsCustomProfileId(id)) return null;
            EnsureCache();
            return cachedById != null && cachedById.TryGetValue(id, out var profile) ? profile : null;
        }

        public static ClassDisciplineDef ProfileForTrait(TraitDef trait)
        {
            if (trait == null) return null;
            EnsureCache();
            return cachedByTrait != null && cachedByTrait.TryGetValue(trait, out var profile) ? profile : null;
        }

        public static TM_CustomClass FindClassByProfileId(string id)
        {
            var profile = Profile(id);
            if (profile?.legacyTrait == null) return null;
            return TM_ClassUtility.CustomClasses?.FirstOrDefault(c => c?.classTrait == profile.legacyTrait && !c.isAdvancedClass);
        }

        public static TM_CustomClass FindClassByTrait(TraitDef trait)
        {
            if (trait == null || IsBuiltInTrait(trait)) return null;
            return TM_ClassUtility.CustomClasses?.FirstOrDefault(c => c?.classTrait == trait && !c.isAdvancedClass);
        }

        public static string DisplayLabel(TM_CustomClass cls)
        {
            if (cls?.classTrait == null) return "?";
            var deg = cls.classTrait.degreeDatas?.FirstOrDefault(d => d.degree == cls.traitDegree)
                ?? cls.classTrait.degreeDatas?.FirstOrDefault(d => !string.IsNullOrEmpty(d.label));
            return deg?.label ?? cls.classTrait.label ?? cls.classTrait.defName;
        }

        private static ClassDisciplineDef BuildProfile(TM_CustomClass cls)
        {
            string id = ProfileIdFor(cls.classTrait);
            DisciplineDomain domain = cls.isMage && cls.isFighter
                ? DisciplineDomain.WarriorMage
                : cls.isMage ? DisciplineDomain.Magic : DisciplineDomain.Might;

            var profile = new ClassDisciplineDef
            {
                defName = "TM_Discipline_Custom_" + cls.classTrait.defName,
                label = DisplayLabel(cls),
                profileId = id,
                domain = domain,
                legacyTrait = cls.classTrait,
                magicPowerList = cls.isMage ? "magicPowerCustom" : null,
                foundationBook = cls.fullScript ?? cls.tornScript,
                adeptTrialId = id + ".stage.Adept",
                masterTrialId = id + ".stage.Master",
                spells = new List<DisciplineSpell>()
            };

            if (cls.isMage && cls.classMageAbilities != null)
                AppendStagedAbilities(profile.spells, DeduplicateBaseAbilities(cls.classMageAbilities));
            if (cls.isFighter && cls.classFighterAbilities != null)
                AppendStagedAbilities(profile.spells, DeduplicateBaseAbilities(cls.classFighterAbilities));

            return profile;
        }

        private static List<TMAbilityDef> DeduplicateBaseAbilities(List<TMAbilityDef> raw)
        {
            var unique = new List<TMAbilityDef>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var rawNames = new HashSet<string>(raw.Where(a => a != null).Select(a => a.defName), StringComparer.Ordinal);
            foreach (var ab in raw)
            {
                if (ab == null || !seen.Add(ab.defName)) continue;
                if (IsRankVariantOfPresentBase(ab.defName, rawNames)) continue;
                unique.Add(ab);
            }
            return unique;
        }

        private static bool IsRankVariantOfPresentBase(string defName, HashSet<string> allNames)
        {
            foreach (string suffix in new[] { "_III", "_II", "_I" })
            {
                if (defName.EndsWith(suffix, StringComparison.Ordinal))
                {
                    string baseName = defName.Substring(0, defName.Length - suffix.Length);
                    if (allNames.Contains(baseName)) return true;
                }
            }
            return false;
        }

        private static void AppendStagedAbilities(List<DisciplineSpell> target, List<TMAbilityDef> abilities)
        {
            int n = abilities.Count;
            if (n == 0) return;
            for (int i = 0; i < n; i++)
            {
                InitiationStage stage;
                if (n <= 2)
                {
                    stage = InitiationStage.Foundation;
                }
                else if (n == 3)
                {
                    stage = i == 0 ? InitiationStage.Foundation : i == 1 ? InitiationStage.Adept : InitiationStage.Master;
                }
                else
                {
                    int foundationCount = Math.Max(2, (n + 3) / 4);
                    int remaining = n - foundationCount;
                    int adeptCount = Math.Max(1, remaining / 3);
                    int masterCount = Math.Max(1, (remaining - adeptCount) / 2);
                    if (i < foundationCount) stage = InitiationStage.Foundation;
                    else if (i < foundationCount + adeptCount) stage = InitiationStage.Adept;
                    else if (i < foundationCount + adeptCount + masterCount) stage = InitiationStage.Master;
                    else stage = InitiationStage.Ascended;
                }
                target.Add(new DisciplineSpell { ability = abilities[i], stage = stage });
            }
        }

        public static List<MagicPower> ResolveMagicPowers(MagicData data, TM_CustomClass cls)
        {
            var result = new List<MagicPower>();
            if (data == null || cls == null || !cls.isMage || cls.classMageAbilities == null) return result;
            var all = data.AllMagicPowers;
            foreach (var ab in cls.classMageAbilities)
            {
                if (ab == null) continue;
                var owner = data.MagicPowersCustomAll.FirstOrDefault(p => p?.TMabilityDefs?.Contains(ab) == true)
                    ?? all.FirstOrDefault(p => p?.TMabilityDefs?.Contains(ab) == true);
                if (owner != null && !result.Contains(owner)) result.Add(owner);
            }
            return result;
        }

        public static List<MightPower> ResolveMightPowers(MightData data, TM_CustomClass cls)
        {
            var result = new List<MightPower>();
            if (data == null || cls == null || !cls.isFighter || cls.classFighterAbilities == null) return result;
            var all = data.AllMightPowers;
            foreach (var ab in cls.classFighterAbilities)
            {
                if (ab == null) continue;
                var owner = data.MightPowersCustomAll.FirstOrDefault(p => p?.TMabilityDefs?.Contains(ab) == true)
                    ?? all.FirstOrDefault(p => p?.TMabilityDefs?.Contains(ab) == true);
                if (owner != null && !result.Contains(owner)) result.Add(owner);
            }
            return result;
        }

        public static List<MightPower> ActiveMightPowers(Pawn pawn, MightData data)
        {
            if (pawn == null || data == null || !ClassIdentity.TryGetState(pawn, out var state)) return null;
            List<MightPower> result = null;
            foreach (var path in state.Disciplines)
            {
                if (path == null || !IsCustomProfileId(path.ClassId)) continue;
                var cls = FindClassByProfileId(path.ClassId);
                if (cls == null || !cls.isFighter) continue;
                result ??= new List<MightPower>();
                foreach (var power in ResolveMightPowers(data, cls))
                    if (!result.Contains(power)) result.Add(power);
            }
            return result;
        }

        public static void RestoreMightRuntime(CompAbilityUserMight comp)
        {
            if (comp?.Pawn == null || comp.ExistingMightData == null) return;
            var powers = ActiveMightPowers(comp.Pawn, comp.ExistingMightData);
            if (powers == null || powers.Count == 0) return;
            foreach (var power in powers)
            {
                if (power?.learned != true || !(power.abilityDef is TMAbilityDef ab)) continue;
                if ((power.TMabilityDefs.FirstOrDefault() as TMAbilityDef)?.shouldInitialize == true)
                    TM_ClassState.AddRuntimeAbility(comp, ab);
                if (ab.childAbilities != null)
                    foreach (var child in ab.childAbilities)
                        if (child != null && child.shouldInitialize) TM_ClassState.AddRuntimeAbility(comp, child);
            }
        }

        public static int CurrentLevel(Pawn pawn, TM_CustomClass cls)
        {
            if (pawn == null || cls == null) return 0;
            int magicLvl = cls.isMage ? (pawn.GetCompAbilityUserMagic()?.ExistingMagicData?.MagicUserLevel ?? 0) : 0;
            int mightLvl = cls.isFighter ? (pawn.GetCompAbilityUserMight()?.ExistingMightData?.MightUserLevel ?? 0) : 0;
            return Math.Max(magicLvl, mightLvl);
        }

        public static bool CanAdvanceStage(Pawn pawn, DisciplineProgress path)
        {
            if (pawn == null || pawn.Dead || path == null || !IsCustomProfileId(path.ClassId)) return false;
            if (path.Stage < InitiationStage.Foundation || path.Stage >= InitiationStage.Ascended) return false;
            var cls = FindClassByProfileId(path.ClassId);
            if (cls == null) return false;
            return CurrentLevel(pawn, cls) >= RequiredLevelForNextStage(path.Stage);
        }

        public static bool TryAdvanceStage(Pawn pawn, string profileId)
        {
            if (pawn == null || pawn.Dead || !IsCustomProfileId(profileId)) return false;
            if (!ClassIdentity.TryGetState(pawn, out var state)) return false;
            var path = state.Find(profileId);
            if (path == null || !CanAdvanceStage(pawn, path)) return false;
            var profile = Profile(profileId);
            var cls = FindClassByProfileId(profileId);
            if (profile == null || cls == null) return false;

            InitiationStage expected = path.Stage;
            InitiationStage next = (InitiationStage)((int)expected + 1);
            string trialId = profileId + ".stage." + next;
            path.RecordCompletedTrial(trialId);
            if (!state.TryAdvanceAfterTrial(profileId, expected, trialId)) return false;

            if (cls.isMage)
            {
                var magic = pawn.GetCompAbilityUserMagic();
                if (magic?.MagicData != null)
                {
                    var powers = ResolveMagicPowers(magic.MagicData, cls);
                    foreach (var spell in profile.spells.Where(s => s?.ability != null && s.stage == next))
                    {
                        var owner = powers.FirstOrDefault(p => p.TMabilityDefs.Contains(spell.ability));
                        if (owner != null) owner.learned = true;
                    }
                    ClassSpellAccess.RestoreLearned(magic);
                }
            }
            if (cls.isFighter)
            {
                var might = pawn.GetCompAbilityUserMight();
                if (might?.MightData != null)
                {
                    var powers = ResolveMightPowers(might.MightData, cls);
                    foreach (var spell in profile.spells.Where(s => s?.ability != null && s.stage == next))
                    {
                        var owner = powers.FirstOrDefault(p => p.TMabilityDefs.Contains(spell.ability));
                        if (owner != null) owner.learned = true;
                    }
                    RestoreMightRuntime(might);
                }
            }

            ClassIdentity.Component(pawn)?.SynchronizeHealthDisplay();
            return true;
        }

        public static bool TryGrantStartingFoundation(Pawn pawn, TraitDef requested)
        {
            var comp = ClassIdentity.Component(pawn);
            if (comp == null || comp.State != null || requested == null || pawn.Dead || pawn.Destroyed
                || pawn.story?.traits == null || pawn.health == null || pawn.needs == null
                || ClassEnrollment.HasChosenClass(pawn) || !ClassEnrollment.HasNoPriorOwnership(pawn))
                return false;

            var cls = FindClassByTrait(requested);
            var profile = ProfileForTrait(requested);
            if (cls == null || profile == null) return false;

            Vocation vocation = cls.isMage && cls.isFighter
                ? Vocation.WarriorMage
                : cls.isMage ? Vocation.Mage : Vocation.Warrior;
            var vocationTrait = DefDatabase<TraitDef>.GetNamedSilentFail("TM_Vocation" + vocation);
            if (vocationTrait == null) return false;

            Utils.TM_PawnTracker.EnsureClassComps(pawn);
            var magic = cls.isMage ? pawn.GetCompAbilityUserMagic() : null;
            var might = cls.isFighter ? pawn.GetCompAbilityUserMight() : null;
            if ((cls.isMage && magic == null) || (cls.isFighter && might == null)) return false;

            if (!comp.BeginNewProgression(vocation)) return false;
            if (!comp.State.TryAddFoundation(profile.profileId, profile.domain)) return false;

            if (cls.isMage)
            {
                var data = new MagicData(magic) { MagicUserXP = 0 };
                magic.customClass = cls;
                magic.AttachStartingData(data);
                var powers = ResolveMagicPowers(data, cls);
                foreach (var spell in profile.spells.Where(s => s?.ability != null && s.stage == InitiationStage.Foundation))
                {
                    var owner = powers.FirstOrDefault(p => p.TMabilityDefs.Contains(spell.ability));
                    if (owner != null) owner.learned = true;
                }
                magic.magicPowersInitialized = true;
            }
            if (cls.isFighter)
            {
                might.customClass = cls;
                var data = might.MightData;
                data.MightUserXP = 0;
                var powers = ResolveMightPowers(data, cls);
                foreach (var spell in profile.spells.Where(s => s?.ability != null && s.stage == InitiationStage.Foundation))
                {
                    var owner = powers.FirstOrDefault(p => p.TMabilityDefs.Contains(spell.ability));
                    if (owner != null) owner.learned = true;
                }
                might.mightPowersInitialized = true;
            }

            ClassEnrollment.ConsumePotentials(pawn);
            if (!pawn.story.traits.HasTrait(vocationTrait))
                pawn.story.traits.GainTrait(new Trait(vocationTrait));

            Utils.TM_PawnTracker.ResolveComps(pawn);
            if (cls.isMage)
            {
                magic.RecoverMissingProgression();
                ClassSpellAccess.RestoreLearned(magic);
                Compatibility.TM_LegacyRecovery.RestoreNeed(pawn, TorannMagicDefOf.TM_MagicUserHD, TorannMagicDefOf.TM_Mana);
            }
            if (cls.isFighter)
            {
                might.RecoverMissingProgression();
                RestoreMightRuntime(might);
                Compatibility.TM_LegacyRecovery.RestoreNeed(pawn, TorannMagicDefOf.TM_MightUserHD, TorannMagicDefOf.TM_Stamina);
            }

            comp.SynchronizeHealthDisplay();
            return true;
        }

        internal static bool TryImportLegacy(Pawn pawn, CompClassProgression comp)
        {
            if (pawn?.story?.traits == null || comp == null || comp.State != null) return false;
            var traits = pawn.story.traits.allTraits;
            var customTraits = traits.Where(t => t != null && !t.Suppressed && FindClassByTrait(t.def) != null).Take(2).ToList();
            if (customTraits.Count != 1) return false;

            // Do not hijack pawns that also have built-in RWoM class traits.
            var sourceTrait = customTraits[0];
            if (traits.Any(t => t != null && t != sourceTrait &&
                (TM_ClassGroups.MagicEntriesField.Any(e => e.trait == t.def.defName)
                 || TM_ClassGroups.MightEntriesField.Any(e => e.trait == t.def.defName)
                 || (TM_ClassUtility.CustomClasses?.Any(c => c?.classTrait == t.def) ?? false))))
                return false;

            var cls = FindClassByTrait(sourceTrait.def);
            var profile = ProfileForTrait(sourceTrait.def);
            if (cls == null || profile == null) return false;

            var magic = cls.isMage ? pawn.GetCompAbilityUserMagic()?.ExistingMagicData : null;
            var might = cls.isFighter ? pawn.GetCompAbilityUserMight()?.ExistingMightData : null;
            if ((cls.isMage && magic == null) || (cls.isFighter && might == null)) return false;

            Vocation vocation = cls.isMage && cls.isFighter
                ? Vocation.WarriorMage
                : cls.isMage ? Vocation.Mage : Vocation.Warrior;

            InitiationStage earned = DetermineImportedStage(profile, cls, magic, might);
            if (!comp.BeginNewProgression(vocation)) return false;
            if (!comp.State.TryAddFoundation(profile.profileId, profile.domain)) return false;
            var path = comp.State.Find(profile.profileId);
            path.ImportLegacyStage(sourceTrait.def.defName, earned);
            if (cls.isFighter) path.ImportedMartialStage = earned;
            return true;
        }

        private static InitiationStage DetermineImportedStage(ClassDisciplineDef profile, TM_CustomClass cls, MagicData magic, MightData might)
        {
            var magicPowers = cls.isMage ? ResolveMagicPowers(magic, cls) : null;
            var mightPowers = cls.isFighter ? ResolveMightPowers(might, cls) : null;

            bool HasLearned(TMAbilityDef ab)
                => (magicPowers != null && magicPowers.Any(p => p.learned && p.TMabilityDefs.Contains(ab)))
                || (mightPowers != null && mightPowers.Any(p => p.learned && p.TMabilityDefs.Contains(ab)));

            foreach (var stage in new[] { InitiationStage.Ascended, InitiationStage.Master, InitiationStage.Adept })
            {
                var tier = profile.spells.Where(s => s?.ability != null && s.stage == stage).ToList();
                if (tier.Count > 0 && tier.Any(s => HasLearned(s.ability)))
                    return stage;
            }
            return InitiationStage.Foundation;
        }

        public static bool CanLearnCustomPower(Pawn pawn, ClassProgressionState state, MagicPower power, out bool handled)
        {
            handled = false;
            if (pawn == null || state == null || power?.TMabilityDefs == null) return true;
            foreach (var path in state.Disciplines)
            {
                if (path == null || !IsCustomProfileId(path.ClassId)) continue;
                var profile = Profile(path.ClassId);
                if (profile?.spells == null) continue;
                foreach (var spell in profile.spells)
                {
                    if (spell?.ability == null || !power.TMabilityDefs.Contains(spell.ability)) continue;
                    handled = true;
                    if (path.Stage >= spell.stage) return true;
                }
            }
            return !handled;
        }
    }
}
