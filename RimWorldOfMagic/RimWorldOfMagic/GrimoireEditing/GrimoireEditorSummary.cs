using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AbilityUser;
using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic.GrimoireEditing
{
    // CE may draw an unspawned pawn on every GUI event. Never initialize saved
    // data or run reconciliation merely to display its summary.
    public sealed class GrimoireEditorSummary
    {
        public string ClassLabel;
        public int MagicLevel, MightLevel, LearnedCount;
        public bool HasMagic, HasMight, Beta;

        public static GrimoireEditorSummary Read(Pawn pawn)
        {
            var magic = pawn?.AllComps?.OfType<CompAbilityUserMagic>().FirstOrDefault()?.ExistingMagicData;
            var might = pawn?.AllComps?.OfType<CompAbilityUserMight>().FirstOrDefault()?.ExistingMightData;
            var state = pawn?.AllComps?.OfType<CompClassProgression>().FirstOrDefault()?.State;
            var traits = pawn?.story?.traits?.allTraits.Where(EditorClassChange.IsClass).ToList();
            return new GrimoireEditorSummary {
                ClassLabel = state != null ? ClassIdentity.SummaryWithStages(state)
                    : string.Join(", ", traits?.Select(t => t.def.degreeDatas?.FirstOrDefault(d => d.degree == t.Degree)?.label
                        ?? t.def.defName).Distinct() ?? Enumerable.Empty<string>()),
                Beta = state != null,
                MagicLevel = magic?.MagicUserLevel ?? 0,
                MightLevel = might?.MightUserLevel ?? 0,
                HasMagic = state != null ? (state.Vocation & Vocation.Mage) != 0
                    : traits?.Any(t => TM_ClassGroups.MagicEntriesField.Any(e => e.trait == t.def.defName)
                        || TM_ClassUtility.CustomClasses?.Any(c => c.classTrait == t.def && c.isMage) == true) == true,
                HasMight = state != null ? (state.Vocation & Vocation.Warrior) != 0
                    : traits?.Any(t => TM_ClassGroups.MightEntriesField.Any(e => e.trait == t.def.defName)
                        || TM_ClassUtility.CustomClasses?.Any(c => c.classTrait == t.def && c.isFighter) == true) == true,
                LearnedCount = CountLearnedFamilies(ExistingPowers<MagicPower>(magic), ExistingPowers<MightPower>(might))
            };
        }

        internal static IEnumerable<T> ExistingPowers<T>(object data) where T : class
        {
            if (data == null) yield break;
            var seen = new HashSet<T>();
            foreach (var field in data.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                if (field.FieldType == typeof(List<T>) && field.GetValue(data) is List<T> list)
                    foreach (var item in list)
                        if (item != null && seen.Add(item)) yield return item;
        }

        public static int CountLearnedFamilies(IEnumerable<MagicPower> magic, IEnumerable<MightPower> might)
        {
            var groups = new List<HashSet<AbilityDef>>();
            var families = (magic ?? Enumerable.Empty<MagicPower>()).Where(p => p?.learned == true).Select(p => p.TMabilityDefs)
                .Concat((might ?? Enumerable.Empty<MightPower>()).Where(p => p?.learned == true).Select(p => p.TMabilityDefs));
            foreach (var family in families)
            {
                if (family == null) continue;
                var merged = new HashSet<AbilityDef>(family.Where(d => d != null));
                if (merged.Count == 0) continue;
                for (int i = groups.Count - 1; i >= 0; i--)
                    if (groups[i].Overlaps(merged)) { merged.UnionWith(groups[i]); groups.RemoveAt(i); }
                groups.Add(merged);
            }
            return groups.Count;
        }
    }
}
