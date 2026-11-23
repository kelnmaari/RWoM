using HarmonyLib;
using TorannMagic.Core;
using Verse;

namespace TorannMagic.Integrations
{
    [StaticConstructorOnStartup]
    public static class IntegrationStartup
    {
        static IntegrationStartup()
        {
            // The probe only inspects actual pawn job/verb types, so no optional
            // VEF/VPE assembly resolution is needed even with those mods absent.
            CastOwnership.Register("rwom.integrations.vef", VefCastOwnership.IsCasting);
            var harmony = new Harmony("huginn.rwom.integrations");
            harmony.PatchAll(typeof(IntegrationStartup).Assembly);
            ColonyManagerAdapter.Install(harmony);
            SmithingAdapter.Install(harmony);
            SpiritPersonaRethemed.Install(harmony);
            SpiritGlanceRethemed.Install(harmony);
            CombatExtendedTechnoWeapon.Install(harmony);
            CombatExtendedWeaponSpecialization.InstallAccuracy(harmony);
            CombatExtendedSoldierFire.Install(harmony);
            CombatExtendedProjectileLineage.Install(harmony);
            CombatExtendedMagicalShield.Install(harmony);
            CombatExtendedElementalShot.Install(harmony);
            CombatExtendedBallisticTechniques.Install(harmony);
            CombatExtendedMagicWeapons.Install(harmony);
            CombatExtendedGolemArmor.Install();
            CombatExtendedReflection.Install(harmony);
        }
    }
}
