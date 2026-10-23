#if RW17
using System;
using System.Linq;
using System.Globalization;
using System.Xml;
using Verse;
using Verse.AI;
namespace TorannMagic.Reforge
{
    internal enum InnerFireSourcePhase { Preparing = 1, Pending = 2, Active = 3, Revoked = 4 }
    // One strict optional generation. Revocation and cooldown survive removal of the source Hediff.
    internal sealed class InnerFireSourceState : IExposable
    {
        int schema = 1, invalid, phase = 1, jobId, startTick, cooldownUntil;
        long generation;
        string pawnId, lineageId, registrationId, familyId, providerId, providerVersion;
        Pawn caster;
        Map map;
        IntVec3 position;
        Hediff_InnerFireSource source;
        bool referencesReady = true;
        public InnerFireSourceState() { }
        internal long Generation => generation;
        internal int StartTick => startTick;
        internal int CooldownUntil => cooldownUntil;
        internal InnerFireSourcePhase Phase => (InnerFireSourcePhase)phase;
        internal Map Map => map;
        internal IntVec3 Position => position;
        internal Hediff_InnerFireSource Source => source;
        internal bool Matches(CareerProviderBinding b) => invalid == 0 && schema == 1 && generation > 0
            && phase >= 1 && phase <= 4 && jobId >= 0 && startTick >= 0 && startTick <= int.MaxValue - 900
            && cooldownUntil >= 0 && (phase == 3 ? cooldownUntil == startTick + 900
                : cooldownUntil <= startTick || phase == 4 && cooldownUntil == startTick + 900)
            && position.IsValid && ProgressionLedger.Key(pawnId)
            && b != null && b.IsValid && lineageId == b.LineageId && registrationId == b.RegistrationId
            && familyId == "InnerFire" && familyId == b.FamilyId && providerId == b.ProviderId && providerVersion == b.ProviderVersion;
        internal bool Owns(Pawn p) => referencesReady && caster == p && p != null && pawnId == p.GetUniqueLoadID();
        internal bool Owns(Pawn p, Job job, long key) => Owns(p) && generation == key && job != null && job.loadID == jobId
            && job.targetA.Thing == p && job.def?.defName == "TM_ReforgeInnerFire" && job.def.driverClass == typeof(JobDriver_CastInnerFire);
        internal static InnerFireSourceState Create(Pawn p, Job job, long key, CareerProviderBinding b, int now, int cooldown)
            => new InnerFireSourceState { caster = p, pawnId = p.GetUniqueLoadID(), jobId = job.loadID, generation = key,
                startTick = now, cooldownUntil = cooldown, map = p.Map, position = p.Position, lineageId = b.LineageId,
                registrationId = b.RegistrationId, familyId = b.FamilyId, providerId = b.ProviderId, providerVersion = b.ProviderVersion };
        internal void Pending() { if (phase != 1) throw new InvalidOperationException("Source preparation retired"); phase = 2; }
        internal void Record(Hediff_InnerFireSource value)
        { if (phase != 2 || source != null || value == null) throw new InvalidOperationException("Invalid source candidate"); source = value; }
        internal void Accept(int now) { if (phase != 2 || now != startTick + 300) throw new InvalidOperationException("Invalid source completion"); phase = 3; cooldownUntil = now + 600; }
        internal void Revoke() { phase = 4; }
        internal static void ExposeSlot(ref bool committed, ref InnerFireSourceState value, ref bool archiveInvalid)
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                value = null; committed = false;
                try
                {
                    var parent = Scribe.loader.curXmlParent;
                    var markers = parent.SelectNodes("innerFireSourceCommitted"); var nodes = parent.SelectNodes("innerFireSource");
                    if (markers.Count == 0 && nodes.Count == 0) return;
                    if (markers.Count != 1 || FireboltHitDescriptor.Text(parent, "innerFireSourceCommitted") != "True"
                        || nodes.Count != 1) throw new FormatException();
                    committed = true;
                    var node = nodes[0];
                    string[] fields = { "schema", "invalid", "phase", "jobId", "startTick", "cooldownUntil", "generation",
                        "pawnId", "lineageId", "registrationId", "familyId", "providerId", "providerVersion", "caster", "map", "position", "source" };
                    if ((node.Attributes?.Count ?? 0) != 0 || node.ChildNodes.Cast<XmlNode>().Any(n => n.NodeType != XmlNodeType.Element || !fields.Contains(n.Name) || (n.Attributes?.Count ?? 0) != 0)) throw new FormatException();
                    foreach (string f in fields) FireboltHitDescriptor.Text(node, f);
                    // IntVec3's native parser logs malformed text; reject it before dispatching to Scribe.
                    string pos = FireboltHitDescriptor.Text(node,"position");
                    if (!pos.StartsWith("(") || !pos.EndsWith(")")) throw new FormatException();
                    var parts = pos.Substring(1,pos.Length - 2).Split(',');
                    if (parts.Length != 3 || parts.Any(p => !int.TryParse(p,NumberStyles.Integer,CultureInfo.InvariantCulture,out _))) throw new FormatException();
                    Scribe_Deep.Look(ref value, "innerFireSource");
                }
                catch (FormatException) { committed = true; archiveInvalid = true; value = new InnerFireSourceState { invalid = 1, phase = 4 }; }
            }
            else if (Scribe.mode == LoadSaveMode.Saving && committed)
            {
                Scribe_Values.Look(ref committed, "innerFireSourceCommitted", false, true);
                Scribe_Deep.Look(ref value, "innerFireSource");
            }
        }
        public void ExposeData()
        {
            bool bad = false;
            ReforgeScalar.Look(ref schema,"schema",0,ref bad); ReforgeScalar.Look(ref invalid,"invalid",1,ref bad);
            ReforgeScalar.Look(ref phase,"phase",4,ref bad); ReforgeScalar.Look(ref jobId,"jobId",-1,ref bad);
            ReforgeScalar.Look(ref startTick,"startTick",-1,ref bad); ReforgeScalar.Look(ref cooldownUntil,"cooldownUntil",-1,ref bad);
            ReforgeScalar.Look(ref generation,"generation",0L,ref bad);
            ReforgeScalar.Text(ref pawnId,"pawnId",false,ref bad); ReforgeScalar.Text(ref lineageId,"lineageId",false,ref bad);
            ReforgeScalar.Text(ref registrationId,"registrationId",false,ref bad); ReforgeScalar.Text(ref familyId,"familyId",false,ref bad);
            ReforgeScalar.Text(ref providerId,"providerId",false,ref bad); ReforgeScalar.Text(ref providerVersion,"providerVersion",false,ref bad);
            Scribe_References.Look(ref caster,"caster"); Scribe_References.Look(ref map,"map"); Scribe_References.Look(ref source,"source");
            Scribe_Values.Look(ref position,"position",IntVec3.Invalid,true);
            if (Scribe.mode == LoadSaveMode.LoadingVars) { referencesReady = false; if (bad) invalid = 1; }
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                referencesReady = true;
                if (startTick > FireboltHitDescriptor.Now || (phase == 3 && startTick + 300 > FireboltHitDescriptor.Now)
                    || (phase != 4 && (caster == null || map == null || !position.InBounds(map)
                    || pawnId != caster.GetUniqueLoadID() || (phase == 3 && (source == null || source.pawn != caster))))) invalid = 1;
                // An interrupted activation stack is never resumed. Preparing/active need explicit trusted rebind.
                if (phase == 2) phase = 4;
            }
        }
    }
}
#endif
