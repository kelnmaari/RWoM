using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace TorannMagic.Factions
{
    public sealed class MageHunterCaptivity : WorldComponent
    {
        public sealed class Receipt : IExposable
        {
            public Pawn Pawn;
            internal Faction Captors;
            internal PlanetTile Origin = PlanetTile.Invalid;
            public int AtTick;
            internal Site Site;
            internal bool Offered;
            internal bool Turned;
            internal bool Placed;

            public void ExposeData()
            {
                Scribe_References.Look(ref Pawn, "pawn");
                Scribe_References.Look(ref Captors, "captors");
                Scribe_Values.Look(ref Origin, "origin", PlanetTile.Invalid);
                Scribe_Values.Look(ref AtTick, "atTick");
                Scribe_References.Look(ref Site, "site");
                Scribe_Values.Look(ref Offered, "offered");
                Scribe_Values.Look(ref Turned, "turned");
                Scribe_Values.Look(ref Placed, "placed");
            }
        }

        private const string CaptivePart = "TM_MageHunterCaptive";
        private List<Receipt> captives = new List<Receipt>();
        internal static MageHunterCaptivity Current => Find.World?.GetComponent<MageHunterCaptivity>();

        public MageHunterCaptivity(World world) : base(world) { }

        internal static Receipt CreateReceipt(Pawn pawn, Faction captors, PlanetTile origin, int tick)
            => new Receipt { Pawn = pawn, Captors = captors, Origin = origin, AtTick = tick };

        internal Receipt FindBySite(Site site) => site == null ? null : captives.FirstOrDefault(entry => entry.Site == site);
        private static bool InCustody(Receipt receipt) =>
            receipt.Pawn != null && receipt.Captors?.kidnapped.KidnappedPawnsListForReading.Contains(receipt.Pawn) == true;

        internal void Record(Pawn pawn, Faction captors, PlanetTile origin)
        {
            if (captives.Any(entry => entry.Pawn == pawn)) return;
            var entry = CreateReceipt(pawn, captors, origin, Find.TickManager.TicksGame);
            captives.Add(entry);
            Offer(entry);
        }

        private static void Offer(Receipt entry)
        {
            if (entry.Offered || entry.Pawn.Dead || !InCustody(entry)) return;
            if (!TileFinder.TryFindNewSiteTile(out var tile, entry.Origin, 4, 14,
                selectLandmarkChance: 0f, layer: entry.Origin.Valid ? entry.Origin.Layer : null)) return;
            var hostage = DefDatabase<SitePartDef>.GetNamed(CaptivePart);
            var outpost = DefDatabase<SitePartDef>.GetNamed("Outpost");
            entry.Site = SiteMaker.MakeSite(new[] { outpost, hostage }, tile, entry.Captors, false);
            Find.WorldObjects.Add(entry.Site);
            entry.Offered = true;
            Find.LetterStack.ReceiveLetter("TM_MageHunterRescueTitle".Translate(),
                "TM_MageHunterRescueLetter".Translate(entry.Pawn.Named("PAWN")), LetterDefOf.NeutralEvent, entry.Site);
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref captives, "mageHunterCaptives", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) captives ??= new List<Receipt>();
        }

        public override void WorldComponentTick()
        {
            if (Find.TickManager.TicksGame % 500 != 0) return;
            for (int i = captives.Count - 1; i >= 0; i--)
            {
                var entry = captives[i];
                if (entry.Pawn == null || entry.Pawn.Dead || entry.Pawn.Destroyed || !InCustody(entry))
                {
                    if (entry.Pawn != null && InCustody(entry)) entry.Captors.kidnapped.RemoveKidnappedPawn(entry.Pawn);
                    if (entry.Site?.Spawned == true && !entry.Site.HasMap) entry.Site.Destroy();
                    captives.RemoveAt(i);
                    continue;
                }
                if (entry.Turned && entry.Pawn.Faction == Faction.OfPlayer)
                {
                    Rescued(entry);
                    continue;
                }
                if (!entry.Offered) Offer(entry);
            }
        }

        internal bool CanRelease(Pawn actor, Pawn pawn)
        {
            if (actor?.Spawned != true || !actor.IsColonistPlayerControlled || actor.Downed || actor.Dead
                || pawn?.Spawned != true || pawn.Dead || actor.Map != pawn.Map || pawn.Map.Parent is not Site site) return false;
            var entry = FindBySite(site);
            return entry?.Pawn == pawn && entry.Placed && !entry.Turned && InCustody(entry)
                && pawn.guest?.HostFaction == entry.Captors;
        }

        internal bool Release(Pawn actor, Pawn pawn)
        {
            if (!CanRelease(actor, pawn) || !actor.Position.InHorDistOf(pawn.Position, 1.5f)) return false;
            var entry = FindBySite((Site)pawn.Map.Parent);
            pawn.guest.SetGuestStatus(null);
            pawn.mindState.WillJoinColonyIfRescued = false;
            Rescued(entry);
            return true;
        }

        private void Rescued(Receipt entry)
        {
            if (InCustody(entry)) entry.Captors.kidnapped.RemoveKidnappedPawn(entry.Pawn);
            captives.Remove(entry);
            Messages.Message("TM_MageHunterRescueSucceeded".Translate(entry.Pawn.Named("PAWN")), entry.Pawn, MessageTypeDefOf.PositiveEvent);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExitMap))]
    internal static class MageHunterCaptureReceipt
    {
        static void Prefix(Pawn __instance, out (Pawn captive, Faction captors, PlanetTile origin) __state)
        {
            __state = (null, null, PlanetTile.Invalid);
            var captors = __instance.Faction;
            if (captors?.def?.defName != ReclaimedFactions.Hunters
                || __instance.GetLord()?.LordJob is not LordJob_MageHunterRaid hunt
                || __instance.carryTracker?.CarriedThing is not Pawn pawn || hunt.Quarry != pawn
                || captors.kidnapped.KidnappedPawnsListForReading.Contains(pawn)) return;
            // The native ExitMap clears the lord before it records the capture.
            __state = (pawn, captors, __instance.MapHeld?.Tile ?? PlanetTile.Invalid);
        }

        static void Postfix((Pawn captive, Faction captors, PlanetTile origin) __state)
        {
            if (__state.captive != null && __state.origin.Valid
                && __state.captors.kidnapped.KidnappedPawnsListForReading.Contains(__state.captive))
                MageHunterCaptivity.Current?.Record(__state.captive, __state.captors, __state.origin);
        }
    }

    public sealed class GenStep_MageHunterCaptive : GenStep_PrisonerWillingToJoin
    {
        protected override void ScatterAt(IntVec3 loc, Map map, GenStepParams parms, int count = 1)
        {
            var entry = MageHunterCaptivity.Current?.FindBySite(map.Parent as Site);
            var pawn = entry?.Pawn;
            if (pawn == null || pawn.Dead || pawn.Spawned || pawn.holdingOwner != null
                || parms.sitePart == null || entry.Captors?.kidnapped.KidnappedPawnsListForReading.Contains(pawn) != true) return;
            var part = parms.sitePart;
            part.things ??= new ThingOwner<Thing>(part);
            if (part.things.Count != 0) return;
            if (Find.WorldPawns.Contains(pawn)) Find.WorldPawns.RemovePawn(pawn);
            if (!part.things.TryAdd(pawn))
            {
                Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
                return;
            }
            try
            {
                base.ScatterAt(loc, map, parms, count);
                if (!pawn.Spawned) return;
                entry.Placed = true;
                entry.Turned = Find.TickManager.TicksGame - (long)entry.AtTick >= 6L * GenDate.TicksPerDay
                    && Rand.ChanceSeeded(.15f, pawn.thingIDNumber ^ entry.AtTick);
                pawn.mindState.WillJoinColonyIfRescued = false;
                if (entry.Turned)
                {
                    pawn.SetFaction(entry.Captors);
                    map.lordManager.lords.FirstOrDefault(group => group.faction == entry.Captors)?.AddPawn(pawn);
                    Find.LetterStack.ReceiveLetter("TM_MageHunterTurnedTitle".Translate(),
                        "TM_MageHunterTurnedLetter".Translate(pawn.Named("PAWN")), LetterDefOf.NegativeEvent, pawn);
                }
                else
                {
                    if (pawn.Faction != Faction.OfPlayer) pawn.SetFaction(Faction.OfPlayer);
                    pawn.guest.SetGuestStatus(entry.Captors, GuestStatus.Prisoner);
                }
            }
            finally
            {
                if (!pawn.Spawned)
                {
                    part.things.Remove(pawn);
                    if (!Find.WorldPawns.Contains(pawn)) Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
                }
            }
        }
    }

    internal sealed class FloatMenuOptionProvider_MageHunterRelease : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
        {
            var actor = context.FirstSelectedPawn;
            if (MageHunterCaptivity.Current?.CanRelease(actor, clickedPawn) != true) return null;
            if (!actor.CanReserveAndReach(clickedPawn, PathEndMode.Touch, Danger.Some))
                return new FloatMenuOption("TM_MageHunterRescueNoPath".Translate(), null);
            return new FloatMenuOption("TM_MageHunterRelease".Translate(clickedPawn.Named("PAWN")), () =>
                actor.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("TM_MageHunterReleaseCaptive"), clickedPawn), JobTag.Misc));
        }
    }

    public sealed class JobDriver_MageHunterRelease : JobDriver
    {
        private Pawn Captive => job.targetA.Thing as Pawn;
        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            MageHunterCaptivity.Current?.CanRelease(pawn, Captive) == true
            && pawn.Reserve(Captive, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => MageHunterCaptivity.Current?.CanRelease(pawn, Captive) != true);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Wait(180, TargetIndex.A).WithProgressBarToilDelay(TargetIndex.A);
            yield return Toils_General.Do(() =>
            {
                if (MageHunterCaptivity.Current?.Release(pawn, Captive) != true) EndJobWith(JobCondition.Incompletable);
            });
        }
    }
}
