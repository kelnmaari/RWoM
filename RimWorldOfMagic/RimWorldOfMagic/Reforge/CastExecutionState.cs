#if RW17
using Verse;
namespace TorannMagic.Reforge
{
    internal enum CastExecutionStatus { Executing = 1, Completed = 2, Faulted = 3 }
    // A single authored ability receipt; native Need_Mana independently saves the amount.
    internal sealed class CastExecutionState : IExposable
    {
        int schema = 1, lastTick, cooldownUntil, status;
        long sequence;
        string lineageId, registrationId, familyId, providerId, providerVersion, abilityId;
        bool invalid;
        public CastExecutionState() { }
        internal int CooldownUntil => cooldownUntil;
        internal long Sequence => sequence;
        internal CastExecutionStatus Status => (CastExecutionStatus)status;
        internal string FaultDiagnostic { get; private set; }
        internal bool Matches(CareerProviderBinding binding) => Matches(binding, ClosedCastPolicy.Firebreak);
        internal bool Matches(CareerProviderBinding binding, string expectedAbility) => ClosedCastPolicy.TryGet(expectedAbility, out _, out int cooldown)
            && !invalid && schema == 1 && binding != null && binding.IsValid
            && lineageId == binding.LineageId && registrationId == binding.RegistrationId && familyId == binding.FamilyId
            && providerId == binding.ProviderId && providerVersion == binding.ProviderVersion && abilityId == expectedAbility
            && sequence > 0 && lastTick >= 0 && lastTick <= int.MaxValue - cooldown && cooldownUntil == lastTick + cooldown
            && status >= 1 && status <= 3;
        internal bool Allows(CareerProviderBinding binding, long next, int tick)
            => Allows(binding, ClosedCastPolicy.Firebreak, next, tick);
        internal bool Allows(CareerProviderBinding binding, string expectedAbility, long next, int tick)
            => Matches(binding, expectedAbility) && sequence < long.MaxValue && next == sequence + 1 && tick >= lastTick && tick >= cooldownUntil;
        internal static CastExecutionState Begin(CareerProviderBinding binding, long sequence, int tick)
            => Begin(binding, ClosedCastPolicy.Firebreak, sequence, tick);
        internal static CastExecutionState Begin(CareerProviderBinding binding, string expectedAbility, long sequence, int tick)
        {
            if (!ClosedCastPolicy.TryGet(expectedAbility, out _, out int cooldown) || sequence <= 0 || tick < 0 || tick > int.MaxValue - cooldown)
                throw new System.InvalidOperationException("Invalid authored cast");
            return new CastExecutionState { lineageId = binding.LineageId, registrationId = binding.RegistrationId, familyId = binding.FamilyId,
                providerId = binding.ProviderId, providerVersion = binding.ProviderVersion, abilityId = expectedAbility,
                sequence = sequence, lastTick = tick, cooldownUntil = tick + cooldown, status = 1 };
        }
        internal void Finish(bool success, string diagnostic = null)
        {
            if (status != 1) return;
            status = success ? 2 : 3;
            FaultDiagnostic = diagnostic == null || diagnostic.Length <= 4096 ? diagnostic : diagnostic.Substring(0, 4096);
        }
        internal void BeginNext(long next, int tick) => BeginNext(ClosedCastPolicy.Firebreak, next, tick);
        internal void BeginNext(string expectedAbility, long next, int tick)
        {
            if (abilityId != expectedAbility || !ClosedCastPolicy.TryGet(expectedAbility, out _, out int cooldown)
                || next <= 0 || tick < 0 || tick > int.MaxValue - cooldown)
                throw new System.InvalidOperationException("Invalid authored cast");
            sequence = next; lastTick = tick; cooldownUntil = tick + cooldown; status = 1; FaultDiagnostic = null;
        }
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid, "invalid");
            ReforgeScalar.Look(ref schema, "schema", 0, ref invalid);
            ReforgeScalar.Look(ref sequence, "sequence", -1L, ref invalid);
            ReforgeScalar.Look(ref lastTick, "lastTick", -1, ref invalid);
            ReforgeScalar.Look(ref cooldownUntil, "cooldownUntil", -1, ref invalid);
            ReforgeScalar.Look(ref status, "status", 0, ref invalid);
            ReforgeScalar.Text(ref lineageId, "lineageId", false, ref invalid);
            ReforgeScalar.Text(ref registrationId, "registrationId", false, ref invalid);
            ReforgeScalar.Text(ref familyId, "familyId", false, ref invalid);
            ReforgeScalar.Text(ref providerId, "providerId", false, ref invalid);
            ReforgeScalar.Text(ref providerVersion, "providerVersion", false, ref invalid);
            ReforgeScalar.Text(ref abilityId, "abilityId", false, ref invalid);
        }
    }
}
#endif
