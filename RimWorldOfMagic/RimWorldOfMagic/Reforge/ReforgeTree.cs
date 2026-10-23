#if RW17
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Verse;
namespace TorannMagic.Reforge
{
    /// <summary>Immutable authored identities. Receipt evidence is validated by a future trusted adapter.</summary>
    public sealed class ReforgeProfile
    {
        public string FamilyId { get; }
        public string ProfileId { get; }
        public ReadOnlyCollection<string> TrialIds { get; }
        private ReforgeProfile(string family, params string[] trials)
        {
            FamilyId = family;
            ProfileId = family + ".tree.v1";
            TrialIds = Array.AsReadOnly(trials);
        }
        static readonly ReforgeProfile[] profiles = {
            new ReforgeProfile("InnerFire", "InnerFire.protect-allies", "InnerFire.safe-firebreaks", "InnerFire.support-days"),
            new ReforgeProfile("Priest", "Priest.wound-care", "Priest.illness-recovery", "Priest.emergency-evacuation"),
            new ReforgeProfile("Gladiator", "Gladiator.interpose-rescue", "Gladiator.retreat-evacuation", "Gladiator.protect-response")
        };
        public static ReforgeProfile ForFamily(string family) => profiles.FirstOrDefault(p => p.FamilyId == family);
    }

    /// <summary>Serialized tree. All mutations are internal and routed through the active ledger family.</summary>
    public sealed class ReforgeTree : IExposable
    {
        int schema = 1;
        bool invalid;
        string profileId;
        List<ProgressionCounter> ranks = new List<ProgressionCounter>();
        List<string> trials = new List<string>();
        public ReforgeTree() { }
        internal ReforgeTree(ReforgeProfile profile) { profileId = profile.ProfileId; }
        public string ProfileId => profileId;
        public int SpentPoints => ranks == null ? 0 : (int)ranks.Sum(r => r.units);
        public ReadOnlyCollection<string> TrialReceipts => trials.AsReadOnly();
        public int Rank(string line) => (int)(ranks?.FirstOrDefault(r => r.id == line)?.units ?? 0);
        static int[] Gates(string line)
        {
            switch (line)
            {
                case "Core1": return new[] { 2, 8, 16 };
                case "Core2": return new[] { 5, 8, 16 };
                case "Core3": return new[] { 10, 10, 16 };
                case "ActiveA": return new[] { 10, 18, 26 };
                case "ActiveB": return new[] { 20, 28, 36 };
                case "Passive1": case "Passive2": case "Passive3": return new[] { 2, 6, 12, 20, 28 };
                case "ResourceDiscipline": return new[] { 2, 6, 10, 14, 18 };
                case "DoctrineA": case "DoctrineB": return new[] { 20, 24, 28 };
                case "Ultimate": return new[] { 30 };
                default: return null;
            }
        }
        internal static bool HasCoreAccess(string line, int level)
        {
            // This query grants nothing; operational purchases always use the family's derived level.
            return (line == "Core1" && level >= 1) || (line == "Core2" && level >= 5) || (line == "Core3" && level >= 10);
        }
        bool UltimatePrerequisites(FamilyProgression family, ReforgeProfile profile)
        {
            return family.Level >= 30 && family.ServiceMarks >= 60 && trials.Count == 3 && profile.TrialIds.All(trials.Contains)
                && Rank("Core1") == 3 && Rank("Core2") == 3 && Rank("Core3") == 3
                && (Rank("Passive1") == 5 || Rank("Passive2") == 5 || Rank("Passive3") == 5)
                && (Rank("DoctrineA") == 3 || Rank("DoctrineB") == 3) && (Rank("ActiveA") == 3 || Rank("ActiveB") == 3);
        }
        internal bool Valid(FamilyProgression family)
        {
            var profile = ReforgeProfile.ForFamily(family.FamilyId);
            if (invalid || schema != 1 || profile == null || profileId != profile.ProfileId || ranks == null || trials == null
                || !ProgressionLedger.ValidCounters(ranks, 5) || trials.Count > 3 || trials.Distinct().Count() != trials.Count
                || trials.Any(t => !profile.TrialIds.Contains(t))) return false;
            foreach (var rank in ranks)
            {
                var gates = Gates(rank.id);
                if (gates == null || rank.units < 1 || rank.units > gates.Length || family.Level < gates[(int)rank.units - 1]) return false;
            }
            return SpentPoints <= family.AwardedPoints && SpentPoints <= 39
                && !(Rank("DoctrineA") > 0 && Rank("DoctrineB") > 0)
                && (Rank("Ultimate") == 0 || UltimatePrerequisites(family, profile));
        }
        internal bool Purchase(FamilyProgression family, string line, bool capableNativeProfile)
        {
            if (PurchaseReason(family, line, capableNativeProfile) != null) return false;
            ProgressionLedger.Counter(ranks, line).units++;
            return true;
        }
        internal string PurchaseReason(FamilyProgression family, string line, bool capableNativeProfile)
        {
            var gates = Gates(line);
            int rank = Rank(line);
            if (!Valid(family) || gates == null) return "The saved family tree is unavailable.";
            if (rank >= gates.Length) return "This line is mastered.";
            if (family.Level < gates[rank]) return "Requires family level " + gates[rank] + ".";
            if (SpentPoints >= family.AwardedPoints) return "Requires one unspent earned family point.";
            if ((line == "DoctrineA" && Rank("DoctrineB") > 0) || (line == "DoctrineB" && Rank("DoctrineA") > 0)) return "The other exclusive doctrine was chosen.";
            if (line == "Ultimate" && !capableNativeProfile) return "Requires the supported native mana/body profile.";
            if (line == "Ultimate" && !UltimatePrerequisites(family, ReforgeProfile.ForFamily(family.FamilyId)))
                return "Requires level 30, 60 service marks, all three trials, three mastered cores, one mastered passive, one mastered doctrine and one mastered active.";
            return null;
        }
        internal bool RecordTrial(FamilyProgression family, string suppliedProfile, string trial)
        {
            var profile = ReforgeProfile.ForFamily(family.FamilyId);
            if (!Valid(family) || suppliedProfile != profile.ProfileId || !profile.TrialIds.Contains(trial) || trials.Contains(trial)) return false;
            trials.Add(trial);
            return true;
        }
        internal double Mastery(FamilyProgression family, bool capableNativeProfile, bool dualResource)
        {
            if (!capableNativeProfile || !Valid(family) || SpentPoints != 39 || Rank("Ultimate") != 1) return 0;
            double masteryLevels = Math.Max(0, (double)family.Level - 40);
            return 30 * masteryLevels / (masteryLevels + 20) / (dualResource ? 2 : 1);
        }
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid, "invalid");
            ReforgeScalar.Look(ref schema, "schema", 0, ref invalid);
            ReforgeScalar.Text(ref profileId, "profileId", false, ref invalid);
            ReforgeScalar.Collection(ref ranks, "ranks", LookMode.Deep, ref invalid);
            ReforgeScalar.Collection(ref trials, "trials", LookMode.Value, ref invalid);
        }
    }
}
#endif

