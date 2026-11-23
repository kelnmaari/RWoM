using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TorannMagic.Household
{
    public abstract class CompArcaneAppliance : ThingComp
    {
        protected abstract int WorkInterval { get; }
        protected abstract void Work(Map map);

        public override void CompTick()
        {
            if (!parent.IsHashIntervalTick(WorkInterval) || !parent.Spawned || parent.Faction != Faction.OfPlayer
                || !FlickUtility.WantsToBeOn(parent) || parent.IsBurning()) return;
            Work(parent.Map);
        }
    }

    public sealed class ArcaneApplianceSaveUpgrade : GameComponent
    {
        public ArcaneApplianceSaveUpgrade(Game game) { }

        public override void LoadedGame()
        {
            // A saved vanilla refuel job expects its target to still have a fuel comp.
            foreach (var map in Find.Maps)
            foreach (var pawn in map.mapPawns.AllPawnsSpawned)
            {
                pawn.jobs?.jobQueue.RemoveAll(pawn, ObsoleteRefuel);
                if (ObsoleteRefuel(pawn.CurJob))
                    pawn.jobs.EndCurrentJob(JobCondition.Incompletable, startNewJob: false);
            }
        }

        private static bool ObsoleteRefuel(Job job)
            => job != null && (job.def == JobDefOf.Refuel || job.def == JobDefOf.RefuelAtomic)
                && job.targetA.Thing?.TryGetComp<CompArcaneAppliance>() != null
                && job.targetA.Thing.TryGetComp<CompRefuelable>() == null;
    }

    public sealed class CompProperties_ArcaneStove : CompProperties
    {
        public CompProperties_ArcaneStove() => compClass = typeof(CompArcaneStove);
    }

    public sealed class CompArcaneStove : CompArcaneAppliance
    {
        private static readonly int[] MealLimits = { 10, 20, 40, 80 };
        private int mealLimit = 20;
        protected override int WorkInterval => 2500;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref mealLimit, "mealLimit", 20);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (parent.Faction != Faction.OfPlayer) yield break;
            yield return new Command_Action
            {
                defaultLabel = "TM_ArcaneStoveMealLimit".Translate(mealLimit),
                defaultDesc = "TM_ArcaneStoveMealLimitDesc".Translate(),
                icon = parent.def.uiIcon,
                action = () => Find.WindowStack.Add(new FloatMenu(MealLimits.Select(limit =>
                    new FloatMenuOption("TM_ArcaneStoveMealCount".Translate(limit), () => mealLimit = limit)).ToList()))
            };
        }

        public override string CompInspectStringExtra()
            => parent.Spawned ? "TM_ArcaneStoveStock".Translate(MealStock(parent.Map), mealLimit).ToString() : null;

        private static int MealStock(Map map)
            => map.listerThings.ThingsOfDef(ThingDefOf.MealSimple)
                .Where(meal => !meal.IsForbidden(Faction.OfPlayer)).Sum(meal => meal.stackCount);

        protected override void Work(Map map)
        {
            if (MealStock(map) >= mealLimit) return;
            var output = GenRadial.RadialCellsAround(parent.Position, 1.5f, false)
                .FirstOrDefault(cell => cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null
                    && !cell.GetThingList(map).Any(thing => thing.def.category == ThingCategory.Item), IntVec3.Invalid);
            if (!output.IsValid) return;

            var recipe = DefDatabase<RecipeDef>.GetNamedSilentFail("CookMealSimple");
            if (recipe?.ingredients?.Count != 1) return;
            var required = recipe.ingredients[0];
            float remaining = required.GetBaseCount();
            var inputs = new List<(Thing stack, int count)>();
            foreach (var direction in GenAdj.CardinalDirections)
            {
                var cell = parent.Position + direction;
                if (!cell.InBounds(map)) continue;
                var hopper = cell.GetEdifice(map);
                if (hopper?.IsHopper() != true || hopper.Faction != parent.Faction || hopper.IsBurning()) continue;
                foreach (var stack in cell.GetThingList(map))
                {
                    if (stack.def.category != ThingCategory.Item || stack.IsForbidden(Faction.OfPlayer)
                        || map.reservationManager.IsReserved(stack) || !required.filter.Allows(stack)
                        || !recipe.fixedIngredientFilter.Allows(stack) || !recipe.defaultIngredientFilter.Allows(stack)) continue;
                    float unit = recipe.IngredientValueGetter.ValuePerUnitOf(stack.def);
                    if (!(unit > 0f) || !float.IsFinite(unit)) continue;
                    int count = Mathf.Min(stack.stackCount, Mathf.CeilToInt((remaining - 0.00001f) / unit));
                    if (count <= 0) continue;
                    inputs.Add((stack, count));
                    remaining -= unit * count;
                    if (remaining <= 0.00001f) break;
                }
                if (remaining <= 0.00001f) break;
            }
            if (inputs.Count == 0 || remaining > 0.00001f) return;

            var meal = ThingMaker.MakeThing(ThingDefOf.MealSimple);
            var ingredients = meal.TryGetComp<CompIngredients>();
            foreach (var input in inputs) ingredients?.RegisterIngredient(input.stack.def);
            if (!GenPlace.TryPlaceThing(meal, output, map, ThingPlaceMode.Direct))
            {
                meal.Destroy();
                return;
            }
            foreach (var input in inputs) input.stack.SplitOff(input.count).Destroy();
        }
    }

    public sealed class CompProperties_EnchantedBroomStand : CompProperties
    {
        public CompProperties_EnchantedBroomStand() => compClass = typeof(CompEnchantedBroomStand);
    }

    public sealed class CompEnchantedBroomStand : CompArcaneAppliance
    {
        private const float Radius = 9f;
        protected override int WorkInterval => 750;

        public override void PostDrawExtraSelectionOverlays()
            => GenDraw.DrawRadiusRing(parent.Position, Radius);

        protected override void Work(Map map)
        {
            var filth = map.listerFilthInHomeArea.FilthInHomeArea.OfType<Filth>()
                .Where(dirt => dirt.Spawned && map.areaManager.Home[dirt.Position]
                    && parent.Position.InHorDistOf(dirt.Position, Radius) && !map.reservationManager.IsReserved(dirt)
                    && GenSight.LineOfSight(parent.Position, dirt.Position, map, skipFirstCell: true))
                .MinBy(dirt => (dirt.Position - parent.Position).LengthHorizontalSquared);
            if (filth == null) return;
            var position = filth.DrawPos;
            filth.ThinFilth();
            FleckMaker.ThrowDustPuff(position, map, 0.6f);
        }
    }
}
