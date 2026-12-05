using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using TorannMagic.Compatibility;
using TorannMagic.GrimoireEditing;
using Verse;

namespace TorannMagic.ClassProgression
{
    // Scales newly generated non-player Beta mages and fighters to match the
    // player colony's highest progression stage (with weighted variety and
    // pawn combatPower bounds) so mid/late-game Beta raids stay challenging.
    public static class RaiderBetaScaling
    {
        public static InitiationStage HighestColonyStage()
        {
            if (Current.ProgramState != ProgramState.Playing) return InitiationStage.Foundation;
            InitiationStage highest = InitiationStage.Foundation;
            try
            {
                var colonists = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists;
                if (colonists == null) return highest;
                foreach (var colonist in colonists)
                {
                    var stage = StageOf(colonist);
                    if (stage > highest) highest = stage;
                    if (highest == InitiationStage.Ascended) return highest;
                }
            }
            catch
            {
                // Headless or early map-generation contexts may not have PawnsFinder initialized.
            }
            return highest;
        }

        internal static InitiationStage StageOf(Pawn pawn)
        {
            if (pawn == null || pawn.Dead) return InitiationStage.Foundation;
            if (ClassIdentity.TryGetState(pawn, out var state))
            {
                InitiationStage best = InitiationStage.Foundation;
                foreach (var d in state.Disciplines)
                {
                    if (d != null && d.Stage > best) best = d.Stage;
                }
                return best;
            }
            int magicLvl = pawn.GetCompAbilityUserMagic()?.ExistingMagicData?.MagicUserLevel ?? 0;
            int mightLvl = pawn.GetCompAbilityUserMight()?.ExistingMightData?.MightUserLevel ?? 0;
            int lvl = Math.Max(magicLvl, mightLvl);
            if (lvl >= 20) return InitiationStage.Ascended;
            if (lvl >= 12) return InitiationStage.Master;
            if (lvl >= 5) return InitiationStage.Adept;
            return InitiationStage.Foundation;
        }

        internal static InitiationStage RollTargetStage(InitiationStage colonyMax, float combatPower, float roll01)
        {
            if (colonyMax <= InitiationStage.Foundation) return InitiationStage.Foundation;

            InitiationStage rolled;
            switch (colonyMax)
            {
                case InitiationStage.Adept:
                    rolled = roll01 < 0.45f ? InitiationStage.Foundation : InitiationStage.Adept;
                    break;
                case InitiationStage.Master:
                    rolled = roll01 < 0.20f ? InitiationStage.Foundation
                        : roll01 < 0.65f ? InitiationStage.Adept
                        : InitiationStage.Master;
                    break;
                default: // Ascended
                    rolled = roll01 < 0.10f ? InitiationStage.Foundation
                        : roll01 < 0.40f ? InitiationStage.Adept
                        : roll01 < 0.75f ? InitiationStage.Master
                        : InitiationStage.Ascended;
                    break;
            }

            // Elite pawn kinds get a slight upward nudge (capped at colonyMax);
            // very weak pawn kinds cap at Adept.
            if (combatPower >= 120f && rolled < colonyMax)
                rolled = (InitiationStage)((int)rolled + 1);
            else if (combatPower > 0f && combatPower <= 45f && rolled > InitiationStage.Adept)
                rolled = InitiationStage.Adept;

            return rolled;
        }

        public static void ApplyIfEligible(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed || Scribe.mode != LoadSaveMode.Inactive) return;
            if (!ClassProgressionFeature.Enabled || Current.ProgramState != ProgramState.Playing) return;
            if (pawn.Faction == Faction.OfPlayer) return;
            if (!ClassIdentity.TryGetState(pawn, out var state) || state.Disciplines.Count == 0) return;

            var colonyMax = HighestColonyStage();
            if (colonyMax <= InitiationStage.Foundation) return;

            float combatPower = pawn.kindDef?.combatPower ?? 75f;
            var targetStage = RollTargetStage(colonyMax, combatPower, Rand.Value);
            ApplyToStage(pawn, targetStage);
        }

        internal static void ApplyToStage(Pawn pawn, InitiationStage targetStage)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed) return;
            if (!ClassIdentity.TryGetState(pawn, out var state) || state.Disciplines.Count == 0) return;

            int targetLevel = LevelForStage(targetStage);
            var magic = pawn.GetCompAbilityUserMagic();
            var might = pawn.GetCompAbilityUserMight();

            if ((state.Vocation & Vocation.Mage) != 0 && magic?.ExistingMagicData != null)
                magic.ExistingMagicData.MagicUserLevel = Math.Max(magic.ExistingMagicData.MagicUserLevel, targetLevel);
            if ((state.Vocation & Vocation.Warrior) != 0 && might?.ExistingMightData != null)
                might.ExistingMightData.MightUserLevel = Math.Max(might.ExistingMightData.MightUserLevel, targetStage == InitiationStage.Ascended ? Math.Max(targetLevel, 30) : targetLevel);

            if (targetStage <= InitiationStage.Foundation) return;

            foreach (var path in state.Disciplines.ToList())
            {
                if (path == null || path.ClassId == "rwom.wanderer") continue;
                AdvanceDiscipline(pawn, path, targetStage);
            }

            InvestSkillRanks(pawn, state, targetStage);

            if ((state.Vocation & Vocation.Mage) != 0 && magic?.ExistingMagicData != null)
                ClassSpellAccess.RestoreLearned(magic);
            if ((state.Vocation & Vocation.Warrior) != 0 && might?.ExistingMightData != null)
                TM_ClassState.RestoreCurrentMightRuntime(might);

            ClassIdentity.Component(pawn)?.SynchronizeHealthDisplay();
        }

        private static int LevelForStage(InitiationStage stage)
        {
            switch (stage)
            {
                case InitiationStage.Adept: return Rand.RangeInclusive(6, 10);
                case InitiationStage.Master: return Rand.RangeInclusive(14, 19);
                case InitiationStage.Ascended: return Rand.RangeInclusive(22, 30);
                default: return Rand.RangeInclusive(1, 3);
            }
        }

        private static void AdvanceDiscipline(Pawn pawn, DisciplineProgress path, InitiationStage targetStage)
        {
            if (CustomClassProgression.IsCustomProfileId(path.ClassId))
            {
                while (path.Stage < targetStage && CustomClassProgression.TryAdvanceStage(pawn, path.ClassId)) { }
                return;
            }

            if (path.Domain == DisciplineDomain.Magic)
            {
                if (path.Stage == InitiationStage.Foundation && targetStage >= InitiationStage.Adept)
                    GrimoireStageEditor.AdvanceMagic(pawn, path.ClassId, InitiationStage.Foundation, true, out _);
                if (path.Stage == InitiationStage.Adept && targetStage >= InitiationStage.Master)
                    GrimoireStageEditor.AdvanceMagic(pawn, path.ClassId, InitiationStage.Adept, true, out _);
                if (path.Stage == InitiationStage.Master && targetStage >= InitiationStage.Ascended)
                    GrimoireStageEditor.AscendMagic(pawn, path.ClassId, true, out _);
                return;
            }

            if (path.Domain == DisciplineDomain.Might)
            {
                if (GrimoireMartialEditor.NeedsSchool(pawn))
                {
                    var schools = GrimoireMartialEditor.Schools.ToList();
                    if (schools.Count > 0)
                        GrimoireMartialEditor.SelectSchool(pawn, schools[Rand.Range(0, schools.Count)], out _);
                }
                while (path.Stage < targetStage)
                {
                    var expected = path.Stage;
                    var choices = GrimoireMartialEditor.Choices(pawn, path.ClassId, expected);
                    if (choices == null || choices.Count == 0) break;
                    var pick = choices[Rand.Range(0, choices.Count)];
                    if (!GrimoireMartialEditor.Advance(pawn, path.ClassId, expected, pick.Id, true, out _)) break;
                }
            }
        }

        private static void InvestSkillRanks(Pawn pawn, ClassProgressionState state, InitiationStage targetStage)
        {
            int maxRank = targetStage == InitiationStage.Ascended ? 2
                : targetStage == InitiationStage.Master ? 1
                : 0;
            if (maxRank <= 0) return;

            if ((state.Vocation & Vocation.Mage) != 0)
            {
                var magic = pawn.GetCompAbilityUserMagic();
                var data = magic?.ExistingMagicData;
                if (data != null)
                {
                    foreach (var power in ClassSpellAccess.ClassPowers(pawn, data))
                    {
                        if (power?.learned != true || power.TMabilityDefs == null || power.TMabilityDefs.Count <= 1) continue;
                        int cap = Math.Min(maxRank, power.TMabilityDefs.Count - 1);
                        if (power.level < cap) power.level = Rand.RangeInclusive(1, cap);
                    }
                }
            }
            if ((state.Vocation & Vocation.Warrior) != 0)
            {
                var might = pawn.GetCompAbilityUserMight();
                var data = might?.ExistingMightData;
                if (data != null)
                {
                    foreach (var power in data.AllMightPowers)
                    {
                        if (power?.learned != true || power.TMabilityDefs == null || power.TMabilityDefs.Count <= 1) continue;
                        int cap = Math.Min(maxRank, power.TMabilityDefs.Count - 1);
                        if (power.level < cap) power.level = Rand.RangeInclusive(1, cap);
                    }
                }
            }
        }
    }
}
