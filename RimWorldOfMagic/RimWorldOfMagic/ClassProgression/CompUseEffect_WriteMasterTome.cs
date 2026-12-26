using HarmonyLib;
using RimWorld;
using Verse;

namespace TorannMagic.ClassProgression
{
    public sealed class CompUseEffect_WriteMasterTome : CompUseEffect
    {
        private static void CollectDirectTomes(Pawn subject, System.Collections.Generic.List<ThingDef> results)
        {
            if (subject == null || subject.Dead || !ClassIdentity.TryGetState(subject, out var state) || (state.Vocation & Vocation.Mage) == 0)
                return;

            foreach (var path in state.Disciplines)
            {
                if (path.Domain != DisciplineDomain.Magic || path.Stage != InitiationStage.Ascended) continue;
                var profile = ClassIdentity.Profile(path.ClassId);
                if (profile?.domain != DisciplineDomain.Magic || profile.masterBook == null) continue;
                if (!results.Contains(profile.masterBook))
                    results.Add(profile.masterBook);
            }
        }

        public static System.Collections.Generic.List<ThingDef> TomesFor(Pawn pawn)
        {
            var results = new System.Collections.Generic.List<ThingDef>();
            if (!(pawn?.Spawned ?? false) || pawn.Dead || pawn.Downed
                || (pawn.IsSlave && ModOptions.Settings.Instance?.SlavesCanScribe != true))
                return results;

            CollectDirectTomes(pawn, results);
            if (SpiritHostActivities.Soul(pawn) is Pawn soul && !ManaAllergy.HasManaAllergy(soul))
                CollectDirectTomes(soul, results);
            return results;
        }

        public static ThingDef TomeFor(Pawn pawn)
        {
            var list = TomesFor(pawn);
            return list.Count > 0 ? list[0] : null;
        }

        public override AcceptanceReport CanBeUsedBy(Pawn pawn)
            => TomeFor(pawn) != null ? (AcceptanceReport)true : (AcceptanceReport)"TM_MasterScribingRequiresAscended".Translate();

        public override void DoEffect(Pawn pawn)
        {
            var options = TomesFor(pawn);
            if (options.Count == 0 || parent.Destroyed || !parent.Spawned || parent.Map != pawn.Map
                || parent.IsForbidden(pawn) || !pawn.Position.InHorDistOf(parent.Position, 1.5f))
                return;

            if (options.Count > 1 && Find.WindowStack != null)
            {
                var menu = new System.Collections.Generic.List<FloatMenuOption>();
                var capturedParent = parent;
                foreach (var def in options)
                {
                    var chosen = def;
                    menu.Add(new FloatMenuOption(chosen.LabelCap, () =>
                    {
                        if (capturedParent == null || capturedParent.Destroyed || !capturedParent.Spawned || capturedParent.stackCount < 1)
                            return;
                        InscribeOne(capturedParent, chosen);
                    }));
                }
                Find.WindowStack.Add(new FloatMenu(menu));
                return;
            }

            InscribeOne(parent, options[0]);
        }

        private static void InscribeOne(Thing source, ThingDef tome)
        {
            // Reserve placement before spending the blank. Master Tomes are nonstackable,
            // so the exact output can be removed if the blank could not be consumed.
            var result = ThingMaker.MakeThing(tome);
            if (!GenPlace.TryPlaceThing(result, source.Position, source.Map, ThingPlaceMode.Near))
            {
                result.Destroy();
                return;
            }

            var blank = source.SplitOff(1);
            try { blank.Destroy(DestroyMode.Vanish); }
            finally
            {
                if (!blank.Destroyed)
                {
                    result.Destroy();
                    if (!blank.Spawned && !source.TryAbsorbStack(blank, true))
                        GenPlace.TryPlaceThing(blank, source.Position, source.Map, ThingPlaceMode.Near);
                }
            }
        }
    }

    [HarmonyPatch(typeof(RecipeDef), nameof(RecipeDef.AvailableNow), MethodType.Getter)]
    internal static class MasterTomeRecipeAvailability
    {
        private static void Postfix(RecipeDef __instance, ref bool __result)
        {
            if (!ClassProgressionFeature.Enabled && __instance.defName == "Make_TM_UnfinishedMasterTome")
                __result = false;
        }
    }
}
