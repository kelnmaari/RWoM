using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace TorannMagic.Factions
{
    // These are map loot, deliberately independent of trader stock generators.
    public static class FactionSettlementSupplies
    {
        public sealed class Supply
        {
            public readonly string DefName;
            public readonly int Count;
            public readonly string StuffName;
            public Supply(string defName, int count = 1, string stuffName = null)
            { DefName = defName; Count = count; StuffName = stuffName; }
        }

        public static IReadOnlyList<Supply> Profile(string factionDefName)
        {
            switch (factionDefName)
            {
                case "TM_DarkCoven":
                    return new[] { new Supply("BookOfNecromancer"), new Supply("SpellOf_ArcaneBolt"),
                        new Supply("TM_FireWand"), new Supply("TM_DiscipleHood", 1, "Cloth"), new Supply("RawMagicyte", 45) };
                case "TM_WarriorOrder":
                    return new[] { new Supply("BookOfGladiator"), new Supply("SkillOf_HeavyBlow"),
                        new Supply("MeleeWeapon_LongSword", 1, "Steel"), new Supply("Apparel_PlateArmor", 1, "Steel"), new Supply("RawMagicyte", 20) };
                case "TM_AssassinGuild":
                    return new[] { new Supply("BookOfBladedancer"), new Supply("SpellOf_Blink"),
                        new Supply("SkillOf_ThrowingKnife"), new Supply("MeleeWeapon_Knife", 1, "Steel"), new Supply("RawMagicyte", 30) };
                default: return Array.Empty<Supply>();
            }
        }

        // Public to permit the native acceptance harness to exercise the real path.
        // Generation ownership is mandatory even for direct callers: loaded maps
        // never become eligible simply because an older save lacks the component.
        public static int AddGeneratedSupplies(Map map, CellRect settlementRect)
        {
            if (map == null || MapGenerator.mapBeingGenerated != map || !(map.Parent is Settlement)
                || map.ParentFaction == null || map.ParentFaction.IsPlayer) return 0;
            IReadOnlyList<Supply> supplies = Profile(map.ParentFaction.def.defName);
            if (supplies.Count == 0) return 0;
            var record = map.GetComponent<FactionSettlementSupplyRecord>();
            var worldRecord = Find.World?.GetComponent<FactionSettlementSupplyWorldRecord>();
            if (worldRecord == null || !worldRecord.TryConsume((Settlement)map.Parent, record)) return 0;
            // Commit before any placement. An exception or later loot destruction
            // must not turn a repeated generation callback into a refill.
            settlementRect.ClipInsideMap(map);
            var existingStock = settlementRect.Cells.Where(c => c.Roofed(map)
                && c.GetThingList(map).Any(t => t.def.category == ThingCategory.Item)).ToList();
            var cells = settlementRect.Cells.Where(c => c.Standable(map) && c.Roofed(map)
                && c.GetThingList(map).Count == 0)
                .OrderBy(c => existingStock.Count == 0 ? c.DistanceToSquared(settlementRect.CenterCell)
                    : existingStock.Min(stock => c.DistanceToSquared(stock))).ToList();
            int placed = 0;
            foreach (Supply supply in supplies)
            {
                if (cells.Count == 0) break;
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(supply.DefName);
                if (def == null || def.category != ThingCategory.Item) continue;
                ThingDef stuff = null;
                if (def.MadeFromStuff)
                {
                    stuff = supply.StuffName == null ? GenStuff.DefaultStuffFor(def)
                        : DefDatabase<ThingDef>.GetNamedSilentFail(supply.StuffName);
                    if (stuff == null || !GenStuff.AllowedStuffsFor(def).Contains(stuff)) continue;
                }
                Thing thing = ThingMaker.MakeThing(def, stuff);
                thing.stackCount = Math.Min(Math.Max(1, supply.Count), def.stackLimit);
                thing.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Outsider);
                IntVec3 cell = cells[0];
                cells.RemoveAt(0);
                GenSpawn.Spawn(thing, cell, map);
                thing.SetForbidden(true, false);
                placed++;
                record.PlacedCount++;
            }
            return placed;
        }
    }

    public sealed class FactionSettlementSupplyRecord : MapComponent
    {
        public bool Consumed;
        public int PlacedCount;
        public FactionSettlementSupplyRecord(Map map) : base(map) { }
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            // Old generated maps may lack this entire component, not just its
            // field. Promote their existence to the world ledger after loading.
            // Otherwise retreat would discard the map-only receipt and revisit
            // could create fresh supplies on the same surviving Settlement.
            if (map == null || MapGenerator.mapBeingGenerated == map || !(map.Parent is Settlement settlement)
                || FactionSettlementSupplies.Profile(map.ParentFaction?.def?.defName).Count == 0) return;
            Consumed = true;
            Find.World?.GetComponent<FactionSettlementSupplyWorldRecord>()?.TryConsume(settlement, this);
        }
        public override void ExposeData()
        {
            base.ExposeData();
            // Missing field on an already saved map is intentionally consumed.
            // New map components bypass loading and retain the false initializer.
            Scribe_Values.Look(ref Consumed, "rwomFactionSettlementSuppliesConsumed", true);
            Scribe_Values.Look(ref PlacedCount, "rwomFactionSettlementSuppliesPlaced", 0);
        }
    }

    // Settlement.ShouldRemoveMapNow deliberately retains the world object when
    // caravans retreat. Its stable world ID, not a Map ID/tile, owns this receipt.
    public sealed class FactionSettlementSupplyWorldRecord : WorldComponent
    {
        private HashSet<int> consumedSettlementIds = new HashSet<int>();
        public FactionSettlementSupplyWorldRecord(World world) : base(world) { }

        public bool TryConsume(Settlement settlement, FactionSettlementSupplyRecord mapRecord)
        {
            if (settlement == null || settlement.ID < 0 || mapRecord == null) return false;
            bool previouslyConsumedOnMap = mapRecord.Consumed;
            bool firstVisit = consumedSettlementIds.Add(settlement.ID);
            // Also mark a regenerated map even when the world receipt rejects it.
            mapRecord.Consumed = true;
            return firstVisit && !previouslyConsumedOnMap;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref consumedSettlementIds, "rwomSuppliedSettlementIds", LookMode.Value);
            if (consumedSettlementIds == null) consumedSettlementIds = new HashSet<int>();
        }
    }

    [HarmonyPatch(typeof(GenStep_Settlement), "ScatterAt")]
    internal static class FactionSettlementSupplyGenerationPatch
    {
        private static void Postfix(GenStep_Settlement __instance, Map map)
        {
            if (__instance.overrideFaction != null && __instance.overrideFaction != map.ParentFaction) return;
            if (MapGenerator.TryGetVar<CellRect>("SettlementRect", out var rect))
                FactionSettlementSupplies.AddGeneratedSupplies(map, rect);
        }
    }
}
