using System;
using TorannMagic.ClassProgression;
using Verse;

namespace TorannMagic
{
    internal static class CoreDisciplineProvider
    {
        internal static void Read(Pawn pawn, Action<string, int, int> add)
        {
            bool progressed = ClassIdentity.TryGetState(pawn, out var state);
            if (progressed)
                foreach (var path in state.Disciplines)
                    if (path != null) add(path.ClassId, (int)path.Domain, (int)path.Stage);

            var traits = pawn.story?.traits?.allTraits;
            if (traits == null) return;
            var customClasses = TM_ClassUtility.CustomClasses;
            var allProfiles = DefDatabase<ClassDisciplineDef>.AllDefsListForReading;
            for (int t = 0; t < traits.Count; t++)
            {
                var trait = traits[t];
                if (trait?.def == null || trait.Suppressed) continue;
                int kind = 0;
                bool hasCustomMatch = false;
                if (customClasses != null)
                {
                    for (int c = 0; c < customClasses.Count; c++)
                    {
                        var cls = customClasses[c];
                        if (cls?.classTrait != trait.def) continue;
                        hasCustomMatch = true;
                        if (cls.traitDegree == trait.Degree)
                            kind |= (cls.isMage ? 1 : 0) | (cls.isFighter ? 2 : 0);
                    }
                }
                if (!hasCustomMatch)
                {
                    if (progressed) continue;
                    ClassDisciplineDef profile = null;
                    for (int p = 0; p < allProfiles.Count; p++)
                    {
                        var d = allProfiles[p];
                        if (d.legacyTrait == trait.def && d.profileId != "rwom.wanderer")
                        {
                            profile = d;
                            break;
                        }
                    }
                    if (profile != null) { add(profile.profileId, (int)profile.domain, 0); continue; }
                    kind = (TM_Data.MagicTraits.Contains(trait.def) ? 1 : 0) | (TM_Data.MightTraits.Contains(trait.def) ? 2 : 0);
                }
                if (kind != 0) add("legacy." + trait.def.defName + "." + trait.Degree.ToString(System.Globalization.CultureInfo.InvariantCulture), kind, 0);
            }
        }
    }
}
