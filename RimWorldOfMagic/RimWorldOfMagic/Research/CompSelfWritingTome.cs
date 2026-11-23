#if RW17
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace TorannMagic.Research
{
    public sealed class CompProperties_SelfWritingTome : CompProperties
    {
        public CompProperties_SelfWritingTome() => compClass = typeof(CompSelfWritingTome);
    }

    public sealed class CompSelfWritingTome : ThingComp
    {
        internal const int PulseInterval = 250;
        internal const string LecternDefName = "TM_SelfWritingLectern";
        private const int BookLimit = 5;
        private const float BaseWorkRate = 0.20f;
        private const float FuelPerDay = 6f;
        private const float FuelPerPulse = FuelPerDay * PulseInterval / GenDate.TicksPerDay;

        private CompRefuelable Tank => parent.GetComp<CompRefuelable>();

        private static float WorkRate(int books) => BaseWorkRate * (1f + Math.Clamp(books, 0, BookLimit) / (float)BookLimit);

        internal static (float points, float fuel) CalculatePulse(int books, float remaining, float fuel, float researchFactor)
        {
            if (!(remaining > 0f) || !(fuel > 0f) || !(researchFactor > 0f)
                || !float.IsFinite(remaining) || !float.IsFinite(fuel) || !float.IsFinite(researchFactor)) return default;
            float maxPoints = PulseInterval * ResearchManager.ResearchPointsPerWorkTick * WorkRate(books) * researchFactor;
            float fraction = Math.Min(1f, Math.Min(remaining / maxPoints, fuel / FuelPerPulse));
            return (Math.Min(remaining, maxPoints * fraction), Math.Min(fuel, FuelPerPulse * fraction));
        }

        internal void Write(ResearchManager manager, ResearchProjectDef project, Room room)
        {
            var tank = Tank;
            float progress = manager.GetProgress(project);
            float multiplier = Find.Storyteller.difficulty.researchSpeedFactor / project.CostFactor(parent.Faction.def.techLevel);
            var work = CalculatePulse(CountBooks(room), project.Cost - progress, tank.Fuel, multiplier);
            if (!(work.fuel > 0f) || progress + work.points <= progress) return;
            tank.ConsumeFuel(work.fuel);
            manager.AddProgress(project, work.points);
        }

        internal static CompSelfWritingTome SelectLectern(ResearchProjectDef project, out Room room)
        {
            room = null;
            var def = DefDatabase<ThingDef>.GetNamedSilentFail(LecternDefName);
            if (def == null) return null;
            CompSelfWritingTome selected = null;
            foreach (var map in Find.Maps)
            foreach (var building in map.listerBuildings.AllBuildingsColonistOfDef(def))
            {
                if (selected != null && building.thingIDNumber >= selected.parent.thingIDNumber) continue;
                var comp = building.TryGetComp<CompSelfWritingTome>();
                if (comp?.TryGetWorkroom(project, out var workroom, out _) != true) continue;
                selected = comp;
                room = workroom;
            }
            return selected;
        }

        private bool TryGetWorkroom(ResearchProjectDef project, out Room room, out string status)
        {
            room = null;
            if (!parent.Spawned || parent.Faction != Faction.OfPlayer || parent.GetComp<CompFlickable>()?.SwitchIsOn == false)
            {
                status = "TM_SelfWritingTomeSwitchedOff";
                return false;
            }
            if (Tank?.HasFuel != true)
            {
                status = "TM_SelfWritingTomeNoFuel";
                return false;
            }
            var candidate = parent.GetRoom();
            if (candidate is { ProperRoom: true, OutdoorsForWork: false })
            {
                foreach (var thing in candidate.ContainedAndAdjacentThings)
                {
                    if (thing is Building_ResearchBench bench && bench.Faction == parent.Faction && bench.GetRoom() == candidate
                        && project.CanBeResearchedAt(bench, ignoreResearchBenchPowerStatus: false))
                    {
                        room = candidate;
                        status = null;
                        return true;
                    }
                }
            }
            status = "TM_SelfWritingTomeNeedsBench";
            return false;
        }

        private Room cachedLibrary;
        private int bookCacheUntil;
        private int cachedBooks;

        private int CountBooks(Room room)
        {
            // A fresh count on every work pulse keeps production tied to the current collection.
            var titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var thing in room.ContainedAndAdjacentThings)
            {
                if (!(thing is Building_Bookcase shelf) || shelf.GetRoom() != room) continue;
                foreach (var book in shelf.HeldBooks)
                {
                    if (book == null || book.Destroyed || string.IsNullOrWhiteSpace(book.Title)) continue;
                    titles.Add(book.Title.Trim());
                    if (titles.Count == BookLimit) return BookLimit;
                }
            }
            return titles.Count;
        }

        public override string CompInspectStringExtra()
        {
            var project = Find.ResearchManager?.GetProject();
            if (project == null || project.baseCost <= 0f) return "TM_SelfWritingTomeNoProject".Translate();
            if (!project.CanStartNow) return "TM_SelfWritingTomeProjectUnavailable".Translate();
            if (!TryGetWorkroom(project, out var room, out string status)) return status.Translate();
            if (SelectLectern(project, out _) != this) return "TM_SelfWritingTomeAnotherActive".Translate();
            int now = Find.TickManager.TicksGame;
            if (room != cachedLibrary || now >= bookCacheUntil)
            {
                cachedLibrary = room;
                cachedBooks = CountBooks(room);
                bookCacheUntil = now + PulseInterval;
            }
            return "TM_SelfWritingTomeActive".Translate(project.LabelCap, cachedBooks, BookLimit, WorkRate(cachedBooks).ToStringPercent());
        }
    }

    public sealed class GameComponent_SelfWritingTome : GameComponent
    {
        public GameComponent_SelfWritingTome(Game game) { }

        public override void GameComponentTick()
        {
            if (Find.TickManager.TicksGame % CompSelfWritingTome.PulseInterval != 0) return;
            var manager = Find.ResearchManager;
            var project = manager?.GetProject();
            if (project == null || project.baseCost <= 0f || !project.CanStartNow) return;
            var lectern = CompSelfWritingTome.SelectLectern(project, out var room);
            lectern?.Write(manager, project, room);
        }
    }
}
#endif
