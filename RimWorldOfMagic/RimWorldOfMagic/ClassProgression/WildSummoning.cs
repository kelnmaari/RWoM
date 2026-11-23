using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace TorannMagic.ClassProgression
{
    public sealed class WildSummonEntry : Def
    {
        public PawnKindDef kind;
        public float weight;
        public int duration;

        internal bool Eligible => kind?.race?.thingClass is System.Type type && typeof(TMPawnSummoned).IsAssignableFrom(type)
            && kind.race.race != null && !kind.race.race.Humanlike && weight > 0f && float.IsFinite(weight)
            && duration > 0 && duration <= GenDate.TicksPerDay;
    }

    public sealed class CompUseEffect_WildSummoning : CompUseEffect
    {
        private static readonly HashSet<Thing> Reading = new HashSet<Thing>();
        private static IEnumerable<WildSummonEntry> Pool => DefDatabase<WildSummonEntry>.AllDefsListForReading.Where(entry => entry.Eligible);

        private static IEnumerable<IntVec3> OpenCells(Pawn reader)
        {
            var map = reader.Map;
            return GenAdj.CellsAdjacent8Way(reader)
                .Where(cell => cell.InBounds(map) && !cell.Fogged(map) && cell.Standable(map)
                    && cell.GetFirstPawn(map) == null && cell.GetEdifice(map) == null);
        }

        private bool CanRead(Pawn reader) => reader?.Spawned == true && reader.IsColonistPlayerControlled
            && !reader.Dead && !reader.Downed && !reader.InMentalState
            && reader.GetCompAbilityUserMagic()?.IsMagicUser == true && CorpseChild.Path(reader) == null
            && parent?.Destroyed == false && parent.stackCount > 0 && parent.def.destroyable
            && reader.Map.Biome?.inVacuum != true
            && OpenCells(reader).Any() && Pool.Any();

        public override AcceptanceReport CanBeUsedBy(Pawn reader)
            => CanRead(reader) ? (AcceptanceReport)true : (AcceptanceReport)"TM_WildSummoningUnavailable".Translate();

        public override void DoEffect(Pawn reader)
        {
            if (!CanRead(reader) || !Reading.Add(parent)) return;
            try
            {
                var map = reader.Map;
                if (parent.Spawned ? parent.Map != map || !reader.Position.InHorDistOf(parent.Position, 1.5f)
                    : parent.ParentHolder != reader.inventory && parent.ParentHolder != reader.carryTracker) return;
                if (!OpenCells(reader).TryRandomElement(out var cell)
                    || !Pool.TryRandomElementByWeight(entry => entry.weight, out var choice)) return;
                var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(choice.kind, reader.Faction, tile: map.Tile,
                    forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false, allowAddictions: false)) as TMPawnSummoned;
                if (pawn == null) return;
                var payment = parent.SplitOff(1);
                try { payment.Destroy(DestroyMode.Vanish); }
                catch (System.Exception ex)
                {
                    Log.Warning("RWoM scroll destruction callback failed: " + ex);
                }
                if (!payment.Destroyed)
                {
                    if (!payment.Spawned && payment.holdingOwner == null && !reader.inventory.innerContainer.TryAdd(payment))
                        GenPlace.TryPlaceThing(payment, reader.Position, map, ThingPlaceMode.Near);
                    pawn.Destroy(DestroyMode.Vanish);
                    return;
                }
                pawn.validSummoning = true;
                pawn.Spawner = reader;
                pawn.Temporary = true;
                pawn.TicksToDestroy = choice.duration;
                GenSpawn.Spawn(pawn, cell, map);
                if (pawn.playerSettings != null) pawn.playerSettings.hostilityResponse = HostilityResponseMode.Attack;
                FleckMaker.ThrowSmoke(cell.ToVector3Shifted(), map, 2f);
                Messages.Message("TM_WildSummoningResult".Translate(pawn.LabelShortCap), pawn, MessageTypeDefOf.PositiveEvent, false);
            }
            finally { Reading.Remove(parent); }
        }
    }
}
