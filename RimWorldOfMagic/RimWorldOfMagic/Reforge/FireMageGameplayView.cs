#if RW17
using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Verse;

namespace TorannMagic.Reforge
{
    internal sealed class FireMageTreeLineView
    {
        internal string Id { get; }
        internal string Label { get; }
        internal string Description { get; }
        internal int Rank { get; }
        internal int Maximum { get; }
        internal bool Innate { get; }
        internal string PurchaseReason { get; }
        internal bool CanPurchase => PurchaseReason == null;
        internal FireMageTreeLineView(string id, string label, string description, int maximum, FamilyProgression family, bool capable, string unavailable = null)
        {
            Id = id; Label = label; Description = description; Maximum = maximum;
            Rank = family.Build.Rank(id); Innate = family.HasCoreAccess(id);
            PurchaseReason = unavailable ?? family.Build.PurchaseReason(family, id, capable);
        }
    }
    internal sealed class FireMageGameplayView
    {
        internal string Lineage { get; }
        internal string Status { get; }
        internal bool Active { get; }
        internal int Level { get; }
        internal long RemainderUnits { get; }
        internal long NextLevelUnits { get; }
        internal long Points { get; }
        internal int Spent { get; }
        internal long ServiceMarks { get; }
        internal ReadOnlyCollection<string> Trials { get; }
        internal ReadOnlyCollection<FireMageTreeLineView> Lines { get; }
        internal string ProgressionText { get; }
        internal string ResourceText { get; }
        internal string CrownText { get; }
        internal static readonly string Scope = "Experimental Fire Mage pilot. Existing Classic/Kure NPC generation is unchanged and uncertified. No save conversion or multiplayer.";
        internal static FireMageGameplayView Read(Pawn p) => new FireMageGameplayView(p);
        FireMageGameplayView(Pawn p)
        {
            var a = PawnCareerRepository.TryGet(p);
            var owner = FireMageGameplay.Owner(p);
            Active = owner.Owner == CareerOwner.Reforge;
            Status = Active ? "Reforge Fire Mage" : "Suspended: " + FireMageGameplay.Suspension(p);
            var f = a?.Ledger?.GetFamily("InnerFire");
            Lineage = a?.LineageId;
            Trials = Array.AsReadOnly(f?.Build?.TrialReceipts.ToArray() ?? new string[0]);
            if (f == null || f.Build == null)
            {
                Lines = Array.AsReadOnly(new FireMageTreeLineView[0]);
                ProgressionText = "The saved career is unavailable."; return;
            }
            Level = f.Level; RemainderUnits = f.RemainderUnits; NextLevelUnits = CareerCurve.IncrementalUnits(f.Level);
            Points = f.AwardedPoints - f.Build.SpentPoints; Spent = f.Build.SpentPoints; ServiceMarks = f.ServiceMarks;
            bool capable = Active && FireMageLoadedContract.NativePawn(p);
            string transfer=FireMageNpc.EnemyOnly(p)?"Explicit safe player transfer is required before upgrading this prepaid career.":null;
            if(transfer!=null)Status="Player transfer authorization pending";
            Lines = Array.AsReadOnly(new[] {
                new FireMageTreeLineView("Core1", "Firebolt", "15% mana · 4s cooldown · 60-tick preparation · range 40. Innate at level 1.", 3, f, capable,transfer),
                new FireMageTreeLineView("Core2", "Fireball / Fireclaw", "50% mana · shared 20s cooldown. Fireball innate at level 5; Fireclaw alternative at rank 3.", 3, f, capable,transfer),
                new FireMageTreeLineView("Core3", "Inner Fire", "300-tick toggle preparation · reserves 40% capacity and 30% regeneration while maintained. Innate at level 10.", 3, f, capable,transfer),
                new FireMageTreeLineView("ActiveA", "Firebreak", "20% mana · 30s cooldown · select 3/5/7 connected cells within range 24.", 3, f, capable,transfer),
                new FireMageTreeLineView("ActiveB", "Ember Writ", "25% mana · 40s cooldown · select 1/2/3 distinct enemies within range 26. First native fire hit adds 8/12/16 once.", 3, f, capable,transfer),
                new FireMageTreeLineView("Passive1", "Hearthkeeper", "+2% natural healing per rank for actual Inner Fire recipients.", 5, f, capable,transfer),
                new FireMageTreeLineView("Passive2", "Controlled Burn", "+2% owned fire damage per rank against your active Writ targets.", 5, f, capable,transfer),
                new FireMageTreeLineView("Passive3", "Ash Reader", "Reduces environmental smoke accuracy loss by 4% per rank; walls still block sight.", 5, f, capable,transfer),
                new FireMageTreeLineView("ResourceDiscipline", "Resource Discipline", "+2% ordinary native base mana capacity per rank. Purchasing never refills mana or raises regeneration.", 5, f, capable,transfer),
                new FireMageTreeLineView("DoctrineA", "Firewarden", "Exclusive doctrine: +2s Firebreak protection per rank.", 3, f, capable,transfer),
                new FireMageTreeLineView("DoctrineB", "Cinder Hunter", "Exclusive doctrine: +2s Ember Writ duration per rank.", 3, f, capable,transfer),
                new FireMageTreeLineView("Ultimate", "Crown of the Firebreak", "60% mana · 300-tick visible preparation · 120000-tick cooldown. Interrupt: 6% fee and 6000-tick lockout. Center + cardinal corridor; stationary, no regeneration for 1200 ticks.", 1, f, capable,transfer)
            });
            ProgressionText = "Useful native research: 5 XP / 250 productive ticks (300/day). Actual recipient research: 10 support XP / 250 ticks, once per source tick. "
                + "Service marks " + ServiceMarks + "/60; trials " + Trials.Count + "/3. Natural-fire trials are unavailable until authenticated provenance exists. Support-day alternatives and practical assessments use their supported handlers.";
            var n = p?.needs?.TryGetNeed<Need_Mana>();
            ResourceText = n == null ? "Native mana unavailable." : "Native mana " + n.CurLevel.ToString("0.###", CultureInfo.InvariantCulture)
                + " / " + n.MaxLevel.ToString("0.###", CultureInfo.InvariantCulture);
            double mastery=a.Ledger.MasteryPercent("InnerFire",capable,false);
            ResourceText += " · post-tree mastery " + mastery.ToString("0.##",CultureInfo.InvariantCulture) + "%";
            var crown = CrownCast.Inspect(p);
            CrownText = crown == null ? "Crown: not prepared." : "Crown: " + crown.Phase + "; cooldown until tick " + crown.CooldownUntil + ".";
        }
    }
}
#endif
