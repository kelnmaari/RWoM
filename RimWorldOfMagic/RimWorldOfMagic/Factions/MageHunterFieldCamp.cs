using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace TorannMagic.Factions
{
    public sealed class IncidentWorker_MageHunterFieldCamp : IncidentWorker
    {
        protected override bool CanFireNowSub(IncidentParms parms) =>
            base.CanFireNowSub(parms) && parms.target is Map map && map.IsPlayerHome
            && RaidStrategyWorker_MageHunterRaid.SelectQuarry(map) != null
            && map.GetComponent<MageHunterFieldCamp>().CanStart;

        protected override bool TryExecuteWorker(IncidentParms parms) =>
            parms.target is Map map && map.GetComponent<MageHunterFieldCamp>().TryStart(parms.points);
    }

    public sealed class MageHunterFieldCamp : MapComponent
    {
        const int FirstWaveDelay = 1600;
        const int WaveInterval = 2400;
        const int WaveLimit = 3;
        const float DiscoveryRadius = 9f;
        private IntVec3 position = IntVec3.Invalid;
        private Faction faction;
        private float wavePoints;
        private int sent;
        private int nextWave;
        private bool discovered;

        public MageHunterFieldCamp(Map map) : base(map) { }

        private static Faction ActiveHunters => Find.FactionManager.AllFactionsListForReading.FirstOrDefault(candidate =>
            candidate.def.defName == ReclaimedFactions.Hunters && !candidate.defeated && candidate.HostileTo(Faction.OfPlayer));

        internal bool CanStart => (!position.IsValid || discovered || sent >= WaveLimit) && ActiveHunters != null;

        internal static bool WaveDue(bool isDiscovered, int sent, int due, int now)
            => !isDiscovered && sent < WaveLimit && now >= due;

        internal bool TryStart(float points)
        {
            if (!CanStart) return false;
            if (!CellRect.WholeMap(map).ContractedBy(5).EdgeCells.Where(cell =>
                cell.Standable(map) && !cell.Roofed(map) && !map.areaManager.Home[cell]
                && !map.mapPawns.FreeColonistsSpawned.Any(pawn => pawn.Position.InHorDistOf(cell, DiscoveryRadius + 2f))
                && GenRadial.RadialCellsAround(cell, 5f, true).Count(c => c.InBounds(map) && c.Standable(map)) >= 8)
                .TryRandomElement(out position))
            {
                position = IntVec3.Invalid;
                return false;
            }
            faction = ActiveHunters;
            wavePoints = Mathf.Clamp(points * .22f, 170f, 450f);
            sent = 0;
            nextWave = Find.TickManager.TicksGame + FirstWaveDelay;
            discovered = false;
            var direction = Mathf.Abs(position.x - map.Center.x) > Mathf.Abs(position.z - map.Center.z)
                ? (position.x > map.Center.x ? "TM_MageHunterCampEast" : "TM_MageHunterCampWest")
                : (position.z > map.Center.z ? "TM_MageHunterCampNorth" : "TM_MageHunterCampSouth");
            Find.LetterStack.ReceiveLetter("TM_MageHunterCampTitle".Translate(), "TM_MageHunterCampLetter".Translate(direction.Translate()),
                LetterDefOf.ThreatBig);
            return true;
        }

        public override void MapComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (!position.IsValid || discovered || sent >= WaveLimit || now % 60 != 0) return;
            if (faction == null || faction.defeated || !faction.HostileTo(Faction.OfPlayer))
            {
                discovered = true;
                return;
            }
            if (map.mapPawns.FreeColonistsSpawned.Any(pawn => !pawn.Downed && pawn.Position.InHorDistOf(position, DiscoveryRadius)
                && GenSight.LineOfSight(pawn.Position, position, map)))
            {
                discovered = true;
                FleckMaker.ThrowLightningGlow(position.ToVector3Shifted(), map, 2f);
                Messages.Message("TM_MageHunterCampFound".Translate(), new TargetInfo(position, map), MessageTypeDefOf.PositiveEvent);
                return;
            }
            if (!WaveDue(discovered, sent, nextWave, now)) return;
            sent++;
            nextWave = now + WaveInterval;
            SendWave();
        }

        private void SendWave()
        {
            var cells = GenRadial.RadialCellsAround(position, 5f, true).Where(cell =>
                cell.InBounds(map) && cell.Standable(map) && cell.GetThingList(map).All(thing => thing is not Pawn)).ToList();
            if (cells.Count < 6) return;
            var parms = new PawnGroupMakerParms
            {
                faction = faction, tile = map.Tile, points = wavePoints,
                groupKind = PawnGroupKindDefOf.Combat, generateFightersOnly = true
            };
            var pawns = PawnGroupMakerUtility.GeneratePawns(parms).ToList();
            for (int i = 0; i < pawns.Count; i++) GenSpawn.Spawn(pawns[i], cells[i % cells.Count], map);
            if (pawns.Count == 0) return;
            LordMaker.MakeNewLord(faction, new LordJob_AssaultColony(faction, canKidnap: false, canSteal: false), map, pawns);
            Messages.Message("TM_MageHunterCampWave".Translate(sent, WaveLimit), MessageTypeDefOf.ThreatBig);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref position, "hunterCampPosition", IntVec3.Invalid);
            Scribe_References.Look(ref faction, "hunterCampFaction");
            Scribe_Values.Look(ref wavePoints, "hunterCampPoints");
            Scribe_Values.Look(ref sent, "hunterCampSent");
            Scribe_Values.Look(ref nextWave, "hunterCampNextWave");
            Scribe_Values.Look(ref discovered, "hunterCampDiscovered");
        }
    }
}
