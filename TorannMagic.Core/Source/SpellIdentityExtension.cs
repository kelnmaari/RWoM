using System.Collections.Generic;
using Verse;

namespace TorannMagic.Core
{
    // Data-driven stable identity for spell defs. Lives IN the def XML so the
    // identity survives defName renames and DefDatabase rebuilds. Authored once
    // per spell def; the resolver (AbilityCore) consumes it.
    public class SpellIdentityExtension : DefModExtension
    {
        public string spellId;
        public string domain;   // "Magic" | "Might"
        public int tier;        // 0 = base, 1..N = level variants

        public override IEnumerable<string> ConfigErrors()
        {
            if (string.IsNullOrWhiteSpace(spellId))
                yield return "SpellIdentityExtension has empty spellId.";
            if (tier < 0)
                yield return "SpellIdentityExtension has negative tier: " + tier;
            if (!string.IsNullOrEmpty(domain) && domain != "Magic" && domain != "Might")
                yield return "SpellIdentityExtension has unexpected domain: " + domain;
        }
    }
}
