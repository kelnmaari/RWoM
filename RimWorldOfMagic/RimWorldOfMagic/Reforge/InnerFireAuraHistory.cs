#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Verse;

namespace TorannMagic.Reforge
{
    internal enum InnerFireMemberPhase { Pending = 1, Finalized = 2, Retired = 3 }
    // Archive lifetime: replacing the source generation must never reset the application clock.
    internal sealed class InnerFireAuraHistory : IExposable
    {
        int schema = 1, invalid, next;
        bool attempted;
        internal bool Applying;
        List<InnerFireAuraMember> members = new List<InnerFireAuraMember>();
        internal bool Valid => schema == 1 && invalid == 0 && members != null && members.Count <= 3
            && (attempted ? next >= 4800 && next <= int.MaxValue - 8200 : next == 0 && members.Count == 0)
            && members.All(m => m != null && m.Valid)
            && members.Select(m => m.EffectId).Distinct().Count() == members.Count
            && members.Select(m => m.RecipientId).Distinct().Count() == members.Count;
        internal IReadOnlyList<InnerFireAuraMember> Members => members;
        internal bool Matches(PawnCareerArchive archive) => Valid && members.All(m => m.Matches(archive,next));
        internal bool Consume(int now, int duration)
        {
            if (!Valid || now < 0 || now > int.MaxValue - Math.Max(4800,duration) || attempted && now < next) return false;
            attempted = true; next = checked(now + 4800); return true;
        }
        internal void Reserve(InnerFireAuraMember member)
        { if (!Valid || !attempted || members.Count >= 3 || member == null || !member.Valid) throw new InvalidOperationException("Invalid aura membership"); members.Add(member); }
        internal void ForgetRetired() => members.RemoveAll(m => m.Phase == InnerFireMemberPhase.Retired
            && m.Effect?.pawn?.health?.hediffSet?.hediffs.Contains(m.Effect) != true);
        internal InnerFireAuraMember Find(Hediff_InnerFireRecipient h) => members?.FirstOrDefault(m => ReferenceEquals(m.Effect,h));
        internal static InnerFireAuraHistory Disabled() => new InnerFireAuraHistory { invalid = 1 };
        internal static void Expose(ref InnerFireAuraHistory value, ref int archiveSchema, ref bool bad)
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                value = null;
                try
                {
                    var nodes = Scribe.loader.curXmlParent.SelectNodes("innerFireAuraHistory");
                    if (archiveSchema == 1 && nodes.Count == 0) { value = new InnerFireAuraHistory(); archiveSchema = 2; return; }
                    if (archiveSchema != 2 || nodes.Count != 1) throw new FormatException();
                    var n = nodes[0]; Closed(n,"schema","invalid","attempted","next","members");
                    FireboltHitDescriptor.Integer(n,"schema"); FireboltHitDescriptor.Integer(n,"invalid");
                    FireboltHitDescriptor.Integer(n,"next");
                    if (!bool.TryParse(FireboltHitDescriptor.Text(n,"attempted"),out _)) throw new FormatException();
                    var list = n["members"];
                    if ((list.Attributes?.Count ?? 0) != 0 || list.ChildNodes.Count > 3) throw new FormatException();
                    foreach (XmlNode m in list.ChildNodes)
                    {
                        if (m.Name != "li") throw new FormatException();
                        Closed(m,"phase","generation","sourceId","recipientId","effectId","effect");
                        FireboltHitDescriptor.Integer(m,"phase");
                        if (!long.TryParse(FireboltHitDescriptor.Text(m,"generation"),out long g) || g <= 0) throw new FormatException();
                        foreach (string f in new[] { "sourceId","recipientId","effectId","effect" }) FireboltHitDescriptor.Text(m,f);
                        string effect = FireboltHitDescriptor.Text(m,"effect"), identity = FireboltHitDescriptor.Text(m,"effectId");
                        if (effect != "null" && effect != identity) throw new FormatException();
                    }
                    Scribe_Deep.Look(ref value,"innerFireAuraHistory");
                }
                catch (FormatException) { value = Disabled(); bad = true; }
            }
            else if (Scribe.mode == LoadSaveMode.Saving) Scribe_Deep.Look(ref value,"innerFireAuraHistory");
        }
        static void Closed(XmlNode n, params string[] names)
        {
            if ((n.Attributes?.Count ?? 0) != 0 || n.ChildNodes.Cast<XmlNode>().Any(c => c.NodeType != XmlNodeType.Element || !names.Contains(c.Name)
                || (c.Attributes?.Count ?? 0) != 0) || names.Any(f => n.SelectNodes(f).Count != 1)) throw new FormatException();
        }
        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving) ForgetRetired();
            bool bad = false;
            ReforgeScalar.Look(ref schema,"schema",0,ref bad); ReforgeScalar.Look(ref invalid,"invalid",1,ref bad);
            Scribe_Values.Look(ref attempted,"attempted",false,true); ReforgeScalar.Look(ref next,"next",-1,ref bad);
            Scribe_Collections.Look(ref members,"members",LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.LoadingVars && (bad || !Valid)) invalid = 1;
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                foreach (var m in members ?? new List<InnerFireAuraMember>()) m.Loaded();
                if (!Valid || attempted && next - 4800 > FireboltHitDescriptor.Now) invalid = 1;
            }
        }
    }
    internal sealed class InnerFireAuraMember : IExposable
    {
        int phase = 1;
        long generation;
        string sourceId, recipientId, effectId;
        Hediff_InnerFireRecipient effect;
        bool referencesReady = true, invalid;
        public InnerFireAuraMember() { }
        internal InnerFireAuraMember(Hediff_InnerFireRecipient h, Pawn source, long key)
        { effect = h; sourceId = source.GetUniqueLoadID(); recipientId = h.pawn.GetUniqueLoadID(); effectId = h.GetUniqueLoadID(); generation = key; }
        internal Hediff_InnerFireRecipient Effect => effect;
        internal string EffectId => effectId;
        internal string RecipientId => recipientId;
        internal InnerFireMemberPhase Phase => (InnerFireMemberPhase)phase;
        internal long Generation => generation;
        internal bool Valid => !invalid && phase >= 1 && phase <= 3 && generation > 0
            && ProgressionLedger.Key(sourceId) && ProgressionLedger.Key(recipientId) && ProgressionLedger.Key(effectId)
            && sourceId != "null" && recipientId != "null" && effectId != "null"
            && (!referencesReady || effect == null && phase == 3 || effect != null && effect.GetUniqueLoadID() == effectId
                && effect.pawn?.GetUniqueLoadID() == recipientId && effect.Descriptor?.Identity(sourceId,recipientId,generation) == true);
        internal bool Matches(PawnCareerArchive a, int next) => sourceId == a.OriginalPawnId
            && a.InnerFireSource != null && generation <= a.InnerFireSource.Generation && (phase == 3 || generation == a.InnerFireSource.Generation)
            && (!referencesReady || effect == null && phase == 3 || effect != null
                && a.InnerFireSource.Owns(effect.Descriptor.Source) && effect.Descriptor.BindingMatches(a.Binding)
                && effect.Descriptor.Application <= next - 4800);
        // Cleanup is separately authorized even when an invalid archive is being revoked.
        // A saved foreign reference can never confer permission to remove that effect.
        internal bool CanClean(Pawn source, PawnCareerArchive a) => Valid && effect != null && source != null && a != null
            && sourceId == source.GetUniqueLoadID() && sourceId == a.OriginalPawnId && effect.Descriptor.Source == source
            && effect.Descriptor.BindingMatches(a.Binding) && a.InnerFireSource != null && generation <= a.InnerFireSource.Generation;
        internal void FinalizeMember() { if (phase != 1 || !Valid) throw new InvalidOperationException("Invalid pending aura"); phase = 2; }
        internal void Retire() { phase = 3; }
        internal void Loaded()
        {
            referencesReady = true;
            if (phase == 1 || effect == null) phase = 3;
            if (!Valid) invalid = true;
        }
        public void ExposeData()
        {
            ReforgeScalar.Look(ref phase,"phase",0,ref invalid); ReforgeScalar.Look(ref generation,"generation",0L,ref invalid);
            ReforgeScalar.Text(ref sourceId,"sourceId",false,ref invalid); ReforgeScalar.Text(ref recipientId,"recipientId",false,ref invalid);
            ReforgeScalar.Text(ref effectId,"effectId",false,ref invalid); Scribe_References.Look(ref effect,"effect");
            if (Scribe.mode == LoadSaveMode.LoadingVars) referencesReady = false;
        }
    }
}
#endif
