#if RW17
using System;
using System.Collections.Generic;
using Verse;

namespace TorannMagic.Reforge
{
    // Exact shared snapshot/anatomy/staleness contract extracted from Advanced Heal.
    internal sealed class SupportWoundCandidate
    {
        internal readonly Hediff Hediff;
        internal readonly int Id, AnatomyIndex;
        internal readonly float Severity;
        internal readonly BodyPartRecord Part;
        readonly Pawn pawn;
        readonly HediffDef def;
        readonly BodyPartRecord[] chain;
        readonly BodyPartDef[] definitions;
        private SupportWoundCandidate(Hediff h, int index, List<BodyPartRecord> anatomy)
        {
            Hediff = h; Id = h.loadID; Severity = h.Severity; Part = h.Part; AnatomyIndex = index;
            pawn = h.pawn; def = h.def; chain = anatomy.ToArray(); definitions = new BodyPartDef[chain.Length];
            for (int i = 0; i < chain.Length; i++) definitions[i] = chain[i].def;
        }
        internal static SupportWoundCandidate Capture(Hediff h, BodyDef body)
        {
            var chain = new List<BodyPartRecord>(); var seen = new HashSet<BodyPartRecord>();
            int index = body.AllParts.FindIndex(p => ReferenceEquals(p, h.Part));
            if (index < 0) return null;
            for (var p = h.Part; p != null; p = p.parent)
            {
                if (!seen.Add(p) || p.def == null || !body.AllParts.Exists(x => ReferenceEquals(x, p))) return null;
                chain.Add(p);
            }
            return chain.Count > 0 && ReferenceEquals(chain[chain.Count - 1], body.corePart) ? new SupportWoundCandidate(h, index, chain) : null;
        }
        internal bool Unchanged(List<Hediff> list, BodyDef body)
        {
            if (Hediff.loadID != Id || Hediff.Severity != Severity || !ReferenceEquals(Hediff.Part, Part)
                || !ReferenceEquals(Hediff.pawn, pawn) || !ReferenceEquals(Hediff.def, def)) return false;
            int count = 0;
            foreach (var h in list)
            { if (ReferenceEquals(h, Hediff)) count++; else if (h == null || h.loadID == Id) return false; }
            if (count != 1 || !ReferenceEquals(body.corePart, chain[chain.Length - 1])) return false;
            for (int i = 0; i < chain.Length; i++)
                if (!ReferenceEquals(chain[i].def, definitions[i]) || !body.AllParts.Exists(p => ReferenceEquals(p, chain[i]))
                    || !ReferenceEquals(chain[i].parent, i + 1 < chain.Length ? chain[i + 1] : null)) return false;
            return true;
        }
    }
}
#endif
