#if RW17
using System;
using System.Linq;
using RimWorld;
using Verse;

namespace TorannMagic.Reforge
{
    // One bounded source attempt. Stage reads query membership; they never create or retire it.
    internal static class InnerFireAura
    {
        internal static bool Classic(Hediff h) => h?.def?.defName == "InnerFireHD" || h?.def?.defName == "InnerFire_IHD"
            || h?.def?.defName == "InnerFire_IIHD" || h?.def?.defName == "InnerFire_IIIHD";
        internal static bool Eligible(Pawn source, Pawn p) => p != null && p != source && FireboltHitDescriptor.Living(p)
            && !p.Downed && !p.RaceProps.Animal && source?.Faction != null && p.Faction == source.Faction
            && p.Map == source.Map && source.Position.DistanceToSquared(p.Position) <= 10000
            && !p.health.hediffSet.hediffs.Any(Classic);
        internal static bool Active(Hediff_InnerFireRecipient h)
        {
            var d = h.Descriptor; var source = d?.Source; var a = PawnCareerRepository.TryGet(source);
            var m = a?.InnerFireAuraHistory?.Find(h); var state = a?.InnerFireSource;
            return h.pawn?.health?.hediffSet?.hediffs.Contains(h) == true
                && h.def == DefDatabase<HediffDef>.GetNamedSilentFail("TM_ReforgeInnerFireRecipientV1") && a != null && a.IsValid
                && m?.Phase == InnerFireMemberPhase.Finalized && m.Valid && state?.Phase == InnerFireSourcePhase.Active
                && m.Generation == state.Generation && d.Generation == state.Generation && d.OwnerMatchesNecessary(h.pawn,FireboltHitDescriptor.Now)
                && Eligible(source,h.pawn) && InnerFireUpkeep.Installed(source);
        }
        internal static void Invalidate(Pawn source)
        {
            var history = PawnCareerRepository.TryGet(source)?.InnerFireAuraHistory;
            if (history == null) return;
            foreach (var m in history.Members) Clear(m.Effect?.pawn);
        }
        internal static void Clear(Pawn p)
        {
            if (p == null) return;
            StatDefOf.MentalBreakThreshold?.Worker.ClearCacheForThing(p);
            StatDefOf.ComfyTemperatureMin?.Worker.ClearCacheForThing(p);
        }
        internal static void Retire(Pawn source)
        {
            var history = PawnCareerRepository.TryGet(source)?.InnerFireAuraHistory;
            if (history == null) return;
            foreach (var m in history.Members) { m.Retire(); Clear(m.Effect?.pawn); }
        }
        internal static void Removing(Hediff_InnerFireRecipient h)
        {
            var m = PawnCareerRepository.TryGet(h?.Descriptor?.Source)?.InnerFireAuraHistory?.Find(h);
            if (m != null) { m.Retire(); Clear(h.pawn); }
        }
        internal static void RecipientLost(Pawn p)
        {
            if (p?.health?.hediffSet == null) return;
            foreach (var h in p.health.hediffSet.hediffs.OfType<Hediff_InnerFireRecipient>()) Removing(h);
        }
        internal static void Observe(Hediff_InnerFireRecipient h)
        {
            var d = h.Descriptor; var a = PawnCareerRepository.TryGet(d?.Source); var m = a?.InnerFireAuraHistory?.Find(h);
            if (m == null || m.Phase == InnerFireMemberPhase.Retired) return;
            if (!m.Valid || h.pawn?.health?.hediffSet?.hediffs.Contains(h) != true
                || a.InnerFireSource?.Phase != InnerFireSourcePhase.Active || m.Generation != a.InnerFireSource.Generation
                || !d.OwnerMatchesNecessary(h.pawn,FireboltHitDescriptor.Now) || !Eligible(d.Source,h.pawn)) Removing(h);
        }
        internal static void Cleanup(Pawn source)
        {
            var archive = PawnCareerRepository.TryGet(source); var history = archive?.InnerFireAuraHistory;
            if (history == null) return;
            foreach (var m in history.Members.ToArray()) CleanupMember(m,source,archive);
            history.ForgetRetired();
        }
        static void CleanupMember(InnerFireAuraMember m, Pawn source, PawnCareerArchive archive)
        {
            if (m.Phase != InnerFireMemberPhase.Retired || !m.CanClean(source,archive)
                || !(m.Effect is Hediff_InnerFireRecipient h) || InnerFireAuraNativeScope.Busy(h.pawn)
                || InnerFireAuraNativeScope.RemovalBusy(h)) return;
            try { if (h.pawn?.health?.hediffSet?.hediffs.Contains(h) == true) h.pawn.health.RemoveHediff(h); }
            catch { /* Membership is already inert; preserve the primary callback exception. */ }
        }
        internal static void Tick(Hediff_InnerFireSource source)
        {
            var p = source.pawn; var a = PawnCareerRepository.TryGet(p); var state = a?.InnerFireSource;
            if (state?.Source != source || !source.Exact(state) || !InnerFireUpkeep.Installed(p)) return;
            var history = a.InnerFireAuraHistory;
            if (history.Applying) return;
            history.Applying = true;
            try { Attempt(source,a,state,history); }
            finally { history.Applying = false; }
        }
        static void Attempt(Hediff_InnerFireSource source, PawnCareerArchive a, InnerFireSourceState state, InnerFireAuraHistory history)
        {
            var p = source.pawn;
            foreach (var m in history.Members.ToArray()) if (m.Effect != null) Observe(m.Effect);
            Cleanup(p);
            if (!a.IsValid || !InnerFireUpkeep.Installed(p)) return;
            var tree = a.Ledger.GetFamily("InnerFire").Build;
            int core = tree.Rank("Core3"), passive = tree.Rank("Passive1"), now = FireboltHitDescriptor.Now;
            if (!InnerFireAuraStages.ValidRanks(core,passive) || !history.Consume(now,core < 2 ? 13000 : 33000)) return;
            try { Apply(p,a,state,history,core,passive,now); }
            catch (Exception error)
            {
                // Native HealthTickInterval removes a Hediff whose TickInterval throws.
                // Report the original diagnostic without undoing accepted source activation.
                Log.Error("Inner Fire recipient attempt for " + p.GetUniqueLoadID() + " at " + now + " failed: " + error);
            }
        }
        static void Apply(Pawn p, PawnCareerArchive a, InnerFireSourceState state, InnerFireAuraHistory history, int core, int passive, int now)
        {
            if (history.Members.Count >= 3) return;
            var target = p.Map.mapPawns.AllPawnsSpawned.Where(q => Eligible(p,q)
                    && !q.health.hediffSet.hediffs.OfType<Hediff_InnerFireRecipient>().Any(Active))
                .OrderBy(q => p.Position.DistanceToSquared(q.Position)).ThenBy(q => q.GetUniqueLoadID(),StringComparer.Ordinal).FirstOrDefault();
            if (target == null) return;
            var def = DefDatabase<HediffDef>.GetNamedSilentFail("TM_ReforgeInnerFireRecipientV1");
            if (def?.hediffClass != typeof(Hediff_InnerFireRecipient)) return;
            var h = (Hediff_InnerFireRecipient)HediffMaker.MakeHediff(def,target);
            h.Initialize(InnerFireRecipientDescriptor.Create(p,target,a.Binding,state.Generation,core,passive,now));
            var member = new InnerFireAuraMember(h,p,state.Generation); history.Reserve(member);
            bool finalized = false;
            try
            {
                target.health.AddHediff(h);
                if (PawnCareerRepository.TryGet(p) != a || a.InnerFireSource != state || !a.IsValid || !member.Valid
                    || member.Phase != InnerFireMemberPhase.Pending || !InnerFireUpkeep.Installed(p)
                    || h.pawn != target || h.def != def || def != DefDatabase<HediffDef>.GetNamedSilentFail("TM_ReforgeInnerFireRecipientV1")
                    || !target.health.hediffSet.hediffs.Contains(h) || !Eligible(p,target)
                    || h.Descriptor.Core != core || h.Descriptor.Passive != passive || h.Descriptor.Generation != state.Generation
                    || !h.Descriptor.OwnerMatchesNecessary(target,FireboltHitDescriptor.Now) || FireboltHitDescriptor.Now != now
                    || a.Ledger.GetFamily("InnerFire").Build.Rank("Core3") != core || a.Ledger.GetFamily("InnerFire").Build.Rank("Passive1") != passive
                    || target.health.hediffSet.hediffs.OfType<Hediff_InnerFireRecipient>().Any(other => other != h && Active(other))) return;
                // No callbacks between this final check and publication.
                member.FinalizeMember(); finalized = true; Clear(target);
                FireMageAssessment.AuraMemberFinalized(p, h);
            }
            finally
            {
                if (!finalized) { member.Retire(); Clear(target); CleanupMember(member,p,a); }
                Cleanup(p);
            }
        }
    }
}
#endif
