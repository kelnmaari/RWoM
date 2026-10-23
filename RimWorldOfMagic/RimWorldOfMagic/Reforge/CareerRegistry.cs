#if RW17
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace TorannMagic.Reforge
{
    public enum CareerReadiness { Pending, Unvalidated, Ready }
    public enum CareerOwner { Classic, Reforge, Suspended }
    public enum CareerResolutionReason
    {
        Ready, ClassicMode, InvalidMode, InvalidQuery, UnknownSelector,
        ConflictingFamilies, MissingProvider, Pending, Unvalidated, RegistrationException
    }

    /// <summary>Exact authored identity; labels and custom indexes are deliberately absent.</summary>
    public sealed class CareerSelector : IEquatable<CareerSelector>
    {
        public string PackageId { get; }
        public string TraitDefName { get; }
        public int Degree { get; }
        public CareerSelector(string packageId, string traitDefName, int degree)
        {
            PackageId = Required(packageId, nameof(packageId)).ToLowerInvariant();
            TraitDefName = Required(traitDefName, nameof(traitDefName));
            Degree = degree;
        }
        internal static string Required(string value, string parameter)
        {
            if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Any(char.IsControl))
                throw new ArgumentException("A nonblank stable identifier without surrounding whitespace or control characters is required.", parameter);
            return value;
        }
        public bool Equals(CareerSelector other) => other != null && PackageId == other.PackageId
            && TraitDefName == other.TraitDefName && Degree == other.Degree;
        public override bool Equals(object obj) => Equals(obj as CareerSelector);
        public override int GetHashCode()
        {
            unchecked { return ((StringComparer.Ordinal.GetHashCode(PackageId) * 397)
                ^ StringComparer.Ordinal.GetHashCode(TraitDefName)) * 397 ^ Degree; }
        }
    }

    /// <summary>
    /// Immutable authored contract. Readiness and exception IDs are assertions supplied by a future
    /// trusted bootstrap, not proof of final loaded Defs, dependencies, or working gameplay hooks.
    /// All aliases for one family belong to this single descriptor.
    /// </summary>
    public sealed class CareerRegistration
    {
        public string RegistrationId { get; }
        public string FamilyId { get; }
        public ReadOnlyCollection<CareerSelector> Selectors { get; }
        public string ClassicProviderId { get; }
        public string ReforgeProviderId { get; }
        public string ReforgeProviderVersion { get; }
        public CareerReadiness Readiness { get; }
        public ReadOnlyCollection<string> Exceptions { get; }
        public CareerRegistration(string registrationId, string familyId, IEnumerable<CareerSelector> selectors,
            string classicProviderId, string reforgeProviderId, string reforgeProviderVersion,
            CareerReadiness readiness, IEnumerable<string> exceptions)
        {
            RegistrationId = CareerSelector.Required(registrationId, nameof(registrationId));
            FamilyId = CareerSelector.Required(familyId, nameof(familyId));
            ClassicProviderId = CareerSelector.Required(classicProviderId, nameof(classicProviderId));
            if (!Enum.IsDefined(typeof(CareerReadiness), readiness)) throw new ArgumentException("Invalid readiness.", nameof(readiness));
            if ((reforgeProviderId == null) != (reforgeProviderVersion == null)
                || (readiness == CareerReadiness.Ready && reforgeProviderId == null))
                throw new ArgumentException("A Reforge provider requires an explicit version; ready requires a provider.");
            ReforgeProviderId = reforgeProviderId == null ? null : CareerSelector.Required(reforgeProviderId, nameof(reforgeProviderId));
            ReforgeProviderVersion = reforgeProviderVersion == null ? null : CareerSelector.Required(reforgeProviderVersion, nameof(reforgeProviderVersion));
            Readiness = readiness;
            var aliases = selectors?.ToArray() ?? throw new ArgumentNullException(nameof(selectors));
            if (aliases.Length == 0 || aliases.Any(s => s == null) || aliases.Distinct().Count() != aliases.Length)
                throw new ArgumentException("At least one unique, nonnull selector is required.", nameof(selectors));
            Selectors = Array.AsReadOnly(aliases.OrderBy(s => s.PackageId, StringComparer.Ordinal)
                .ThenBy(s => s.TraitDefName, StringComparer.Ordinal).ThenBy(s => s.Degree).ToArray());
            var issues = exceptions?.ToArray() ?? throw new ArgumentNullException(nameof(exceptions));
            foreach (string issue in issues) CareerSelector.Required(issue, nameof(exceptions));
            Exceptions = Array.AsReadOnly(issues.Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToArray());
        }
    }

    /// <summary>A single owner decision; null family means no registered family was selected.</summary>
    public sealed class CareerResolution
    {
        public CareerOwner Owner { get; }
        public CareerResolutionReason Reason { get; }
        public string RegistrationId { get; }
        public string FamilyId { get; }
        public string ProviderId { get; }
        public string ProviderVersion { get; }
        internal CareerResolution(CareerOwner owner, CareerResolutionReason reason, CareerRegistration registration = null)
        {
            Owner = owner;
            Reason = reason;
            RegistrationId = registration?.RegistrationId;
            FamilyId = registration?.FamilyId;
            ProviderId = owner == CareerOwner.Suspended ? null : owner == CareerOwner.Reforge
                ? registration.ReforgeProviderId : registration?.ClassicProviderId ?? CareerRegistry.ClassicCompatibilityProviderId;
            ProviderVersion = owner == CareerOwner.Reforge ? registration.ReforgeProviderVersion : null;
        }
    }

    /// <summary>
    /// Pure immutable registry, with no global instance or automatic registrations. Snapshot order
    /// is suitable for future manifest input but is not a complete compatibility manifest/hash.
    /// </summary>
    public sealed class CareerRegistry
    {
        public const string ClassicCompatibilityProviderId = "Classic.Compatibility";
        readonly Dictionary<CareerSelector, CareerRegistration> bySelector = new Dictionary<CareerSelector, CareerRegistration>();
        public ReadOnlyCollection<CareerRegistration> Registrations { get; }
        public CareerRegistry(IEnumerable<CareerRegistration> registrations)
        {
            var entries = registrations?.ToArray() ?? throw new ArgumentNullException(nameof(registrations));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var families = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                if (entry == null || !ids.Add(entry.RegistrationId) || !families.Add(entry.FamilyId))
                    throw new ArgumentException("Duplicate registration or family, or null descriptor.", nameof(registrations));
                foreach (var selector in entry.Selectors)
                {
                    if (bySelector.ContainsKey(selector)) throw new ArgumentException("A selector has multiple registrations.", nameof(registrations));
                    bySelector.Add(selector, entry);
                }
            }
            Registrations = Array.AsReadOnly(entries.OrderBy(e => e.RegistrationId, StringComparer.Ordinal).ToArray());
        }

        public CareerResolution Resolve(string processMode, IEnumerable<CareerSelector> selectors)
        {
            if (processMode != "Classic" && processMode != "Reforge")
                return new CareerResolution(CareerOwner.Suspended, CareerResolutionReason.InvalidMode);
            var query = selectors?.ToArray();
            if (query == null || query.Length == 0 || query.Any(s => s == null))
                return new CareerResolution(CareerOwner.Suspended, CareerResolutionReason.InvalidQuery);
            var matches = new HashSet<CareerRegistration>();
            bool unknown = false;
            foreach (var selector in query)
            {
                if (bySelector.TryGetValue(selector, out var entry)) matches.Add(entry);
                else unknown = true;
            }
            // Evaluate the whole query before selecting any provider, independent of alias order.
            if (unknown) return new CareerResolution(CareerOwner.Classic, CareerResolutionReason.UnknownSelector);
            if (matches.Count != 1) return new CareerResolution(CareerOwner.Classic, CareerResolutionReason.ConflictingFamilies);
            var registration = matches.Single();
            if (processMode == "Classic") return new CareerResolution(CareerOwner.Classic, CareerResolutionReason.ClassicMode, registration);
            if (registration.Exceptions.Count != 0) return new CareerResolution(CareerOwner.Classic, CareerResolutionReason.RegistrationException, registration);
            if (registration.ReforgeProviderId == null) return new CareerResolution(CareerOwner.Classic, CareerResolutionReason.MissingProvider, registration);
            if (registration.Readiness != CareerReadiness.Ready)
                return new CareerResolution(CareerOwner.Classic, registration.Readiness == CareerReadiness.Pending
                    ? CareerResolutionReason.Pending : CareerResolutionReason.Unvalidated, registration);
            return new CareerResolution(CareerOwner.Reforge, CareerResolutionReason.Ready, registration);
        }
    }
}
#endif
