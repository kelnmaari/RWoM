using System.Collections.Generic;
using System.Linq;
using TorannMagic.TMDefs;
using Verse;

namespace TorannMagic
{
    public sealed class BestiaryFamilyDef : Def
    {
        public string encounterKey;
        public List<ThingDef> creatures;
    }

    internal static class BestiaryWiki
    {
        internal static IEnumerable<WikiEntry> Entries(Pawn pawn)
        {
            foreach (var family in DefDatabase<BestiaryFamilyDef>.AllDefsListForReading)
            {
                if (family.creatures == null) continue;
                var relatives = family.creatures.Where(d => d?.race != null).Distinct().ToList();
                foreach (var race in relatives)
                {
                    var paragraphs = new List<string> { race.description, family.encounterKey.Translate() };
                    var attacks = race.tools?.Where(t => t != null && !string.IsNullOrEmpty(t.label))
                        .Select(t => t.label).Distinct().ToList();
                    if (attacks?.Count > 0)
                        paragraphs.Add("TM_BestiaryAttacks".Translate(string.Join(", ", attacks)));
                    var golem = DefDatabase<TM_GolemDef>.AllDefsListForReading.FirstOrDefault(g => g.golemDef == race);
                    if (golem?.golemWorkstationDef?.label != null)
                        paragraphs.Add("TM_BestiaryStation".Translate(golem.golemWorkstationDef.label));
                    if (golem?.upgrades?.Count > 0)
                        paragraphs.Add("TM_BestiaryUpgrades".Translate(string.Join(", ", golem.upgrades
                            .Where(u => u != null).Select(u => u.label).Distinct())));
                    if (relatives.Count > 1)
                        paragraphs.Add("TM_BestiaryRelated".Translate(string.Join(", ", relatives
                            .Where(d => d != race).Select(d => d.label))));
                    yield return new WikiEntry(race.LabelCap, string.Join("\n\n", paragraphs
                        .Where(p => !string.IsNullOrWhiteSpace(p))), race);
                }
            }
        }
    }
}
