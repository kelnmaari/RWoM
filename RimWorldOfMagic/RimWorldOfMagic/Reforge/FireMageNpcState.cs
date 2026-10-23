#if RW17
using System;
using Verse;

namespace TorannMagic.Reforge
{
    internal sealed class FireMageNpcState : IExposable
    {
        int schema = 1, nextDecision, observed, acquiredAt, expiresAt;
        string pawnId, lineage, requestId, targetId, mapId;
        bool invalid;
        public FireMageNpcState() { }
        internal string TargetId => targetId;
        internal int NextDecision => nextDecision;
        bool Valid => !invalid && schema == 1 && ProgressionLedger.Key(pawnId) && ProgressionLedger.Key(lineage)
            && ProgressionLedger.Key(requestId) && observed >= 0 && nextDecision >= observed && (long)nextDecision <= (long)observed + 180
            && (targetId == null ? mapId == null && acquiredAt == 0 && expiresAt == 0
                : ProgressionLedger.Key(targetId) && ProgressionLedger.Key(mapId) && acquiredAt >= 0 && acquiredAt <= observed
                    && acquiredAt <= int.MaxValue - 600 && expiresAt == acquiredAt + 600);
        internal static FireMageNpcState Create(Pawn pawn, PawnCareerArchive archive, string request)
        {
            if (pawn == null || archive == null || !archive.IsValid || archive.OriginalPawnId != pawn.GetUniqueLoadID()
                || archive.CareerOrigin?.RequestId != request || !archive.CareerOrigin.Matches(archive))
                throw new ArgumentException("An actual prepaid NPC career is required");
            return new FireMageNpcState { pawnId = archive.OriginalPawnId, lineage = archive.LineageId, requestId = request };
        }
        internal bool Matches(Pawn pawn, PawnCareerArchive archive)
            => pawn != null && pawnId == pawn.GetUniqueLoadID() && MatchesArchive(archive);
        internal bool MatchesArchive(PawnCareerArchive archive)
            => Valid && archive != null && pawnId == archive.OriginalPawnId
                && lineage == archive.LineageId && requestId == archive.CareerOrigin?.RequestId && archive.CareerOrigin.Matches(archive);
        internal bool DecisionDue(int now)
        {
            if (!Valid || now < observed || now > int.MaxValue - 600) return false;
            observed = now;
            if (now < nextDecision) return false;
            // Advance before target scans, native job callbacks, or a save can re-enter this decision.
            nextDecision = now + 180; return true;
        }
        internal void ClearTarget() { targetId = mapId = null; acquiredAt = expiresAt = 0; }
        internal bool Acquire(Pawn target, int now)
        {
            if (!Valid || target?.Map == null || !target.Spawned || now != observed || now > int.MaxValue - 600) return false;
            observed = acquiredAt = now; expiresAt = now + 600;
            targetId = target.GetUniqueLoadID(); mapId = target.Map.GetUniqueLoadID(); return true;
        }
        internal bool Ready(Pawn target, int now)
            => Valid && target != null && targetId == target.GetUniqueLoadID() && target.Map?.GetUniqueLoadID() == mapId
                && now >= observed && now >= acquiredAt + 120 && now <= expiresAt;
        internal bool Tracks(Pawn target, int now)
            => Valid && target != null && targetId == target.GetUniqueLoadID() && target.Map?.GetUniqueLoadID() == mapId
                && now >= observed && now >= acquiredAt && now <= expiresAt;
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid, "invalid");
            ReforgeScalar.Look(ref schema, "schema", 0, ref invalid);
            ReforgeScalar.Text(ref pawnId, "pawnId", false, ref invalid);
            ReforgeScalar.Text(ref lineage, "lineage", false, ref invalid);
            ReforgeScalar.Text(ref requestId, "requestId", false, ref invalid);
            ReforgeScalar.Text(ref targetId, "targetId", true, ref invalid);
            ReforgeScalar.Text(ref mapId, "mapId", true, ref invalid);
            ReforgeScalar.Look(ref nextDecision, "nextDecision", 0, ref invalid);
            ReforgeScalar.Look(ref observed, "observed", 0, ref invalid);
            ReforgeScalar.Look(ref acquiredAt, "acquiredAt", 0, ref invalid);
            ReforgeScalar.Look(ref expiresAt, "expiresAt", 0, ref invalid);
            if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit) invalid |= !Valid;
        }
    }
}
#endif
