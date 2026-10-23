#if RW17
using System;

namespace TorannMagic.Reforge
{
    internal enum PriestCoreKind { AdvancedHeal, HealingCircle, Purify }

    // A derived, unsaved descriptor. Only this closed factory authors costs and caps.
    // It conveys no provider authority, target eligibility, payment or useful-result claim.
    internal sealed class PriestCorePolicy
    {
        internal PriestCoreKind Kind { get; }
        internal float Scalar { get; }
        internal float ArcaneFactor { get; }
        internal float OrdinaryWoundMultiplier { get; }
        internal float ManaFraction { get; }
        internal int PreparationTicks { get; }
        internal int CooldownTicks { get; }
        internal float Range { get; }
        internal bool StrictDistance { get; }
        internal bool RequiresLineOfSight { get; }
        internal bool AllowsSelfSupport { get; }
        internal int PatientLimit { get; }
        internal int SharedInjuryOrSealLimit { get; }
        internal int InjuriesPerPartLimit { get; }
        internal int WoundsPerPatientPulseLimit { get; }
        internal int SharedPositiveOperationLimit { get; }
        internal float WoundHpPerOperation { get; }
        internal float WoundHpBudgetPerPatient { get; }
        internal float WoundSuccessChance { get; }
        internal float Radius { get; }
        internal int DurationTicks { get; }
        internal int ScheduledPulseCount { get; }
        internal int FirstPulseTick { get; }
        internal int PulseIntervalTicks { get; }
        internal int LastPulseTick { get; }

        private PriestCorePolicy(PriestCoreKind kind, float scalar, float hands, float arcane)
        {
            Kind = kind; Scalar = scalar; ArcaneFactor = arcane;
            OrdinaryWoundMultiplier = kind == PriestCoreKind.Purify ? 1f : hands;
            StrictDistance = true; AllowsSelfSupport = true;
            if (kind == PriestCoreKind.AdvancedHeal)
            {
                ManaFraction = .28f; PreparationTicks = 150; CooldownTicks = 480; Range = 25f;
                RequiresLineOfSight = false; PatientLimit = 1;
                SharedInjuryOrSealLimit = 7; InjuriesPerPartLimit = 5;
                WoundHpPerOperation = WoundHpBudgetPerPatient = 42f * scalar * hands;
            }
            else if (kind == PriestCoreKind.HealingCircle)
            {
                ManaFraction = .60f; PreparationTicks = 240; CooldownTicks = 3600; Range = 45f;
                RequiresLineOfSight = true; PatientLimit = 3; WoundsPerPatientPulseLimit = 4;
                WoundHpPerOperation = 18f * scalar * arcane * hands;
                WoundHpBudgetPerPatient = 36f * scalar * hands; // A never raises this ceiling.
                WoundSuccessChance = .80f; Radius = 7f; DurationTicks = 2460;
                ScheduledPulseCount = 9; FirstPulseTick = 0; PulseIntervalTicks = 300; LastPulseTick = 2400;
            }
            else
            {
                ManaFraction = .80f; PreparationTicks = 360; CooldownTicks = 36000; Range = 16f;
                RequiresLineOfSight = true; PatientLimit = 1; SharedPositiveOperationLimit = 2;
                // Purify's later lawful branch adapter uses Scalar/A, never Hands.
                // Scar/condition outcomes and bleeding seals are not natural wound HP.
            }
        }

        internal static PriestCorePolicy Create(PriestCoreKind kind, int coreRank, int tenderHandsRank, float arcaneFactor)
        {
            if ((kind != PriestCoreKind.AdvancedHeal && kind != PriestCoreKind.HealingCircle && kind != PriestCoreKind.Purify)
                || coreRank < 0 || coreRank > 3 || tenderHandsRank < 0 || tenderHandsRank > 5
                || !Finite(arcaneFactor) || arcaneFactor <= 0f) return null;
            float scalar = coreRank == 0 ? .30f : coreRank == 1 ? .60f : coreRank == 2 ? .80f : 1f;
            var descriptor = new PriestCorePolicy(kind, scalar, 1f + .02f * tenderHandsRank, arcaneFactor);
            return Finite(descriptor.WoundHpPerOperation) && Finite(descriptor.WoundHpBudgetPerPatient) ? descriptor : null;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
#endif
