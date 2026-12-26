using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using TorannMagic.Core;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TorannMagic.Diagnostics
{
    public sealed class BenchBillStatus
    {
        public Bill Bill;
        public string Label;
        public bool CanStart;
        public List<string> Reasons = new List<string>();
    }

    public sealed class BenchWorkerEntry
    {
        public Pawn Pawn;
        public bool CanWork;
        public List<string> Reasons = new List<string>();
        public List<BenchBillStatus> BillStatuses = new List<BenchBillStatus>();
    }

    public sealed class BenchWorkerReport
    {
        public Thing Bench;
        public List<WorkGiverDef> WorkGivers = new List<WorkGiverDef>();
        public List<Bill> ActiveBills = new List<Bill>();
        public Bill SelectedBill;
        public List<string> BenchIssues = new List<string>();
        public List<BenchWorkerEntry> CanWork = new List<BenchWorkerEntry>();
        public List<BenchWorkerEntry> Blocked = new List<BenchWorkerEntry>();
        public List<string> HookLines = new List<string>();
    }

    [StaticConstructorOnStartup]
    public static class BenchWorkerInspector
    {
        private const string HarmonyId = "rimworld.torann.tmagic.benchworkers";
        private const float MinimumArcaneForgeMana = 0.5f;

        private static readonly HashSet<ThingDef> cachedSupportedBenches = new HashSet<ThingDef>();
        private static int cachedWorkGiverCount = -1;
        private static int cachedRegistryVersion = -1;
        private static Texture2D cachedIcon;

        static BenchWorkerInspector()
        {
            BenchWorkerDiagnostics.RegisterDialogOpener(OpenDialog);
            try
            {
                var harmony = new Harmony(HarmonyId);
                MethodInfo getGizmos = AccessTools.Method(typeof(Building), nameof(Building.GetGizmos));
                if (getGizmos != null)
                {
                    harmony.Patch(getGizmos,
                        postfix: new HarmonyMethod(typeof(BenchWorkerInspector), nameof(Building_GetGizmos_Postfix)));
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[RWoM] Failed to attach bench worker diagnostic gizmo: " + ex.Message);
            }
        }

        public static void OpenDialog(Thing bench)
        {
            if (bench == null) return;
            if (Find.WindowStack == null) return;
            Find.WindowStack.Add(new Dialog_BenchWorkers(bench));
        }

        private static IEnumerable<Gizmo> Building_GetGizmos_Postfix(IEnumerable<Gizmo> __result, Building __instance)
        {
            if (__result != null)
            {
                foreach (Gizmo gizmo in __result)
                    yield return gizmo;
            }

            if (__instance is IBillGiver && ShouldShowGizmo(__instance))
            {
                yield return CreateGizmo(__instance);
            }
        }

        private static Command_Action CreateGizmo(Thing bench)
        {
            if (cachedIcon == null)
            {
                cachedIcon = ContentFinder<Texture2D>.Get("UI/TM_InspectWorkers", reportFailure: false)
                    ?? TexCommand.Draft;
            }
            return new Command_Action
            {
                defaultLabel = Tr("TM_BenchWorkers_Gizmo", "Check workers"),
                defaultDesc = Tr("TM_BenchWorkers_GizmoDesc", "Inspect which colonists can work at this bench and why others cannot."),
                icon = cachedIcon,
                action = () => OpenDialog(bench)
            };
        }

        public static bool ShouldShowGizmo(Thing bench)
        {
            if (bench?.def == null) return false;
            if (bench.Faction != null && bench.Faction != Faction.OfPlayerSilentFail) return false;
            if (bench is Building_TMArcaneForge || bench is Building_TMMagicCircleBase) return true;
            if (BenchWorkerDiagnostics.IsRegisteredBench(bench.def)) return true;

            EnsureCache();
            return cachedSupportedBenches.Contains(bench.def);
        }

        private static void EnsureCache()
        {
            List<WorkGiverDef> allWg = DefDatabase<WorkGiverDef>.AllDefsListForReading;
            int wgCount = allWg?.Count ?? 0;
            int regVer = BenchWorkerDiagnostics.RegistryVersion;
            if (wgCount == cachedWorkGiverCount && regVer == cachedRegistryVersion)
                return;

            cachedSupportedBenches.Clear();
            cachedWorkGiverCount = wgCount;
            cachedRegistryVersion = regVer;

            if (allWg != null)
            {
                for (int i = 0; i < allWg.Count; i++)
                {
                    WorkGiverDef wg = allWg[i];
                    if (wg?.fixedBillGiverDefs == null) continue;
                    bool isMagicWg = IsMagicBillWorkGiver(wg);
                    for (int j = 0; j < wg.fixedBillGiverDefs.Count; j++)
                    {
                        ThingDef benchDef = wg.fixedBillGiverDefs[j];
                        if (benchDef == null) continue;
                        if (isMagicWg || IsRWoMOwnedBench(benchDef) || BenchWorkerDiagnostics.IsRegisteredBench(benchDef))
                            cachedSupportedBenches.Add(benchDef);
                    }
                }
            }

            List<ThingDef> allThings = DefDatabase<ThingDef>.AllDefsListForReading;
            if (allThings != null)
            {
                for (int i = 0; i < allThings.Count; i++)
                {
                    ThingDef td = allThings[i];
                    if (td == null) continue;
                    if (IsRWoMOwnedBench(td) || BenchWorkerDiagnostics.IsRegisteredBench(td))
                        cachedSupportedBenches.Add(td);
                }
            }
        }

        internal static bool IsRWoMOwnedBench(ThingDef def)
        {
            if (def == null) return false;
            string pkg = def.modContentPack?.PackageId;
            if (string.IsNullOrEmpty(pkg)) return false;
            return pkg.StartsWith("torann.arimworldofmagic", StringComparison.OrdinalIgnoreCase)
                || pkg.StartsWith("huginn.rwom.", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsMagicBillWorkGiver(WorkGiverDef wg)
        {
            if (wg == null) return false;
            if (wg.giverClass == typeof(WorkGiver_DoMagicBill)) return true;
            if (wg.giverClass != null && wg.giverClass.IsSubclassOf(typeof(WorkGiver_DoMagicBill))) return true;
            if (wg.workType?.defName == "TM_Magic") return true;
            if (wg.requiredCapacities != null)
            {
                for (int i = 0; i < wg.requiredCapacities.Count; i++)
                {
                    if (wg.requiredCapacities[i]?.defName == "MagicManipulation")
                        return true;
                }
            }
            return false;
        }

        public static List<WorkGiverDef> FindWorkGiversForBench(ThingDef benchDef)
        {
            var result = new List<WorkGiverDef>();
            if (benchDef == null) return result;
            List<WorkGiverDef> allWg = DefDatabase<WorkGiverDef>.AllDefsListForReading;
            if (allWg == null) return result;
            for (int i = 0; i < allWg.Count; i++)
            {
                WorkGiverDef wg = allWg[i];
                if (wg?.fixedBillGiverDefs == null || wg.giverClass == null) continue;
                if (!wg.fixedBillGiverDefs.Contains(benchDef)) continue;
                if (wg.giverClass == typeof(WorkGiver_DoBill) || wg.giverClass.IsSubclassOf(typeof(WorkGiver_DoBill)))
                    result.Add(wg);
            }
            return result;
        }

        /// <summary>
        /// Pure read-only evaluation of bench state and every eligible colony pawn.
        /// When selectedBill is specified, evaluation focuses on that specific bill.
        /// Never mutates magic circles, bill stacks, reservations, or JobFailReason state.
        /// </summary>
        public static BenchWorkerReport InspectBench(Thing bench, bool includeNonHumanlike = false, Bill selectedBill = null)
        {
            var report = new BenchWorkerReport { Bench = bench };
            if (bench == null) return report;

            report.WorkGivers = FindWorkGiversForBench(bench.def);
            if (report.WorkGivers.Count == 0)
                report.BenchIssues.Add(Tr("TM_BenchWorkers_NoWorkGiver", "No WorkGiverDef covers this bench (fixedBillGiverDefs)."));

            if (bench.IsBurning())
                report.BenchIssues.Add(Tr("TM_BenchWorkers_Burning", "Bench is burning."));

            IBillGiver billGiver = bench as IBillGiver;
            if (billGiver != null)
            {
                if (!SafeUsableAfterFueling(billGiver))
                    report.BenchIssues.Add(Tr("TM_BenchWorkers_UnusableAfterFuel", "Bench is not usable for bills (fuel, power, or mod patch)."));

                BillStack stack = billGiver.BillStack;
                if (stack == null || stack.Count == 0)
                {
                    report.BenchIssues.Add(Tr("TM_BenchWorkers_NoBills", "No bills queued at this bench."));
                }
                else
                {
                    for (int i = 0; i < stack.Count; i++)
                    {
                        Bill bill = stack[i];
                        if (bill?.recipe != null && SafeShouldDoNow(bill))
                            report.ActiveBills.Add(bill);
                    }

                    if (selectedBill != null && ContainsBill(stack, selectedBill))
                        report.SelectedBill = selectedBill;

                    if (report.SelectedBill != null)
                    {
                        if (!SafeShouldDoNow(report.SelectedBill))
                            report.BenchIssues.Add(Tr("TM_BenchWorkers_BillInactive", "{0}: bill is currently inactive (paused, suspended, or count reached)", SafeBillLabel(report.SelectedBill)));
                    }
                    else if (!SafeAnyShouldDoNow(stack))
                    {
                        report.BenchIssues.Add(Tr("TM_BenchWorkers_NoActiveBills", "No active bills (paused, suspended, count reached, or blocked by a mod patch on AnyShouldDoNow)."));
                    }

                    List<Bill> billsForIngredients = report.SelectedBill != null
                        ? new List<Bill> { report.SelectedBill }
                        : report.ActiveBills;
                    CheckBillsIngredientsReadOnly(bench, billsForIngredients, report.BenchIssues);
                }
            }

            if (bench is Building_TMMagicCircleBase circle && circle.IsActive)
                report.BenchIssues.Add(Tr("TM_BenchWorkers_CircleActive", "Magic circle ritual is already active."));

            BenchWorkerDiagnostics.CollectHooks(bench, report.HookLines);

            Map map = bench.Map;
            if (map?.mapPawns == null) return report;

            List<Pawn> candidates = new List<Pawn>();
            var colonists = map.mapPawns.FreeColonists;
            if (colonists != null) candidates.AddRange(colonists);

            if (includeNonHumanlike)
            {
                var all = map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayerSilentFail);
                if (all != null)
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        Pawn p = all[i];
                        if (p != null && !candidates.Contains(p))
                            candidates.Add(p);
                    }
                }
            }

            WorkGiverDef primaryWg = report.WorkGivers.Count > 0 ? report.WorkGivers[0] : null;
            for (int i = 0; i < candidates.Count; i++)
            {
                Pawn pawn = candidates[i];
                if (pawn == null) continue;
                BenchWorkerEntry entry = EvaluatePawn(bench, billGiver, pawn, primaryWg, report.SelectedBill);
                if (entry.CanWork) report.CanWork.Add(entry);
                else report.Blocked.Add(entry);
            }

            report.CanWork.Sort((a, b) => string.Compare(a.Pawn.LabelShortCap, b.Pawn.LabelShortCap, StringComparison.CurrentCultureIgnoreCase));
            report.Blocked.Sort((a, b) => string.Compare(a.Pawn.LabelShortCap, b.Pawn.LabelShortCap, StringComparison.CurrentCultureIgnoreCase));
            return report;
        }

        public static BenchWorkerEntry EvaluatePawn(Thing bench, IBillGiver billGiver, Pawn pawn, WorkGiverDef wgDef, Bill selectedBill = null)
        {
            var entry = new BenchWorkerEntry { Pawn = pawn };
            var reasons = entry.Reasons;

            if (pawn.Dead)
            {
                reasons.Add(Tr("TM_BenchWorkers_Dead", "Dead"));
                entry.CanWork = false;
                return entry;
            }
            if (pawn.Downed)
                reasons.Add(Tr("TM_BenchWorkers_Downed", "Downed"));
            if (pawn.Drafted && (wgDef == null || !wgDef.canBeDoneWhileDrafted))
                reasons.Add(Tr("TM_BenchWorkers_Drafted", "Drafted"));

            if (wgDef != null)
            {
                if (wgDef.requiredCapacities != null && pawn.health?.capacities != null)
                {
                    for (int i = 0; i < wgDef.requiredCapacities.Count; i++)
                    {
                        PawnCapacityDef cap = wgDef.requiredCapacities[i];
                        if (cap != null && !pawn.health.capacities.CapableOf(cap))
                            reasons.Add(Tr("TM_BenchWorkers_MissingCapacity", "Missing capacity: {0}", cap.LabelCap));
                    }
                }

                WorkTypeDef wt = wgDef.workType;
                if (wt != null)
                {
                    if (pawn.WorkTypeIsDisabled(wt))
                        reasons.Add(Tr("TM_BenchWorkers_WorkTypeDisabled", "Work type disabled: {0} ({1})", wt.labelShort.CapitalizeFirst(), wt.defName));
                    else if (pawn.workSettings != null && pawn.workSettings.GetPriority(wt) == 0)
                        reasons.Add(Tr("TM_BenchWorkers_WorkTypeUnassigned", "Work type turned off in Work tab: {0} ({1})", wt.labelShort.CapitalizeFirst(), wt.defName));
                }

                bool usesMagicGiver = wgDef.giverClass == typeof(WorkGiver_DoMagicBill)
                    || (wgDef.giverClass != null && wgDef.giverClass.IsSubclassOf(typeof(WorkGiver_DoMagicBill)));
                if (usesMagicGiver)
                {
                    if (TM_Calc.IsSpirit(pawn))
                        reasons.Add(Tr("TM_BenchWorkers_IsSpirit", "Spirits cannot use this bench."));

                    if (!(bench is Building_TMMagicCircle))
                    {
                        CompAbilityUserMagic compMagic = pawn.GetCompAbilityUserMagic();
                        if (compMagic?.Mana != null && compMagic.Mana.CurLevel < MinimumArcaneForgeMana)
                        {
                            string cur = (compMagic.Mana.CurLevel * 100f).ToString("0.##");
                            reasons.Add(Tr("TM_BenchWorkers_LowMana", "Not enough mana: {0} / 50", cur));
                        }
                    }
                }
            }

            if (SafeIsForbidden(bench, pawn))
            {
                Area area = pawn.playerSettings?.EffectiveAreaRestrictionInPawnCurrentMap;
                if (area != null && !bench.Position.InAllowedArea(pawn))
                    reasons.Add(Tr("TM_BenchWorkers_OutsideArea", "Outside allowed area: {0}", area.Label));
                else
                    reasons.Add(Tr("TM_BenchWorkers_Forbidden", "Forbidden (red X)"));
            }

            if (bench.Spawned && pawn.Map == bench.Map)
            {
                ReservationManager resMgr = bench.Map?.reservationManager;
                if (resMgr != null && !pawn.CanReserve(bench, 1, -1, null, true))
                {
                    Pawn reserver = resMgr.FirstRespectedReserver(bench, pawn);
                    if (reserver != null && reserver != pawn)
                        reasons.Add(Tr("TM_BenchWorkers_ReservedBy", "Reserved by {0}", reserver.LabelShortCap));
                    else
                        reasons.Add(Tr("TM_BenchWorkers_CannotReserve", "Cannot reserve bench"));
                }

                if (!pawn.CanReach(bench, PathEndMode.InteractionCell, Danger.Deadly))
                    reasons.Add(Tr("TM_BenchWorkers_NoPath", "No path to bench"));
            }

            // Evaluate specific bill or all active bills (read-only)
            if (selectedBill != null)
            {
                BenchBillStatus status = EvaluateBillForPawn(selectedBill, pawn, wgDef, checkActive: true);
                entry.BillStatuses.Add(status);
                if (!status.CanStart)
                    reasons.AddRange(status.Reasons);
            }
            else
            {
                BillStack stack = billGiver?.BillStack;
                if (stack != null && stack.Count > 0)
                {
                    bool anyRunnableBill = false;
                    var billBlockNotes = new List<string>();
                    for (int i = 0; i < stack.Count; i++)
                    {
                        Bill bill = stack[i];
                        if (bill?.recipe == null || !SafeShouldDoNow(bill)) continue;
                        BenchBillStatus status = EvaluateBillForPawn(bill, pawn, wgDef, checkActive: false);
                        entry.BillStatuses.Add(status);
                        if (status.CanStart)
                            anyRunnableBill = true;
                        else
                            billBlockNotes.AddRange(status.Reasons);
                    }

                    if (!anyRunnableBill && billBlockNotes.Count > 0)
                        reasons.AddRange(billBlockNotes);
                }
            }

            BenchWorkerDiagnostics.RunChecks(bench, pawn, wgDef, reasons);

            entry.CanWork = reasons.Count == 0;
            return entry;
        }

        public static BenchBillStatus EvaluateBillForPawn(Bill bill, Pawn pawn, WorkGiverDef wgDef, bool checkActive = true)
        {
            string billLabel = SafeBillLabel(bill);
            var status = new BenchBillStatus { Bill = bill, Label = billLabel };
            if (bill?.recipe == null)
            {
                status.CanStart = false;
                return status;
            }

            if (checkActive && !SafeShouldDoNow(bill))
                status.Reasons.Add(Tr("TM_BenchWorkers_BillInactive", "{0}: bill is currently inactive (paused, suspended, or count reached)", billLabel));

            RecipeDef recipe = bill.recipe;
            if (bill.PawnRestriction != null && bill.PawnRestriction != pawn)
            {
                status.Reasons.Add(Tr("TM_BenchWorkers_BillWrongPawn", "{0}: assigned only to {1}", billLabel, bill.PawnRestriction.LabelShortCap));
            }
            if (bill.SlavesOnly && !pawn.IsSlave)
            {
                status.Reasons.Add(Tr("TM_BenchWorkers_BillSlavesOnly", "{0}: slaves only", billLabel));
            }
            if (bill.MechsOnly && !(pawn.RaceProps?.IsMechanoid ?? false))
            {
                status.Reasons.Add(Tr("TM_BenchWorkers_BillMechsOnly", "{0}: mechanoids only", billLabel));
            }
            if (bill.NonMechsOnly && (pawn.RaceProps?.IsMechanoid ?? false))
            {
                status.Reasons.Add(Tr("TM_BenchWorkers_BillNonMechsOnly", "{0}: non-mechanoids only", billLabel));
            }

            if (wgDef != null && recipe.requiredGiverWorkType != null && recipe.requiredGiverWorkType != wgDef.workType)
            {
                status.Reasons.Add(Tr("TM_BenchWorkers_BillWorkTypeMismatch", "{0}: requires work type {1}, bench uses {2}",
                    billLabel, recipe.requiredGiverWorkType.defName, wgDef.workType?.defName ?? "?"));
            }

            SkillRequirement skillReq = recipe.FirstSkillRequirementPawnDoesntSatisfy(pawn);
            if (skillReq != null)
            {
                int pawnLvl = pawn.skills?.GetSkill(skillReq.skill)?.Level ?? 0;
                status.Reasons.Add(Tr("TM_BenchWorkers_BillSkillTooLow", "{0}: {1} {2}/{3}",
                    billLabel, skillReq.skill.LabelCap, pawnLvl.ToString(), skillReq.minLevel.ToString()));
            }
            else if (recipe.workSkill != null && pawn.skills != null)
            {
                SkillRecord rec = pawn.skills.GetSkill(recipe.workSkill);
                if (rec != null && (rec.Level < bill.allowedSkillRange.min || rec.Level > bill.allowedSkillRange.max))
                {
                    status.Reasons.Add(Tr("TM_BenchWorkers_BillSkillOutOfRange", "{0}: {1} {2} (allowed {3}-{4})",
                        billLabel, recipe.workSkill.LabelCap, rec.Level.ToString(),
                        bill.allowedSkillRange.min.ToString(), bill.allowedSkillRange.max.ToString()));
                }
            }

            int beforeAllowedCheck = status.Reasons.Count;
            string prevCustom = JobFailReason.CustomJobString;
            string prevReason = JobFailReason.Reason;
            try
            {
                JobFailReason.Clear();
                if (!bill.PawnAllowedToStartAnew(pawn))
                {
                    string reason = JobFailReason.Reason;
                    if (!string.IsNullOrEmpty(reason))
                    {
                        status.Reasons.Add(Tr("TM_BenchWorkers_BillDisallowed", "{0}: blocked by bill or mod patch ({1})", billLabel, reason));
                    }
                    else if (beforeAllowedCheck == 0)
                    {
                        status.Reasons.Add(Tr("TM_BenchWorkers_BillDisallowedSilent", "{0}: blocked by bill or mod patch (no reason reported)", billLabel));
                    }
                }
            }
            catch (Exception ex)
            {
                status.Reasons.Add(Tr("TM_BenchWorkers_BillDisallowed", "{0}: blocked by bill or mod patch ({1})", billLabel, ex.Message));
            }
            finally
            {
                if (!string.IsNullOrEmpty(prevReason))
                    JobFailReason.Is(prevReason, prevCustom);
                else
                    JobFailReason.Clear();
            }

            status.CanStart = status.Reasons.Count == 0;
            return status;
        }

        internal static void CheckBillsIngredientsReadOnly(Thing bench, List<Bill> bills, List<string> issues)
        {
            if (bench == null || !bench.Spawned || bench.Map?.listerThings == null || bills == null || bills.Count == 0)
                return;

            List<Thing> haulables = null;
            for (int i = 0; i < bills.Count; i++)
            {
                Bill bill = bills[i];
                RecipeDef recipe = bill?.recipe;
                if (recipe?.ingredients == null || recipe.ingredients.Count == 0) continue;

                if (haulables == null)
                    haulables = bench.Map.listerThings.ThingsMatching(ThingRequest.ForGroup(ThingRequestGroup.HaulableEver));
                if (haulables == null) return;

                string billLabel = SafeBillLabel(bill);
                float radiusSq = bill.ingredientSearchRadius * bill.ingredientSearchRadius;
                Faction playerFaction = Faction.OfPlayerSilentFail;

                for (int j = 0; j < recipe.ingredients.Count; j++)
                {
                    IngredientCount ing = recipe.ingredients[j];
                    if (ing?.filter == null) continue;
                    float needed = ing.GetBaseCount();
                    if (needed <= 0f) continue;

                    float allowedInRange = 0f;
                    float forbiddenInRange = 0f;
                    float allowedOutOfRange = 0f;
                    var valueGetter = recipe.IngredientValueGetter;

                    for (int k = 0; k < haulables.Count; k++)
                    {
                        Thing t = haulables[k];
                        if (t == null || !t.Spawned || t.Destroyed) continue;
                        if (!ing.filter.Allows(t)) continue;
                        if (!bill.IsFixedOrAllowedIngredient(t)) continue;

                        float val = (valueGetter != null ? valueGetter.ValuePerUnitOf(t.def) : 1f) * t.stackCount;
                        if (val <= 0f) continue;

                        bool inRange = (t.Position - bench.Position).LengthHorizontalSquared <= radiusSq;
                        bool isForbid = playerFaction != null && t.IsForbidden(playerFaction);
                        if (inRange)
                        {
                            if (isForbid) forbiddenInRange += val;
                            else allowedInRange += val;
                        }
                        else if (!isForbid)
                        {
                            allowedOutOfRange += val;
                        }
                    }

                    if (allowedInRange + 0.001f >= needed) continue;

                    string ingLabel = ing.SummaryFilterFirst ?? ing.Summary ?? "?";
                    string haveStr = allowedInRange.ToString("0.##");
                    string needStr = needed.ToString("0.##");
                    if (allowedInRange + forbiddenInRange + 0.001f >= needed)
                    {
                        issues.Add(Tr("TM_BenchWorkers_BillIngredientForbidden",
                            "{0}: ingredient {1} is in range but forbidden ({2}/{3})",
                            billLabel, ingLabel, haveStr, needStr));
                    }
                    else if (allowedInRange + allowedOutOfRange + 0.001f >= needed)
                    {
                        issues.Add(Tr("TM_BenchWorkers_BillIngredientOutOfRange",
                            "{0}: ingredient {1} is outside search radius {2} ({3}/{4})",
                            billLabel, ingLabel, bill.ingredientSearchRadius.ToString("0"), haveStr, needStr));
                    }
                    else
                    {
                        issues.Add(Tr("TM_BenchWorkers_BillMissingIngredient",
                            "{0}: missing ingredient {1} ({2}/{3})",
                            billLabel, ingLabel, haveStr, needStr));
                    }
                }
            }
        }

        private static bool ContainsBill(BillStack stack, Bill target)
        {
            if (stack == null || target == null) return false;
            for (int i = 0; i < stack.Count; i++)
            {
                if (ReferenceEquals(stack[i], target))
                    return true;
            }
            return false;
        }

        private static bool SafeShouldDoNow(Bill bill)
        {
            try { return bill != null && bill.ShouldDoNow(); }
            catch { return false; }
        }

        private static string SafeBillLabel(Bill bill)
        {
            try { return bill?.LabelCap ?? bill?.recipe?.LabelCap ?? "?"; }
            catch { return bill?.recipe?.defName ?? "?"; }
        }

        private static bool SafeIsForbidden(Thing bench, Pawn pawn)
        {
            try { return bench.IsForbidden(pawn); }
            catch { return false; }
        }

        private static bool SafeUsableAfterFueling(IBillGiver billGiver)
        {
            try { return billGiver.UsableForBillsAfterFueling(); }
            catch { return false; }
        }

        private static bool SafeAnyShouldDoNow(BillStack stack)
        {
            try { return stack.AnyShouldDoNow; }
            catch { return false; }
        }

        internal static string Tr(string key, string fallback)
        {
            if (LanguageDatabase.activeLanguage != null && key.CanTranslate())
                return key.Translate();
            return fallback;
        }

        internal static string Tr(string key, string fallback, params NamedArgument[] args)
        {
            if (LanguageDatabase.activeLanguage != null && key.CanTranslate())
                return key.Translate(args);
            string[] values = new string[args.Length];
            for (int i = 0; i < args.Length; i++)
                values[i] = args[i].arg?.ToString() ?? string.Empty;
            return string.Format(fallback, values);
        }
    }

    public sealed class Dialog_BenchWorkers : Window
    {
        private readonly Thing bench;
        private BenchWorkerReport report;
        private Vector2 scrollPos;
        private string search = string.Empty;
        private Bill selectedBill;
        private bool onlyBlocked;
        private bool includeNonHumanlike;
        private bool showHooks;

        public override Vector2 InitialSize => new Vector2(820f, 620f);

        public Dialog_BenchWorkers(Thing bench)
        {
            this.bench = bench;
            doCloseX = true;
            draggable = true;
            resizeable = true;
            forcePause = false;
            absorbInputAroundWindow = false;
            showHooks = Prefs.DevMode;
            Rebuild();
        }

        private void Rebuild()
        {
            report = BenchWorkerInspector.InspectBench(bench, includeNonHumanlike, selectedBill);
            selectedBill = report.SelectedBill;
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (bench == null || bench.Destroyed)
            {
                Close();
                return;
            }

            float y = 0f;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, inRect.width - 144f, 32f),
                BenchWorkerInspector.Tr("TM_BenchWorkers_Title", "Workers: {0}", bench.LabelCap));
            Text.Font = GameFont.Small;

            if (Widgets.ButtonText(new Rect(inRect.width - 134f, y, 96f, 28f),
                BenchWorkerInspector.Tr("TM_BenchWorkers_Refresh", "Refresh")))
            {
                Rebuild();
            }
            y += 34f;

            string summary = BenchWorkerInspector.Tr("TM_BenchWorkers_Summary", "Can work: {0}  |  Blocked: {1}",
                report.CanWork.Count.ToString(), report.Blocked.Count.ToString());
            if (report.WorkGivers.Count > 0)
            {
                WorkGiverDef wg = report.WorkGivers[0];
                summary += "   •   " + BenchWorkerInspector.Tr("TM_BenchWorkers_WorkGiverHeader", "WorkGiver: {0} ({1})",
                    wg.defName, wg.workType?.defName ?? "?");
            }
            GUI.color = new Color(0.85f, 0.9f, 1f);
            Widgets.Label(new Rect(0f, y, inRect.width, 22f), summary);
            GUI.color = Color.white;
            y += 26f;

            // Active recipe selector row
            string recipeBtnLabel = selectedBill != null
                ? BenchWorkerInspector.Tr("TM_BenchWorkers_RecipeFilterOne", "Recipe: {0}", selectedBill.LabelCap)
                : BenchWorkerInspector.Tr("TM_BenchWorkers_RecipeFilterAll", "Recipe: All active ({0})", report.ActiveBills.Count.ToString());
            if (Widgets.ButtonText(new Rect(0f, y, inRect.width, 26f), recipeBtnLabel))
            {
                var options = new List<FloatMenuOption>
                {
                    new FloatMenuOption(
                        BenchWorkerInspector.Tr("TM_BenchWorkers_RecipeFilterAll", "Recipe: All active ({0})", report.ActiveBills.Count.ToString()),
                        () =>
                        {
                            selectedBill = null;
                            scrollPos = Vector2.zero;
                            Rebuild();
                        })
                };
                for (int i = 0; i < report.ActiveBills.Count; i++)
                {
                    Bill b = report.ActiveBills[i];
                    options.Add(new FloatMenuOption(b.LabelCap, () =>
                    {
                        selectedBill = b;
                        scrollPos = Vector2.zero;
                        Rebuild();
                    }));
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }
            y += 32f;

            // Filter bar
            float searchW = Mathf.Min(190f, inRect.width * 0.25f);
            search = Widgets.TextField(new Rect(0f, y + 1f, searchW, 24f), search);
            if (string.IsNullOrEmpty(search))
            {
                GUI.color = Color.gray;
                Widgets.Label(new Rect(6f, y + 3f, searchW - 10f, 20f), BenchWorkerInspector.Tr("TM_BenchWorkers_Search", "Search..."));
                GUI.color = Color.white;
            }

            float fx = searchW + 14f;
            float avail = inRect.width - fx - 12f;
            float onlyW = Mathf.Round(avail * 0.26f);
            float nonHumanW = Mathf.Round(avail * 0.44f);
            float hooksW = avail - onlyW - nonHumanW;
            Widgets.CheckboxLabeled(new Rect(fx, y, onlyW, 26f),
                BenchWorkerInspector.Tr("TM_BenchWorkers_OnlyBlocked", "Only blocked"), ref onlyBlocked);
            bool prevNonHuman = includeNonHumanlike;
            Widgets.CheckboxLabeled(new Rect(fx + onlyW + 6f, y, nonHumanW, 26f),
                BenchWorkerInspector.Tr("TM_BenchWorkers_IncludeNonHuman", "Include golems / non-humanlike"), ref includeNonHumanlike);
            if (includeNonHumanlike != prevNonHuman)
                Rebuild();
            Widgets.CheckboxLabeled(new Rect(fx + onlyW + nonHumanW + 12f, y, hooksW, 26f),
                BenchWorkerInspector.Tr("TM_BenchWorkers_ShowHooks", "Show mod hooks"), ref showHooks);
            y += 34f;

            Rect outRect = new Rect(0f, y, inRect.width, inRect.height - y);
            float viewW = outRect.width - 18f;
            float contentH = EstimateContentHeight(viewW);
            Rect viewRect = new Rect(0f, 0f, viewW, Mathf.Max(outRect.height, contentH));

            Widgets.BeginScrollView(outRect, ref scrollPos, viewRect);
            float cy = 0f;

            if (report.BenchIssues.Count > 0)
            {
                DrawSectionHeader(BenchWorkerInspector.Tr("TM_BenchWorkers_BenchIssues", "Bench issues"),
                    new Color(1f, 0.72f, 0.35f), viewW, ref cy);
                for (int i = 0; i < report.BenchIssues.Count; i++)
                    DrawBulletLine(report.BenchIssues[i], new Color(1f, 0.85f, 0.55f), viewW, ref cy);
                cy += 8f;
            }

            if (showHooks)
            {
                DrawSectionHeader(BenchWorkerInspector.Tr("TM_BenchWorkers_ModHooks", "Mod hooks affecting bills"),
                    new Color(0.75f, 0.85f, 1f), viewW, ref cy);
                if (report.HookLines.Count == 0)
                    DrawBulletLine(BenchWorkerInspector.Tr("TM_BenchWorkers_NoHooks", "No external Harmony patches detected on bill checks."), Color.gray, viewW, ref cy);
                else
                {
                    for (int i = 0; i < report.HookLines.Count; i++)
                        DrawBulletLine(report.HookLines[i], new Color(0.85f, 0.85f, 0.9f), viewW, ref cy);
                }
                cy += 8f;
            }

            bool showPerBill = selectedBill == null && report.ActiveBills.Count > 1;
            if (!onlyBlocked)
            {
                DrawSectionHeader(BenchWorkerInspector.Tr("TM_BenchWorkers_CanWork", "Can work") + $" ({report.CanWork.Count})",
                    new Color(0.55f, 0.92f, 0.55f), viewW, ref cy);
                int drawn = 0;
                for (int i = 0; i < report.CanWork.Count; i++)
                {
                    BenchWorkerEntry e = report.CanWork[i];
                    if (!MatchesSearch(e)) continue;
                    DrawPawnRow(e, new Color(0.55f, 0.92f, 0.55f), showPerBill, viewW, ref cy);
                    drawn++;
                }
                if (drawn == 0)
                    DrawBulletLine(BenchWorkerInspector.Tr("TM_BenchWorkers_None", "(none)"), Color.gray, viewW, ref cy);
                cy += 8f;
            }

            DrawSectionHeader(BenchWorkerInspector.Tr("TM_BenchWorkers_Blocked", "Cannot work") + $" ({report.Blocked.Count})",
                new Color(1f, 0.55f, 0.45f), viewW, ref cy);
            int blockedDrawn = 0;
            for (int i = 0; i < report.Blocked.Count; i++)
            {
                BenchWorkerEntry e = report.Blocked[i];
                if (!MatchesSearch(e)) continue;
                DrawPawnRow(e, new Color(1f, 0.65f, 0.55f), showPerBill, viewW, ref cy);
                blockedDrawn++;
            }
            if (blockedDrawn == 0)
                DrawBulletLine(BenchWorkerInspector.Tr("TM_BenchWorkers_None", "(none)"), Color.gray, viewW, ref cy);

            Widgets.EndScrollView();
        }

        private bool MatchesSearch(BenchWorkerEntry entry)
        {
            if (string.IsNullOrWhiteSpace(search)) return true;
            if (entry.Pawn.LabelShortCap.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            for (int i = 0; i < entry.Reasons.Count; i++)
            {
                if (entry.Reasons[i].IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            for (int i = 0; i < entry.BillStatuses.Count; i++)
            {
                BenchBillStatus bs = entry.BillStatuses[i];
                if (bs.Label != null && bs.Label.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
                for (int j = 0; j < bs.Reasons.Count; j++)
                {
                    if (bs.Reasons[j].IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            return false;
        }

        private float EstimateContentHeight(float viewW)
        {
            float h = 40f;
            if (report.BenchIssues.Count > 0) h += 30f + report.BenchIssues.Count * 24f;
            if (showHooks) h += 30f + Mathf.Max(1, report.HookLines.Count) * 24f;
            bool showPerBill = selectedBill == null && report.ActiveBills.Count > 1;
            if (!onlyBlocked)
            {
                h += 30f + Mathf.Max(1, report.CanWork.Count) * 28f;
                if (showPerBill)
                {
                    for (int i = 0; i < report.CanWork.Count; i++)
                        h += report.CanWork[i].BillStatuses.Count * 20f;
                }
            }
            h += 30f + Mathf.Max(1, report.Blocked.Count) * 48f;
            for (int i = 0; i < report.Blocked.Count; i++)
            {
                h += report.Blocked[i].Reasons.Count * 20f;
                if (showPerBill) h += report.Blocked[i].BillStatuses.Count * 20f;
            }
            return h;
        }

        private static void DrawSectionHeader(string label, Color color, float width, ref float y)
        {
            Widgets.DrawBoxSolid(new Rect(0f, y, width, 24f), new Color(1f, 1f, 1f, 0.06f));
            GUI.color = color;
            Widgets.Label(new Rect(8f, y + 2f, width - 16f, 20f), label);
            GUI.color = Color.white;
            y += 28f;
        }

        private static void DrawBulletLine(string text, Color color, float width, ref float y)
        {
            float h = Mathf.Max(20f, Text.CalcHeight("• " + text, width - 16f));
            GUI.color = color;
            Widgets.Label(new Rect(10f, y, width - 16f, h), "• " + text);
            GUI.color = Color.white;
            y += h + 2f;
        }

        private static void DrawPawnRow(BenchWorkerEntry entry, Color titleColor, bool showPerBill, float width, ref float y)
        {
            var billLines = new List<KeyValuePair<string, Color>>();
            if (showPerBill && entry.BillStatuses.Count > 0)
            {
                for (int i = 0; i < entry.BillStatuses.Count; i++)
                {
                    BenchBillStatus bs = entry.BillStatuses[i];
                    if (bs.CanStart)
                        billLines.Add(new KeyValuePair<string, Color>("  ✓ " + bs.Label, new Color(0.65f, 0.90f, 0.65f)));
                    else
                    {
                        string detail = bs.Reasons.Count > 0 ? string.Join("; ", bs.Reasons) : bs.Label;
                        billLines.Add(new KeyValuePair<string, Color>("  ✗ " + detail, new Color(1f, 0.68f, 0.58f)));
                    }
                }
            }

            float reasonsH = 0f;
            for (int i = 0; i < entry.Reasons.Count; i++)
                reasonsH += Mathf.Max(18f, Text.CalcHeight("  - " + entry.Reasons[i], width - 28f));
            for (int i = 0; i < billLines.Count; i++)
                reasonsH += Mathf.Max(18f, Text.CalcHeight(billLines[i].Key, width - 28f));

            float rowH = 22f + reasonsH + 4f;
            Rect row = new Rect(4f, y, width - 8f, rowH);
            if (Mouse.IsOver(row))
                Widgets.DrawHighlight(row);

            GUI.color = titleColor;
            Widgets.Label(new Rect(10f, y + 1f, width - 24f, 20f), entry.Pawn.LabelCap);
            GUI.color = Color.white;
            float ry = y + 21f;

            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.92f, 0.88f, 0.82f);
            for (int i = 0; i < entry.Reasons.Count; i++)
            {
                string line = "  - " + entry.Reasons[i];
                float lh = Mathf.Max(18f, Text.CalcHeight(line, width - 28f));
                Widgets.Label(new Rect(16f, ry, width - 28f, lh), line);
                ry += lh;
            }
            for (int i = 0; i < billLines.Count; i++)
            {
                GUI.color = billLines[i].Value;
                float lh = Mathf.Max(18f, Text.CalcHeight(billLines[i].Key, width - 28f));
                Widgets.Label(new Rect(16f, ry, width - 28f, lh), billLines[i].Key);
                ry += lh;
            }
            GUI.color = Color.white;
            Text.Font = GameFont.Small;

            if (Widgets.ButtonInvisible(row) && entry.Pawn != null)
            {
                CameraJumper.TryJumpAndSelect(entry.Pawn);
            }

            y += rowH + 2f;
        }
    }
}
