using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace TorannMagic.ClassProgression
{
    internal static class PortableClassPassives
    {
        private static string Id(TMAbilityDef ability) =>
            (ability == TorannMagicDefOf.TM_TechnoBit ? "M/" : "W/") + ability.defName;

        internal static bool Has(Pawn pawn, TMAbilityDef ability)
        {
            var path = WandererLessons.Path(pawn);
            return ability != null && path?.Lessons?.Learned.Contains(Id(ability)) == true;
        }

        internal static IEnumerable<TMAbilityDef> Learned(Pawn pawn)
        {
            foreach (var ability in new[] { TorannMagicDefOf.TM_TechnoBit, TorannMagicDefOf.TM_RangerTraining, TorannMagicDefOf.TM_Shroud })
                if (Has(pawn, ability)) yield return ability;
        }

        private static bool CanLearn(Pawn pawn, TMAbilityDef ability)
        {
            var path = WandererLessons.Path(pawn);
            if (path == null || ability == null || Has(pawn, ability)) return false;
            return ability == TorannMagicDefOf.TM_TechnoBit
                ? (path.Domain & DisciplineDomain.Magic) != 0 && TorannMagicDefOf.TM_TechnoBitHD != null
                : (path.Domain & DisciplineDomain.Might) != 0 &&
                    (ability == TorannMagicDefOf.TM_RangerTraining || ability == TorannMagicDefOf.TM_Shroud && TorannMagicDefOf.TM_HateHD != null);
        }

        internal static IEnumerable<TMAbilityDef> FromCorpse(Pawn recipient, Pawn donor, bool magic)
        {
            if (magic)
            {
                var bit = TorannMagicDefOf.TM_TechnoBit;
                if (CanLearn(recipient, bit) && donor.GetCompAbilityUserMagic()?.LearnedTechnomancerAbility(bit) == true)
                    yield return bit;
                yield break;
            }
            var data = donor.GetCompAbilityUserMight()?.ExistingMightData;
            if (data == null) yield break;
            var ranger = TorannMagicDefOf.TM_RangerTraining;
            var shroud = TorannMagicDefOf.TM_Shroud;
            if (CanLearn(recipient, ranger) && data.MightPowersR.Any(power => power.learned && power.GetAbilityDef(0) == ranger))
                yield return ranger;
            if (CanLearn(recipient, shroud) && data.MightPowersDK.Any(power => power.learned && power.GetAbilityDef(0) == shroud))
                yield return shroud;
        }

        internal static bool Learn(Pawn pawn, TMAbilityDef ability)
        {
            if (!CanLearn(pawn, ability)) return false;
            if (ability == TorannMagicDefOf.TM_TechnoBit)
            {
                var owner = pawn.GetCompAbilityUserMagic()?.MagicData?.MagicPowersT.FirstOrDefault(
                    power => power.GetAbilityDef(0) == ability);
                if (owner == null) return false;
                owner.learned = true;
            }
            else
            {
                var data = pawn.GetCompAbilityUserMight()?.MightData;
                var powers = ability == TorannMagicDefOf.TM_Shroud ? data?.MightPowersDK : data?.MightPowersR;
                var owner = powers?.FirstOrDefault(power => power.GetAbilityDef(0) == ability);
                if (owner == null) return false;
                owner.learned = true;
            }
            WandererLessons.Path(pawn).EnsureLessons().RecordPassive(Id(ability));
            return true;
        }

        internal static void ReadMatchingBook(Pawn pawn, ThingDef book)
        {
            var tech = ClassIdentity.Profile("rwom.technomancer");
            TMAbilityDef ability = null;
            if (book == tech?.adeptBook || book == tech?.masterBook || book.defName == "BookOfMagitech")
                ability = TorannMagicDefOf.TM_TechnoBit;
            else if (book.defName == "BookOfRanger") ability = TorannMagicDefOf.TM_RangerTraining;
            else if (book.defName == "BookOfDeathKnight") ability = TorannMagicDefOf.TM_Shroud;
            if (CanLearn(pawn, ability) && Rand.Chance(.25f) && Learn(pawn, ability))
                Notify(pawn, ability);
        }

        internal static void Restore(Pawn pawn)
        {
            var path = WandererLessons.Path(pawn);
            if (path?.Lessons == null || pawn.Dead) return;
            if (Has(pawn, TorannMagicDefOf.TM_Shroud) && TorannMagicDefOf.TM_HateHD != null && TM_Calc.GetHateHediff(pawn) == null)
                pawn.health.AddHediff(TorannMagicDefOf.TM_HateHD);
            if (Has(pawn, TorannMagicDefOf.TM_TechnoBit) && TorannMagicDefOf.TM_TechnoBitHD != null
                && !pawn.health.hediffSet.HasHediff(TorannMagicDefOf.TM_TechnoBitHD))
                pawn.health.AddHediff(TorannMagicDefOf.TM_TechnoBitHD);
        }

        internal static void Notify(Pawn pawn, TMAbilityDef ability)
        {
            Restore(pawn);
            Messages.Message("TM_CorpseChildLearnedPassive".Translate(ability.LabelCap), pawn, MessageTypeDefOf.PositiveEvent, false);
        }
    }
}
