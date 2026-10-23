#if RW17
using System;
using Verse;

namespace TorannMagic.Reforge
{
    // Saved acquisition/transfer provenance, never inferred from a pawn's current faction.
    // Possessing this record alone is not permission to activate a provider or create an NPC.
    internal sealed class FireMageOrigin : IExposable
    {
        const string Player = "player-earned-v1", Npc = "npc-prepaid-l1-v1";
        int schema = 2, playerTransfer;
        string kind, pawnId, lineage, registration, provider, providerVersion, requestId;
        bool invalid;

        public FireMageOrigin() { }
        internal bool PlayerTransferAuthorized => Valid && (kind == Player || playerTransfer == 1);
        internal string RequestId => requestId;
        bool Valid => !invalid && schema == 2 && ProgressionLedger.Key(pawnId) && ProgressionLedger.Key(lineage)
            && ProgressionLedger.Key(registration) && ProgressionLedger.Key(provider) && ProgressionLedger.Key(providerVersion)
            && playerTransfer >= 0 && playerTransfer <= 1
            && (kind == Player ? requestId == null && playerTransfer == 0 : kind == Npc && ProgressionLedger.Key(requestId));

        // Only the safe gameplay transition calls this; faction changes never do.
        internal bool CommitPlayerTransfer(PawnCareerArchive archive)
        {
            if (!Matches(archive) || kind != Npc || playerTransfer != 0) return false;
            playerTransfer = 1; return true;
        }
        // A failed owned request cannot leave an authorized class on a callback-retained pawn.
        // Keep the exact descriptor attached and persist the existing fail-closed marker.
        internal bool RevokeNpcAdmission(PawnCareerArchive archive,string request)
        {
            if (!Matches(archive) || kind != Npc || requestId != request) return false;
            invalid = true; return true;
        }

        internal static FireMageOrigin CreatePlayer(PawnCareerArchive archive) => Create(archive, Player, null);
        internal static FireMageOrigin CreateNpc(PawnCareerArchive archive, string request)
        {
            if (!ProgressionLedger.Key(request)) throw new ArgumentException("Missing prepaid request identity", nameof(request));
            return Create(archive, Npc, request);
        }
        static FireMageOrigin Create(PawnCareerArchive archive, string origin, string request)
        {
            if (archive == null || !archive.IsValid || archive.Binding == null || archive.Binding.FamilyId != "InnerFire")
                throw new ArgumentException("An exact valid bound Fire Mage career is required", nameof(archive));
            var binding = archive.Binding;
            return new FireMageOrigin {
                kind = origin, requestId = request, pawnId = archive.OriginalPawnId, lineage = archive.LineageId,
                registration = binding.RegistrationId, provider = binding.ProviderId, providerVersion = binding.ProviderVersion
            };
        }
        internal bool Matches(PawnCareerArchive archive)
        {
            // Do not query archive.IsValid here: the archive includes this descriptor in its own validity.
            var binding = archive?.Binding;
            return Valid && binding != null && binding.IsValid && binding.FamilyId == "InnerFire"
                && pawnId == archive.OriginalPawnId && lineage == archive.LineageId && lineage == binding.LineageId
                && registration == binding.RegistrationId && provider == binding.ProviderId && providerVersion == binding.ProviderVersion;
        }
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid, "invalid");
            ReforgeScalar.Look(ref schema, "schema", 0, ref invalid);
            if (Scribe.mode == LoadSaveMode.LoadingVars && schema == 1)
            {
                // Earlier provenance records predate the explicit transfer route.
                invalid |= Scribe.loader.curXmlParent.SelectNodes("playerTransfer").Count != 0;
                playerTransfer = 0; schema = 2;
            }
            else ReforgeScalar.Look(ref playerTransfer, "playerTransfer", 0, ref invalid);
            ReforgeScalar.Text(ref kind, "kind", false, ref invalid);
            ReforgeScalar.Text(ref pawnId, "pawnId", false, ref invalid);
            ReforgeScalar.Text(ref lineage, "lineage", false, ref invalid);
            ReforgeScalar.Text(ref registration, "registration", false, ref invalid);
            ReforgeScalar.Text(ref provider, "provider", false, ref invalid);
            ReforgeScalar.Text(ref providerVersion, "providerVersion", false, ref invalid);
            ReforgeScalar.Text(ref requestId, "requestId", true, ref invalid);
            if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit) invalid |= !Valid;
        }
    }
}
#endif
