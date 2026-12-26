using System;
using System.Collections.Generic;
using RimWorld;
using TorannMagic.TMDefs;
using Verse;

namespace TorannMagic.Golems.Extended
{
    // On a TM_GolemDef. Names are plain strings so optional (DLC, mod or Complex Jobs) defs never cause XML errors.
    public class GolemWorkRulesExtension : DefModExtension
    {
        public List<string> blockedWorkGivers;     // WorkGiverDefs this golem never runs, whatever work type holds them
        public List<string> complexJobsAllowed;    // Complex Jobs work types this golem gets despite the golem-wide deny list
        public List<string> complexJobsDenied;     // Complex Jobs work types this golem never gets
        public List<string> complexJobsRemoved;    // vanilla work types this golem loses when Complex Jobs is active
    }

    public static class GolemWorkRules
    {
        // No golem tames or trains animals
        private static readonly string[] AlwaysBlocked = { "Tame", "Train" };

        private static readonly Dictionary<TM_GolemDef, HashSet<WorkGiverDef>> blockedCache = new Dictionary<TM_GolemDef, HashSet<WorkGiverDef>>();

        public static HashSet<WorkGiverDef> Blocked(TM_GolemDef def)
        {
            if (def == null) return null;
            if (blockedCache.TryGetValue(def, out HashSet<WorkGiverDef> set)) return set;
            set = new HashSet<WorkGiverDef>();
            Add(set, AlwaysBlocked);
            List<string> extra = def.GetModExtension<GolemWorkRulesExtension>()?.blockedWorkGivers;
            if (extra != null) Add(set, extra);
            blockedCache[def] = set;
            return set;
        }

        public static bool IsBlocked(TM_GolemDef def, WorkGiverDef giver)
        {
            HashSet<WorkGiverDef> set = Blocked(def);
            return giver != null && set != null && set.Contains(giver);
        }

        // Runs when the golem's giver lists are rebuilt (priority changes), not per tick
        public static void RemoveBlockedGivers(TM_GolemDef def, List<WorkGiver> list)
        {
            HashSet<WorkGiverDef> set = Blocked(def);
            if (list == null || set == null || set.Count == 0) return;
            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i]?.def != null && set.Contains(list[i].def)) list.RemoveAt(i);
        }

        // Postfix on WorkGiver_Tame.ShouldSkip: also stops direct taming orders
        public static void TameSkip_Postfix(Pawn __0, ref bool __result)
        {
            if (!__result && __0 is TMPawnGolem) __result = true;
        }

        private static void Add(HashSet<WorkGiverDef> set, IList<string> names)
        {
            for (int i = 0; i < names.Count; i++)
            {
                WorkGiverDef wg = string.IsNullOrEmpty(names[i]) ? null : DefDatabase<WorkGiverDef>.GetNamedSilentFail(names[i]);
                if (wg != null) set.Add(wg);
            }
        }

        private static readonly string[] PylonCrabWork = { "BasicWorker", "Cleaning", "FSFSnow", "FSFPollution" };

        // A crab carrying a pylon or a mana well stays put: only basic work (incl. golem rescue) and cleaning
        public static void RestrictPylonCrab(TMPawnGolem pg)
        {
            if (pg?.workSettings == null || !(CompCrabPylon.HasPylon(pg) || CompCrabManaWell.HasWell(pg))) return;
            List<WorkTypeDef> all = DefDatabase<WorkTypeDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
                if (Array.IndexOf(PylonCrabWork, all[i].defName) < 0 && pg.workSettings.GetPriority(all[i]) > 0)
                    pg.workSettings.SetPriority(all[i], 0);
        }
    }

    // Rescue for golems: the vanilla rescue giver, skipped for anyone who is not a golem
    public class WorkGiver_GolemRescueDowned : WorkGiver_RescueDowned
    {
        public override bool ShouldSkip(Pawn pawn, bool forced = false)
        {
            return !(pawn is TMPawnGolem) || base.ShouldSkip(pawn, forced);
        }
    }

    // [FSF] Complex Jobs splits vanilla work types; golems only get work types listed in golemWorkTypes, so give each golem
    // the split-off types of the vanilla types it already has (same priority and upgrade gate), minus the denied ones.
    public static class GolemComplexJobs
    {
        public const string PackageId = "FrozenSnowFox.ComplexJobs";

        // Complex Jobs work type -> vanilla work types it takes givers from, preferred first
        private static readonly string[][] Splits =
        {
            new[] { "FSFHarvesting", "Growing" },
            new[] { "FSFRepair", "Construction" },
            new[] { "FSFDeconstruct", "Construction" },
            new[] { "FSFSmoothing", "Construction" },
            new[] { "FSFPaint", "Construction", "Art" },
            new[] { "FSFDeliver", "Hauling", "Construction" },
            new[] { "FSFHauling", "Hauling" },
            new[] { "FSFTransport", "Hauling" },
            new[] { "FSFMerge", "Hauling" },
            new[] { "FSFRearming", "Hauling" },
            new[] { "FSFCremating", "Hauling" },
            new[] { "FSFNurse", "Warden", "Doctor" },
            new[] { "FSFConvert", "Warden" },
            new[] { "FSFSurgeon", "Doctor" },
            new[] { "FSFRescue", "Doctor" },
            new[] { "FSFSelfTend", "Doctor" },
            new[] { "FSFTeach", "Childcare" },
            new[] { "FSFTraining", "Handling" },
            new[] { "FSFTaming", "Handling" },
            new[] { "FSFSlaughter", "Handling" },
            new[] { "FSFButcher", "Cooking" },
            new[] { "FSFProduction", "Cooking", "Crafting" },
            new[] { "FSFDrilling", "Mining" },
            new[] { "FSFStoneCut", "Crafting" },
            new[] { "FSFSmelt", "Crafting" },
            new[] { "FSFRefining", "Crafting" },
            new[] { "FSFDrugs", "Crafting" },
            new[] { "FSFMachining", "Smithing", "Crafting" },
            new[] { "FSFFabrication", "Smithing", "Crafting" },
            new[] { "FSFHack", "Crafting", "Smithing" },
            new[] { "FSFMechanoids", "Crafting", "Smithing" },
            new[] { "FSFScan", "Research" },
            new[] { "FSFSnow", "Cleaning" },
            new[] { "FSFPollution", "Cleaning" },
            new[] { "FSFPruning", "PlantCutting" },
        };

        // No golem gets these unless its def lists them in complexJobsAllowed
        private static readonly HashSet<string> GolemDenied = new HashSet<string>
        {
            "FSFTraining", "FSFTaming", "FSFSurgeon", "FSFRescue", "FSFSelfTend", "FSFConvert", "FSFTeach", "FSFScan",
            "FSFDrugs", "FSFRefining", "FSFMachining", "FSFFabrication", "FSFHack", "FSFMechanoids",
            "FSFDrilling", "FSFSlaughter",
        };

        public static bool Active => ModsConfig.IsActive(PackageId);

        public static void Apply()
        {
            if (!Active) return;
            List<TM_GolemDef> defs = DefDatabase<TM_GolemDef>.AllDefsListForReading;
            for (int i = 0; i < defs.Count; i++)
            {
                try { ApplyTo(defs[i]); }
                catch (Exception e) { GolemLog.ErrorOnce("complex-jobs-" + defs[i]?.defName, "Could not map Complex Jobs work types for golem " + defs[i]?.defName + "; it keeps its vanilla work types.", e); }
            }
        }

        public static void ApplyTo(TM_GolemDef def)
        {
            if (def?.golemWorkTypes == null) return;
            GolemWorkRulesExtension rules = def.GetModExtension<GolemWorkRulesExtension>();
            List<TM_GolemDef.GolemWorkTypes> list = def.golemWorkTypes;

            if (rules?.complexJobsRemoved != null)
                list.RemoveAll(g => g?.workTypeDef != null && rules.complexJobsRemoved.Contains(g.workTypeDef.defName));

            for (int s = 0; s < Splits.Length; s++)
            {
                string[] split = Splits[s];
                WorkTypeDef child = DefDatabase<WorkTypeDef>.GetNamedSilentFail(split[0]);
                if (child == null || Has(list, child)) continue;
                bool allowed = rules?.complexJobsAllowed != null && rules.complexJobsAllowed.Contains(split[0]);
                if (!allowed && (GolemDenied.Contains(split[0]) || (rules?.complexJobsDenied != null && rules.complexJobsDenied.Contains(split[0])))) continue;
                TM_GolemDef.GolemWorkTypes parent = FindParent(list, split, allowed);
                if (parent == null) continue;
                list.Add(new TM_GolemDef.GolemWorkTypes
                {
                    workTypeDef = child,
                    priority = parent.priority,
                    golemUpgradeDef = parent.golemUpgradeDef,
                    requiresUpgrade = parent.requiresUpgrade,
                    enabled = parent.enabled,
                });
                LockWithParent(def, parent.workTypeDef, child);
            }
        }

        // Ability work types run through the golem's ability giver; their split-off vanilla jobs need an explicit allow
        private static TM_GolemDef.GolemWorkTypes FindParent(List<TM_GolemDef.GolemWorkTypes> list, string[] split, bool allowed)
        {
            TM_GolemDef.GolemWorkTypes gated = null;
            for (int p = 1; p < split.Length; p++)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    TM_GolemDef.GolemWorkTypes g = list[i];
                    if (g?.workTypeDef == null || g.workTypeDef.defName != split[p] || (g.abilityWork && !allowed)) continue;
                    if (!g.requiresUpgrade) return g;
                    if (gated == null) gated = g;
                }
            }
            return gated;
        }

        // Upgrades that unlock the parent (GolemWorkUnlockExtension) unlock the split-off type too
        private static void LockWithParent(TM_GolemDef def, WorkTypeDef parent, WorkTypeDef child)
        {
            if (def.upgrades == null) return;
            for (int i = 0; i < def.upgrades.Count; i++)
            {
                List<WorkTypeDef> unlocks = def.upgrades[i]?.GetModExtension<GolemWorkUnlockExtension>()?.workTypes;
                if (unlocks != null && unlocks.Contains(parent) && !unlocks.Contains(child)) unlocks.Add(child);
            }
        }

        private static bool Has(List<TM_GolemDef.GolemWorkTypes> list, WorkTypeDef wt)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i]?.workTypeDef == wt) return true;
            return false;
        }
    }
}
