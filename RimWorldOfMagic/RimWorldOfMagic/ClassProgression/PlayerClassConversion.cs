using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace TorannMagic.ClassProgression
{
    public static class PlayerClassConversion
    {
        private static readonly HashSet<Pawn> converting = new HashSet<Pawn>();
        internal static bool InProgress(Pawn pawn) => converting.Contains(pawn);

        // This is a cheap visibility check. Reading a pawn's gizmos must never
        // initialize spell families or import a classic pawn.
        internal static bool CanOffer(Pawn pawn)
        {
            var comp = ClassIdentity.Component(pawn);
            if (comp == null || !pawn.Spawned || !pawn.IsColonistPlayerControlled || pawn.Dead || pawn.Downed
                || pawn.IsGhoul || pawn.IsShambler || comp.SpiritRebirth != null || comp.SpiritRitual != null
                || comp.State?.ConvertedSources != null || pawn.health?.hediffSet == null || pawn.story?.traits == null)
                return false;
            var sources = pawn.story.traits.allTraits.Where(t => EditorClassChange.IsClass(t)
                && !t.def.defName.StartsWith("TM_Vocation")).ToList();
            if (sources.Count == 0 || sources.Any(t => t.Suppressed || t.sourceGene != null)
                || sources.GroupBy(t => t.def).Any(g => g.Count() > 1)) return false;
            if (comp.State != null)
                return ClassIdentity.TryGetState(pawn, out var state) && sources.All(t => LegacyClassConversion.IsSource(state, t.def.defName));
            if (sources.Count > 1)
                return sources.Count == 2 && ((sources.Any(t => t.def == TorannMagicDefOf.InnerFire) && sources.Any(t => t.def == TorannMagicDefOf.HeartOfFrost))
                    || (sources.Any(t => t.def == TorannMagicDefOf.TM_Wanderer) && sources.Any(t => t.def == TorannMagicDefOf.TM_Wayfarer)));
            var source = sources[0].def;
            return source == TorannMagicDefOf.Lich || source == TorannMagicDefOf.TM_Wanderer
                || TM_ClassGroups.MightEntriesField.Any(e => e.trait == source.defName)
                || ClassInitiation.FoundationProfiles.Any(p => p.legacyTrait == source);
        }

        // The optional MP adapter intercepts this command before it executes.
        // Only the authoritative execution can reject a stale/missing owner.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static void Confirm(Pawn pawn)
        {
            if (pawn != null && ClassIdentity.Component(pawn)?.State?.ConvertedSources == null && !TryConvert(pawn))
                Messages.Message("TM_ConvertClassicClassUnavailable".Translate(), pawn, MessageTypeDefOf.RejectInput, false);
        }

        internal static bool TryConvert(Pawn pawn)
        {
            if (!CanOffer(pawn) || !converting.Add(pawn)) return false;
            try
            {
                var comp = ClassIdentity.Component(pawn);
                var traits = pawn.story.traits;
                var sources = traits.allTraits.Where(EditorClassChange.IsClass).Where(t => !t.def.defName.StartsWith("TM_Vocation")).ToList();

                var marker = DefDatabase<HediffDef>.GetNamedSilentFail("TM_ClassDiscipline");
                if (marker?.hediffClass != typeof(Hediff_ClassDiscipline)) return false;
                var state = comp.State;
                if (state == null)
                {
                    // Stage import in a detached carrier. A missing profile,
                    // incompatible combination or missing vocation leaves the pawn classic.
                    var staged = new CompClassProgression { parent = pawn };
                    if (!LegacyClassConversion.ReadClassic(pawn, staged)) return false;
                    state = staged.State;
                }
                else if (!ClassIdentity.TryGetState(pawn, out _)) return false;
                if (sources.Any(t => !LegacyClassConversion.IsSource(state, t.def.defName)) ||
                    state.Disciplines.Any(d => d?.ImportedTrait != null && !sources.Any(t => t.def.defName == d.ImportedTrait)) ||
                    ((state.Vocation & Vocation.Mage) != 0 && pawn.GetCompAbilityUserMagic()?.ExistingMagicData == null) ||
                    ((state.Vocation & Vocation.Warrior) != 0 && pawn.GetCompAbilityUserMight()?.ExistingMightData == null)) return false;
                var vocation = DefDatabase<TraitDef>.GetNamedSilentFail("TM_Vocation" + state.Vocation);
                var vocations = traits.allTraits.Where(t => t.def.defName.StartsWith("TM_Vocation")).ToList();
                if (vocation == null || vocations.Count > 1 || vocations.Any(t => t.def != vocation || t.Suppressed)) return false;

                // Keep import provenance for owner restoration after reload. A
                // class trait removal normally revokes its runtime power family.
                // This transaction changes only its representation.
                var previous = comp.State;
                var oldTraits = traits.allTraits.ToList();
                var oldMarkers = pawn.health.hediffSet.hediffs.OfType<Hediff_ClassDiscipline>().ToList();
                try
                {
                    comp.AdoptImportedState(state);
                    state.ConvertedSources = sources.ToDictionary(t => t.def.defName, t => t.Degree);
                    if (vocations.Count == 0) traits.GainTrait(new Trait(vocation));
                    if (!traits.HasTrait(vocation)) throw new System.InvalidOperationException("Vocation trait was refused.");
                    foreach (var source in sources) traits.RemoveTrait(source);
                    if (sources.Any(traits.allTraits.Contains)) throw new System.InvalidOperationException("Classic source trait is still present.");
                    Utils.TM_PawnTracker.ResolveComps(pawn);
                    comp.SynchronizeHealthDisplay();
                    TM_ClassGenes.SyncClassGenes(pawn);
                    comp.DebugKeepClassic = false;
                    return true;
                }
                catch (System.Exception failure)
                {
                    state.ConvertedSources = null;
                    comp.AdoptImportedState(previous);
                    traits.allTraits.Clear();
                    traits.allTraits.AddRange(oldTraits);
                    foreach (var markerToRemove in pawn.health.hediffSet.hediffs.OfType<Hediff_ClassDiscipline>().Except(oldMarkers).ToList())
                        pawn.health.RemoveHediff(markerToRemove);
                    foreach (var missing in oldMarkers.Where(h => !pawn.health.hediffSet.hediffs.Contains(h)))
                        pawn.health.AddHediff(missing);
                    Utils.TM_PawnTracker.ResolveComps(pawn);
                    pawn.Notify_DisabledWorkTypesChanged();
                    pawn.skills?.Notify_SkillDisablesChanged();
                    Compatibility.TM_Log.Warning("ClassConversion", failure.ToString());
                    return false;
                }
            }
            finally { converting.Remove(pawn); }
        }
    }
}
