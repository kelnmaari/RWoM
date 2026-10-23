#if RW17
using System;
using System.Reflection;
using AbilityUser;
using HarmonyLib;
using Verse;

namespace TorannMagic.Reforge
{
    [HarmonyPatch]
    internal static class AshReaderShotReportPatch
    {
        private static readonly MethodInfo target = typeof(ShotReport).GetMethod(nameof(ShotReport.HitReportFor),
            BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Thing), typeof(Verb), typeof(LocalTargetInfo) }, null);
        private static readonly AccessTools.StructFieldRef<ShotReport, float> gas = GasAccessor();

        private static AccessTools.StructFieldRef<ShotReport, float> GasAccessor()
        {
            var field = typeof(ShotReport).GetField("factorFromCoveringGas", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (!typeof(ShotReport).IsValueType || field == null || field.FieldType != typeof(float) || !field.IsPrivate || field.IsStatic) return null;
            try { return AccessTools.StructFieldRefAccess<ShotReport, float>(field); }
            catch (Exception) { return null; }
        }

        private static bool Prepare() => target != null && target.ReturnType == typeof(ShotReport) && gas != null;
        private static MethodBase TargetMethod() => target;

        private static void Postfix(Thing caster, Verb verb, bool __runOriginal, ref ShotReport __result)
        {
            if (!__runOriginal || ProcessStartup.ActiveMode != "Reforge" || gas == null || gas(ref __result) != .7f
                || !(caster is Pawn pawn) || !ReferenceEquals(verb?.caster, pawn) || !(verb is Verb_LaunchProjectile)
                || verb is Verb_UseAbility || verb.IsMeleeAttack || verb.verbTracker == null || verb.EquipmentCompSource == null) return;
            var equipment = verb.EquipmentSource;
            if (equipment?.def?.IsRangedWeapon != true || pawn.equipment == null || !pawn.equipment.AllEquipmentListForReading.Contains(equipment)) return;
            if (AshReader.TryGetRank(pawn, out var rank)) gas(ref __result) = AshReader.AdjustGas(gas(ref __result), rank);
        }
    }
}
#endif
