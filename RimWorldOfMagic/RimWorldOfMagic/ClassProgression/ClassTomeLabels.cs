using System.Collections.Generic;
using System.Linq;
using Verse;

namespace TorannMagic.ClassProgression
{
    internal static class ClassTomeLabels
    {
        internal static void Apply()
        {
            if (!ClassProgressionFeature.Enabled) return;
            var profiles = DefDatabase<ClassDisciplineDef>.AllDefsListForReading
                .Where(p => p.domain == DisciplineDomain.Magic).ToArray();
            Rename(profiles.Where(p => p.foundationBook != null).GroupBy(p => p.foundationBook),
                "TM_BeginnerTomeLabel", "TM_BeginnerTomeDescription");
            Rename(profiles.Where(p => p.adeptBook != null).GroupBy(p => p.adeptBook),
                "TM_AdeptTomeLabel", "TM_AdeptTomeDescription");
        }

        private static void Rename(IEnumerable<IGrouping<ThingDef, ClassDisciplineDef>> books,
            string labelKey, string descriptionKey)
        {
            foreach (var book in books)
            {
                string schools = string.Join(" / ", book.Select(p => ClassIdentity.DisciplineLabel(p.profileId)).Distinct());
                book.Key.label = labelKey.Translate(schools);
                book.Key.description = descriptionKey.Translate(schools);
                book.Key.ClearCachedData();
            }
        }
    }
}
