using System;
using Verse;

namespace TorannMagic
{
    /// <summary>
    /// Excludes crafted TM_Manaweave from defaultIngredientFilter on non-RWoM multi-material recipes
    /// (such as vanilla/modded tailoring skill-training bills), while keeping it in Fabric/Textiles
    /// and in fixedIngredientFilter so players can still explicitly tick it for any item they want.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class ManaweaveBillDefaultFilter
    {
        static ManaweaveBillDefaultFilter()
        {
            ApplyToAllRecipes();
        }

        public static int ApplyToAllRecipes()
        {
            ThingDef manaweave = TorannMagicDefOf.TM_Manaweave
                ?? DefDatabase<ThingDef>.GetNamedSilentFail("TM_Manaweave");
            if (manaweave == null) return 0;

            var recipes = DefDatabase<RecipeDef>.AllDefsListForReading;
            int updated = 0;
            for (int i = 0; i < recipes.Count; i++)
            {
                if (ApplyToRecipe(recipes[i], manaweave))
                {
                    updated++;
                }
            }
            return updated;
        }

        public static bool ApplyToRecipe(RecipeDef recipe, ThingDef manaweave)
        {
            if (recipe == null || manaweave == null) return false;
            var defaultFilter = recipe.defaultIngredientFilter;
            var fixedFilter = recipe.fixedIngredientFilter;
            if (defaultFilter == null || fixedFilter == null) return false;

            // Preserve RWoM recipes and products where Manaweave is an intentional material.
            if (!string.IsNullOrEmpty(recipe.defName) && recipe.defName.StartsWith("TM_", StringComparison.Ordinal))
                return false;
            if (recipe.ProducedThingDef?.defName != null && recipe.ProducedThingDef.defName.StartsWith("TM_", StringComparison.Ordinal))
                return false;

            if (!defaultFilter.Allows(manaweave))
                return false;

            // Only strip from multi-choice bills (never break recipes requiring Manaweave directly).
            if (defaultFilter.AllowedDefCount < 3 || fixedFilter.AllowedDefCount < 3)
                return false;

            if (recipe.ingredients != null)
            {
                for (int i = 0; i < recipe.ingredients.Count; i++)
                {
                    var ing = recipe.ingredients[i];
                    if (ing != null && ing.IsFixedIngredient && ing.filter != null && ing.filter.Allows(manaweave))
                        return false;
                }
            }

            defaultFilter.SetAllow(manaweave, false);
            return true;
        }
    }
}
