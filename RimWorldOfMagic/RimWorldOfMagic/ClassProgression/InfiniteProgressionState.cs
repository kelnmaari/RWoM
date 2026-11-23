using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace TorannMagic.ClassProgression
{
    public sealed class InfiniteProgressionState : IExposable
    {
        private const int CurrentSchema = 1;
        private int schema = CurrentSchema;
        internal bool Supported => schema == CurrentSchema;
        private long respecDueTick = -1;
        private Vocation respecRole;
        internal Vocation RespecRole => respecRole == Vocation.None ? vocation : respecRole;
        public long RespecDueTick => respecDueTick;
        private Vocation vocation;
        private long level, experience, available;
        private double fraction;
        private bool overflow;
        private Dictionary<InfiniteAttribute, long> ranks = new();
        private Dictionary<long, InfiniteReceipt> receipts = new();
        private int cleanupDay = -1, trainingDay = -1;
        private double trainingRemaining;
        private DisciplineDomain rhythmSide;
        private long rhythmUntil;
        internal bool Notified;

        public InfiniteProgressionState() {}
        internal InfiniteProgressionState(Vocation vocation) => this.vocation = vocation;
        public Vocation Vocation => vocation;
        public long Level => level;
        public long Experience => experience;
        public long NextCost => Cost(level);
        public long AvailablePoints => available;
        public long Points(InfiniteAttribute attribute) => ranks.TryGetValue(attribute, out long rank) ? rank : 0;

        internal static long Cost(long n)
        {
            if (n < 0) return 0;
            try { return checked(2500L + 150L * n + 5L * n * n); }
            catch (OverflowException) { return 0; }
        }

        public bool TrySpend(InfiniteAttribute attribute)
        {
            if (available <= 0 || !InfiniteProgression.Allowed(vocation, attribute) || Points(attribute) == long.MaxValue) return false;
            ranks[attribute] = Points(attribute) + 1;
            available--;
            return true;
        }

        internal bool StartRespec(int now, Vocation role)
        {
            if (!Supported || now < 0 || respecDueTick >= 0 || (available >= level && role == vocation) || role == Vocation.None) return false;
            respecRole = role;
            respecDueTick = (long)now + 60000;
            return true;
        }

        internal bool CancelRespec()
        {
            if (respecDueTick < 0) return false;
            respecDueTick = -1;
            return true;
        }

        internal bool FinishRespec(int now, bool peaceful)
        {
            if (!Supported || respecDueTick < 0 || now < respecDueTick || !peaceful) return false;
            respecDueTick = -1;
            vocation = RespecRole;
            ranks.Clear();
            available = level;
            rhythmSide = 0;
            return true;
        }

        // Cost of k successive levels. Decimal intermediates preserve exact integers.
        private static decimal Series(long n, long k)
        {
            decimal count = k;
            decimal pairs = count * (k - 1) / 2;
            return count * Cost(n) + (150m + 10m * n) * pairs + 5m * pairs * (2m * k - 1) / 3;
        }

        private bool Add(double value)
        {
            if (overflow || !(value > 0) || double.IsNaN(value) || double.IsInfinity(value)) return false;
            try {
                long whole = checked((long)value);
                double rest = fraction + (value - whole);
                if (rest >= 1) { whole = checked(whole + 1); rest -= 1; }
                long budget = checked(experience + whole);
                if (Cost(level) == 0) throw new OverflowException();
                // Even the first two million levels cost more than Int64.MaxValue.
                long lo = 0, hi = Math.Min(2000000L, budget / Cost(level));
                while (lo < hi) {
                    long mid = lo + (hi - lo + 1) / 2;
                    if (Series(level, mid) <= budget) lo = mid;
                    else hi = mid - 1;
                }
                long next = checked(level + lo);
                if (Cost(next) == 0) throw new OverflowException();
                long remaining = budget - (long)Series(level, lo);
                long points = checked(available + lo);
                level = next;
                available = points;
                experience = remaining;
                fraction = rest;
                return true;
            }
            catch (OverflowException) {
                overflow = true;
                Log.Warning("[RWoM] Infinite progression XP exceeds its 64-bit storage range. The last valid balance was retained.");
                return false;
            }
        }

        private InfiniteReceipt Receipt(long rootId, int originTick, int now, string family)
        {
            // Adapters supply the original action tick on delayed delivery. Once a
            // receipt can expire, the originating action can never become payable again.
            if (rootId < 0 || originTick < 0 || originTick > now || (long)now - originTick >= 60000) return null;
            int today = now / 60000;
            if (cleanupDay != today) {
                foreach (var id in receipts.Where(p => (long)now - p.Value.Origin >= 60000).Select(p => p.Key).ToArray()) receipts.Remove(id);
                cleanupDay = today;
            }
            if (!receipts.TryGetValue(rootId, out var entry))
                receipts.Add(rootId, entry = new InfiniteReceipt { Origin = originTick, Family = family });
            return entry.Family == family && entry.Origin == originTick ? entry : null;
        }

        internal bool Credit(long rootId, int originTick, int now, DisciplineDomain side, double normalizedXp, bool training)
            => Observe(rootId, originTick, now, side, normalizedXp, training, true, null);

        internal bool Observe(long rootId, int originTick, int now, DisciplineDomain side, double xp, bool training, bool useful, string family)
        {
            if (side != DisciplineDomain.Magic && side != DisciplineDomain.Might || ((int)vocation & (int)side) == 0 ||
                xp < 0 || double.IsNaN(xp) || double.IsInfinity(xp) || overflow) return false;
            var entry = Receipt(rootId, originTick, now, family);
            if (entry == null) return false;
            entry.Useful |= useful;
            entry.Budget = Math.Max(entry.Budget, xp);
            if (!entry.Useful || entry.Budget <= entry.Settled) return false;
            double award = entry.Budget - entry.Settled;
            if (training) {
                int day = now / 60000;
                if (trainingDay != day) { trainingDay = day; trainingRemaining = NextCost / 5d; }
                award = Math.Min(trainingRemaining, award);
            }
            bool first = entry.Settled == 0;
            entry.Settled = entry.Budget;
            if (!Add(award)) return false;
            if (training) trainingRemaining -= award;
            if (!training && first && Points(InfiniteAttribute.Rhythm) > 0) {
                rhythmSide = side;
                rhythmUntil = (long)now + 300;
            }
            return true;
        }

        internal double ConsumeRhythm(DisciplineDomain side, int now)
        {
            if (rhythmSide == 0 || side == rhythmSide || side != DisciplineDomain.Magic && side != DisciplineDomain.Might ||
                now < 0 || now >= rhythmUntil) return 0;
            rhythmSide = 0;
            return InfiniteProgression.Bonus(InfiniteAttribute.Rhythm, Points(InfiniteAttribute.Rhythm));
        }

        internal static void ScribeAmount(ref double value, string key)
        {
            // Scribe writes Double with the current locale but reads it invariantly.
            long bits = BitConverter.DoubleToInt64Bits(value);
            Scribe_Values.Look(ref bits, key);
            if (Scribe.mode == LoadSaveMode.LoadingVars) value = BitConverter.Int64BitsToDouble(bits);
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref respecRole, "respecRole");
            Scribe_Values.Look(ref schema, "schemaVersion", CurrentSchema);
            Scribe_Values.Look(ref respecDueTick, "respecDueTick", -1L);
            Scribe_Values.Look(ref vocation, "vocation");
            Scribe_Values.Look(ref level, "level");
            Scribe_Values.Look(ref experience, "experience");
            Scribe_Values.Look(ref available, "available");
            ScribeAmount(ref fraction, "fraction");
            Scribe_Values.Look(ref overflow, "overflow");
            Scribe_Values.Look(ref Notified, "notified");
            Scribe_Values.Look(ref trainingDay, "trainingDay", -1);
            ScribeAmount(ref trainingRemaining, "trainingRemaining");
            Scribe_Values.Look(ref rhythmSide, "rhythmSide");
            Scribe_Values.Look(ref rhythmUntil, "rhythmUntil");
            Scribe_Collections.Look(ref ranks, "ranks", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref receipts, "receipts", LookMode.Value, LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) { ranks ??= new(); receipts ??= new(); }
        }
    }

    internal sealed class InfiniteReceipt : IExposable
    {
        internal int Origin;
        internal string Family;
        internal bool Useful;
        internal double Budget, Settled;
        public void ExposeData()
        {
            Scribe_Values.Look(ref Origin, "origin");
            Scribe_Values.Look(ref Family, "family");
            Scribe_Values.Look(ref Useful, "useful");
            InfiniteProgressionState.ScribeAmount(ref Budget, "budget");
            InfiniteProgressionState.ScribeAmount(ref Settled, "settled");
        }
    }
}
