#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
namespace TorannMagic.Reforge
{
    /// <summary>Immutable identity view of a committed career; never an enrollment request.</summary>
    public sealed class CareerProviderBinding
    {
        public int Schema { get; }
        public string LineageId { get; }
        public string RegistrationId { get; }
        public string FamilyId { get; }
        public string ProviderId { get; }
        public string ProviderVersion { get; }
        public bool IsValid { get; }
        internal CareerProviderBinding(int schema, string lineage, string registration, string family, string provider, string version, bool valid)
        { Schema = schema; LineageId = lineage; RegistrationId = registration; FamilyId = family; ProviderId = provider; ProviderVersion = version; IsValid = valid; }
    }

    // Serialization is kept off the public immutable view.
    internal sealed class SavedCareerProviderBinding : IExposable
    {
        int schema = 1;
        string lineageId, registrationId, familyId, providerId, providerVersion;
        bool invalid;
        public SavedCareerProviderBinding() { }
        static bool Identity(string value) => !string.IsNullOrWhiteSpace(value) && value == value.Trim() && !value.Any(char.IsControl);
        internal bool IsValid => !invalid && schema == 1 && Identity(lineageId) && Identity(registrationId)
            && Identity(familyId) && Identity(providerId) && Identity(providerVersion);
        internal CareerProviderBinding View => new CareerProviderBinding(schema, lineageId, registrationId, familyId, providerId, providerVersion, IsValid);
        internal static SavedCareerProviderBinding Create(CareerResolution resolution, string lineage)
        {
            if (resolution == null || resolution.Owner != CareerOwner.Reforge || resolution.Reason != CareerResolutionReason.Ready)
                throw new ArgumentException("A ready Reforge resolution is required", nameof(resolution));
            var result = new SavedCareerProviderBinding { lineageId = lineage, registrationId = resolution.RegistrationId,
                familyId = resolution.FamilyId, providerId = resolution.ProviderId, providerVersion = resolution.ProviderVersion };
            if (!result.IsValid) throw new ArgumentException("Explicit stable binding identities required");
            return result;
        }
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid, "invalid");
            ReforgeScalar.Look(ref schema, "schema", 0, ref invalid);
            ReforgeScalar.Text(ref lineageId, "lineageId", false, ref invalid);
            ReforgeScalar.Text(ref registrationId, "registrationId", false, ref invalid);
            ReforgeScalar.Text(ref familyId, "familyId", false, ref invalid);
            ReforgeScalar.Text(ref providerId, "providerId", false, ref invalid);
            ReforgeScalar.Text(ref providerVersion, "providerVersion", false, ref invalid);
            if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit) invalid |= !IsValid;
        }
    }

    public enum CareerAuthorityReason
    {
        Ready, Unenrolled, Unbound, InvalidArchive, MissingRegistry, ClassicMode, InvalidMode,
        InvalidQuery, UnknownSelector, ConflictingFamilies, MissingProvider, Pending, Unvalidated,
        RegistrationException, FamilyMismatch, RegistrationMismatch, ProviderMismatch, ProviderVersionMismatch, ProductionContextUnavailable
    }
    public sealed class CareerAuthorityDecision
    {
        public CareerOwner Owner { get; }
        public CareerAuthorityReason Reason { get; }
        public string LineageId { get; }
        public string RegistrationId { get; }
        public string FamilyId { get; }
        public string ProviderId { get; }
        public string ProviderVersion { get; }
        internal CareerAuthorityDecision(CareerOwner owner, CareerAuthorityReason reason, CareerProviderBinding binding = null)
        {
            Owner = owner; Reason = reason;
            LineageId = binding?.LineageId; RegistrationId = binding?.RegistrationId; FamilyId = binding?.FamilyId;
            ProviderId = owner == CareerOwner.Classic ? CareerRegistry.ClassicCompatibilityProviderId : owner == CareerOwner.Reforge ? binding.ProviderId : null;
            ProviderVersion = owner == CareerOwner.Reforge ? binding.ProviderVersion : null;
        }
    }
    /// <summary>Pure authority check. Callers must supply the actual immutable process mode.
    /// This boundary neither enrolls pawns nor authorizes a gameplay campaign manifest.</summary>
    public static class CareerAuthority
    {
        public static CareerAuthorityDecision Resolve(PawnCareerArchive archive, CareerRegistry registry, string processMode, IEnumerable<CareerSelector> selectors)
        {
            if (archive == null) return new CareerAuthorityDecision(CareerOwner.Classic, CareerAuthorityReason.Unenrolled);
            if (!archive.IsValid) return new CareerAuthorityDecision(CareerOwner.Suspended, CareerAuthorityReason.InvalidArchive);
            var binding = archive.Binding;
            if (binding == null) return new CareerAuthorityDecision(CareerOwner.Classic, CareerAuthorityReason.Unbound);
            if (ProductionCareers.IsProductionBinding(archive) && !ProductionCareers.CurrentEvidence(archive, registry, processMode, out _))
                return Refuse(CareerAuthorityReason.ProductionContextUnavailable, binding);
            if (processMode != "Reforge") return Refuse(processMode == "Classic" ? CareerAuthorityReason.ClassicMode : CareerAuthorityReason.InvalidMode, binding);
            if (registry == null) return Refuse(CareerAuthorityReason.MissingRegistry, binding);
            var result = registry.Resolve(processMode, selectors);
            if (result.Owner != CareerOwner.Reforge)
            {
                switch (result.Reason)
                {
                    case CareerResolutionReason.InvalidQuery: return Refuse(CareerAuthorityReason.InvalidQuery, binding);
                    case CareerResolutionReason.UnknownSelector: return Refuse(CareerAuthorityReason.UnknownSelector, binding);
                    case CareerResolutionReason.ConflictingFamilies: return Refuse(CareerAuthorityReason.ConflictingFamilies, binding);
                    case CareerResolutionReason.MissingProvider: return Refuse(CareerAuthorityReason.MissingProvider, binding);
                    case CareerResolutionReason.Pending: return Refuse(CareerAuthorityReason.Pending, binding);
                    case CareerResolutionReason.Unvalidated: return Refuse(CareerAuthorityReason.Unvalidated, binding);
                    case CareerResolutionReason.RegistrationException: return Refuse(CareerAuthorityReason.RegistrationException, binding);
                    default: return Refuse(CareerAuthorityReason.InvalidMode, binding);
                }
            }
            if (result.FamilyId != binding.FamilyId) return Refuse(CareerAuthorityReason.FamilyMismatch, binding);
            if (result.RegistrationId != binding.RegistrationId) return Refuse(CareerAuthorityReason.RegistrationMismatch, binding);
            if (result.ProviderId != binding.ProviderId) return Refuse(CareerAuthorityReason.ProviderMismatch, binding);
            if (result.ProviderVersion != binding.ProviderVersion) return Refuse(CareerAuthorityReason.ProviderVersionMismatch, binding);
            return new CareerAuthorityDecision(CareerOwner.Reforge, CareerAuthorityReason.Ready, binding);
        }
        static CareerAuthorityDecision Refuse(CareerAuthorityReason reason, CareerProviderBinding binding) => new CareerAuthorityDecision(CareerOwner.Suspended, reason, binding);
    }
}
#endif
