#if RW17
using System;
using System.Globalization;
using System.Linq;
using Verse;

namespace TorannMagic.Reforge
{
    // An immutable, prepaid roster proposal. It is not generation authorization on its own.
    internal sealed class FireMageRaidBudget : IExposable
    {
        internal const int NativeCost = 50, ClassCost = 20, MaximumCount = 200;
        const string Policy = "tribal-warrior-innerfire-l1-v1";
        int schema = 1;
        bool invalid;
        string requestId, mapId, factionId, policy = Policy, budget, wealth, rolls;
        bool[] carriers;
        public FireMageRaidBudget() { }
        internal string RequestId => requestId;
        internal string MapId => mapId;
        internal string FactionId => factionId;
        internal int Count => IsValid ? carriers.Length : 0;
        internal int CarrierCount => IsValid ? carriers.Count(c => c) : 0;
        internal float Spent => Count * NativeCost + CarrierCount * ClassCost;
        internal bool Carrier(int index) => IsValid && index >= 0 && index < carriers.Length && carriers[index];
        internal bool IsValid => !invalid && carriers != null;
        internal float OriginalBudget => Parse(budget, out var b) ? b : 0f;
        static string Text(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        static bool Parse(string text, out float value)
            => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !float.IsNaN(value) && !float.IsInfinity(value) && Text(value) == text;
        internal static int RosterCount(float b, float w)
        {
            if (float.IsNaN(b) || float.IsInfinity(b) || b <= 0f || b > 10000f
                || float.IsNaN(w) || float.IsInfinity(w) || w < 0f) return 0;
            double x = Math.Max(0d, Math.Min(1d, ((double)w - 50000d) / ((double)w + 250000d)));
            return Math.Min(MaximumCount, (int)Math.Floor(b * (1d - (.08d + .17d * x)) / NativeCost));
        }
        internal static FireMageRaidBudget Plan(string request, string map, string faction, float b, float w, float[] candidateRolls)
        {
            int n = RosterCount(b, w);
            if (n == 0 || candidateRolls == null || candidateRolls.Length != n) return null;
            var result = new FireMageRaidBudget {
                requestId = request, mapId = map, factionId = faction, budget = Text(b), wealth = Text(w),
                rolls = string.Join(",", candidateRolls.Select(Text))
            };
            result.Reconstruct();
            return result.IsValid ? result : null;
        }
        void Reconstruct()
        {
            carriers = null;
            if (invalid || schema != 1 || policy != Policy || !ProgressionLedger.Key(requestId)
                || !ProgressionLedger.Key(mapId) || !ProgressionLedger.Key(factionId)
                || !Parse(budget, out float b) || !Parse(wealth, out float w)) { invalid = true; return; }
            int count = RosterCount(b, w);
            if (count == 0 || rolls == null || rolls.Length > MaximumCount * 32) { invalid = true; return; }
            string[] vector = rolls.Split(',');
            if (vector.Length != count) { invalid = true; return; }
            var selected = new bool[count];
            double x = Math.Max(0d, Math.Min(1d, ((double)w - 50000d) / ((double)w + 250000d)));
            double reserve = b * (.08d + .17d * x), chance = .15d + .45d * x;
            int quota = count < 4 ? 1 : count / 4, used = 0;
            for (int i = 0; i < count; i++)
            {
                if (!Parse(vector[i], out float roll) || roll < 0f || roll >= 1f) { invalid = true; return; }
                if (roll < chance && used < quota && (used + 1) * ClassCost <= reserve
                    && count * NativeCost + (used + 1) * ClassCost <= b)
                { selected[i] = true; used++; }
            }
            carriers = selected;
        }
        public void ExposeData()
        {
            ReforgeScalar.Flag(ref invalid, "invalid");
            ReforgeScalar.Look(ref schema, "schema", 0, ref invalid);
            ReforgeScalar.Text(ref requestId, "requestId", false, ref invalid);
            ReforgeScalar.Text(ref mapId, "mapId", false, ref invalid);
            ReforgeScalar.Text(ref factionId, "factionId", false, ref invalid);
            ReforgeScalar.Text(ref policy, "policy", false, ref invalid);
            ReforgeScalar.Text(ref budget, "budget", false, ref invalid);
            ReforgeScalar.Text(ref wealth, "wealth", false, ref invalid);
            ReforgeScalar.Text(ref rolls, "rolls", false, ref invalid);
            if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit) Reconstruct();
        }
    }
}
#endif
