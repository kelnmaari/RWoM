#if RW17
using System;
using System.Globalization;
using System.Linq;
using System.Xml;
using Verse;

namespace TorannMagic.Reforge
{
    // Effect-local persisted identity, never installed upkeep or generation membership.
    // The bounded coordinator creates it before reserving an exact pending member.
    internal sealed class InnerFireRecipientDescriptor : IExposable
    {
        private const string Node = "TM_ReforgeInnerFireRecipient";
        private int schema = 1, invalid, core, passive, application, expiry;
        private long generation;
        private Pawn source, recipient;
        private string sourceId, recipientId, lineageId, registrationId, familyId, providerId, providerVersion;
        private bool ready = true;
        public InnerFireRecipientDescriptor() { }
        internal Pawn Source => source;
        internal long Generation => generation;
        internal int Core => core;
        internal int Passive => passive;
        internal int Application => application;
        internal bool Identity(string s, string r, long g) => Scalars && sourceId == s && recipientId == r && generation == g;
        internal bool BindingMatches(CareerProviderBinding binding) => binding != null && binding.IsValid
            && lineageId == binding.LineageId && registrationId == binding.RegistrationId && familyId == binding.FamilyId
            && providerId == binding.ProviderId && providerVersion == binding.ProviderVersion;
        internal static InnerFireRecipientDescriptor Disabled() => new InnerFireRecipientDescriptor { invalid = 1 };
        private int Duration => core < 2 ? 13000 : 33000;
        private bool Scalars => schema == 1 && invalid == 0 && generation > 0
            && InnerFireAuraStages.ValidRanks(core, passive) && application >= 0 && application <= int.MaxValue - Duration
            && expiry == application + Duration && familyId == "InnerFire"
            && new[] { sourceId, recipientId, lineageId, registrationId, providerId, providerVersion }.All(ProgressionLedger.Key);
        private bool References => source != null && recipient != null && !ReferenceEquals(source, recipient)
            && source.thingIDNumber > 0 && recipient.thingIDNumber > 0
            && source.GetUniqueLoadID() == sourceId && recipient.GetUniqueLoadID() == recipientId;

        internal static InnerFireRecipientDescriptor Create(Pawn source, Pawn recipient, CareerProviderBinding binding,
            long generation, int core, int passive, int application)
        {
            var value = new InnerFireRecipientDescriptor
            {
                source = source, recipient = recipient, sourceId = source?.GetUniqueLoadID(), recipientId = recipient?.GetUniqueLoadID(),
                lineageId = binding?.LineageId, registrationId = binding?.RegistrationId, familyId = binding?.FamilyId,
                providerId = binding?.ProviderId, providerVersion = binding?.ProviderVersion,
                generation = generation, core = core, passive = passive, application = application
            };
            if (application >= 0 && application <= int.MaxValue - value.Duration) value.expiry = application + value.Duration;
            if (binding == null || !binding.IsValid || !value.Scalars || !value.References)
                throw new ArgumentException("Invalid Inner Fire recipient identity or expiry");
            return value;
        }

        // Necessary conditions only. The coordinator must independently establish
        // exact current generation membership, runtime permit and installed native upkeep.
        // This query never reads stats, mutates health/state, or reconstructs authority.
        internal bool OwnerMatchesNecessary(Pawn actualRecipient, int tick)
        {
            if (!ready || !Scalars || !References || !ReferenceEquals(actualRecipient, recipient)
                || tick < application || tick >= expiry || !LivingNotDowned(source) || !LivingNotDowned(recipient)
                || !source.IsColonist || recipient.RaceProps.Animal
                || source.Map != recipient.Map || source.Faction == null || source.Faction != recipient.Faction
                || source.Position.DistanceToSquared(recipient.Position) > 100 * 100) return false;
            var archive = PawnCareerRepository.TryGet(source);
            var binding = archive?.Binding;
            return archive != null && archive.IsValid && FireMageGameplay.EffectOwnerCurrent(source, archive) && archive.OriginalPawnId == sourceId
                && archive.Ledger.ActiveFamilyId == familyId && binding != null && binding.IsValid
                && binding.LineageId == lineageId && binding.RegistrationId == registrationId && binding.FamilyId == familyId
                && binding.ProviderId == providerId && binding.ProviderVersion == providerVersion;
        }
        private static bool LivingNotDowned(Pawn pawn) => FireboltHitDescriptor.Living(pawn) && !pawn.Downed;

        private static void Validate(XmlNode node)
        {
            var fields = new[] { "schema", "invalid", "generation", "core", "passive", "application", "expiry", "sourceId", "recipientId",
                "lineageId", "registrationId", "familyId", "providerId", "providerVersion", "source", "recipient" };
            // Schema 1 has a closed envelope. In particular, never pass a saved Class
            // override through to Scribe's type resolver or accept an upkeep-like field.
            if ((node.Attributes?.Count ?? 0) != 0 || node.ChildNodes.Cast<XmlNode>().Any(n => n.NodeType != XmlNodeType.Element
                    || !fields.Contains(n.Name) || (n.Attributes?.Count ?? 0) != 0)
                || FireboltHitDescriptor.Integer(node, "schema") != 1
                || FireboltHitDescriptor.Integer(node, "invalid") != 0) throw new FormatException();
            foreach (string name in new[] { "sourceId", "recipientId", "lineageId", "registrationId", "familyId", "providerId", "providerVersion", "source", "recipient" })
                if (FireboltHitDescriptor.Text(node, name) == "null") throw new FormatException();
            foreach (string name in new[] { "core", "passive", "application", "expiry" }) FireboltHitDescriptor.Integer(node, name);
            if (!long.TryParse(FireboltHitDescriptor.Text(node, "generation"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
                || parsed <= 0) throw new FormatException();
        }
        internal static void Expose(ref InnerFireRecipientDescriptor value)
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                value = null;
                try
                {
                    var nodes = Scribe.loader.curXmlParent.SelectNodes(Node);
                    if (nodes.Count != 1) throw new FormatException();
                    Validate(nodes[0]);
                    Scribe_Deep.Look(ref value, Node);
                }
                catch (FormatException) { value = Disabled(); }
            }
            else if (Scribe.mode == LoadSaveMode.Saving)
            {
                if (value == null) value = Disabled();
                Scribe_Deep.Look(ref value, Node);
            }
            // Scribe owns the deep object's cross-reference and post-load callbacks.
            // Never look up a reference a second time during ResolvingCrossRefs.
        }
        public void ExposeData()
        {
            bool malformed = false;
            ReforgeScalar.Look(ref schema, "schema", 0, ref malformed); ReforgeScalar.Look(ref invalid, "invalid", 1, ref malformed);
            ReforgeScalar.Look(ref generation, "generation", 0L, ref malformed);
            ReforgeScalar.Look(ref core, "core", -1, ref malformed); ReforgeScalar.Look(ref passive, "passive", -1, ref malformed);
            ReforgeScalar.Look(ref application, "application", -1, ref malformed); ReforgeScalar.Look(ref expiry, "expiry", -1, ref malformed);
            ReforgeScalar.Text(ref sourceId, "sourceId", false, ref malformed); ReforgeScalar.Text(ref recipientId, "recipientId", false, ref malformed);
            ReforgeScalar.Text(ref lineageId, "lineageId", false, ref malformed); ReforgeScalar.Text(ref registrationId, "registrationId", false, ref malformed);
            ReforgeScalar.Text(ref familyId, "familyId", false, ref malformed); ReforgeScalar.Text(ref providerId, "providerId", false, ref malformed);
            ReforgeScalar.Text(ref providerVersion, "providerVersion", false, ref malformed);
            Scribe_References.Look(ref source, "source"); Scribe_References.Look(ref recipient, "recipient");
            if (Scribe.mode == LoadSaveMode.LoadingVars) { ready = false; if (malformed || !Scalars) invalid = 1; }
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ready = true;
                if (!Scalars || !References) invalid = 1;
            }
        }
    }
}
#endif
