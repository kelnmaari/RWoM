#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.Reforge
{
    internal static class FireMageCommands
    {
        static long Next(long previous) => previous >= 0 && previous < long.MaxValue ? previous + 1 : 0;
        internal static IEnumerable<Gizmo> For(Pawn p)
        {
            if (!FireMageGameplay.IsProductionBinding(PawnCareerRepository.TryGet(p)) || FireMageGameplay.Owner(p).Owner != CareerOwner.Reforge)
                yield break;
            var f = PawnCareerRepository.TryGet(p).Ledger.GetFamily("InnerFire");
            if(FireMageNpc.EnemyOnly(p))
            {
                var transfer=new Command_Action {defaultLabel="Authorize Fire Mage transfer",defaultDesc="Explicit safe transfer of the saved prepaid career. Requires a free player colonist, no preparation and no active hostile threats. Mana, cooldowns and earned XP are preserved.",action=()=>{if(!FireMageNpc.Transfer(p))Failed();}};
                if(!FireMageNpc.CanTransfer(p))transfer.Disable("Transfer requires a conscious, undrafted free colonist in a map without active hostile threats.");
                yield return transfer;yield break;
            }
            if (f.HasCoreAccess("Core1")) yield return Command(p, "Core1", "Firebolt", "UI/firebolt", () => Target(p, "Core1"));
            if (f.HasCoreAccess("Core2")) yield return Command(p, "Core2", "Fireball", "UI/fireball", () => Target(p, "Core2"));
            if (f.Build.Rank("Core2") == 3) yield return Command(p, "Fireclaw", "Fireclaw", "UI/fireclaw", () => Target(p, "Fireclaw"));
            if (f.HasCoreAccess("Core3"))
            {
                bool on = PawnCareerRepository.TryGet(p).InnerFireSource?.Phase == InnerFireSourcePhase.Active;
                yield return Command(p, "Core3", on ? "Inner Fire: off" : "Inner Fire", "UI/innerfire", () =>
                {
                    if (PawnCareerRepository.TryGet(p)?.InnerFireSource?.Phase == InnerFireSourcePhase.Active) InnerFireSourceCast.Off(p);
                    else Execute(p, "Core3", LocalTargetInfo.Invalid);
                });
            }
            if (f.Build.Rank("ActiveA") > 0) yield return Command(p, "ActiveA", "Firebreak", "UI/innerfire", () => SelectFirebreak(p));
            if (f.Build.Rank("ActiveB") > 0) yield return Command(p, "ActiveB", "Ember Writ", "UI/firebolt", () => SelectWrit(p));
            if (f.Build.Rank("Ultimate") == 1) yield return Command(p, "Ultimate", "Crown of the Firebreak", "UI/firestorm", () => SelectCrown(p));
        }
        static Command_Action Command(Pawn p, string id, string label, string icon, Action action)
        {
            var command = new Command_Action { defaultLabel = label, defaultDesc = Description(id), action = action,
                icon = ContentFinder<Texture2D>.Get(icon, false) ?? BaseContent.BadTex };
            if (!CanUse(p, id, out string reason)) command.Disable(reason);
            return command;
        }
        internal static string Description(string id)
        {
            switch (id)
            {
                case "Core1": return "Firebolt · 15% native mana · 4s cooldown · 60-tick preparation · range 40.";
                case "Core2": return "Fireball · 50% native mana · 20s shared Core2 cooldown · 90-tick preparation · range 120. Blast collateral can hit allies and the caster.";
                case "Fireclaw": return "Fireclaw · rank-3 Core2 alternative · 50% native mana · shared 20s cooldown · 60-tick preparation · range 40. Sweep collateral can hit allies.";
                case "Core3": return "Inner Fire · 300-tick toggle preparation · maintains fixed 40% capacity / 30% regeneration upkeep. Toggle off releases the actual source.";
                case "ActiveA": return "Firebreak · 20% native mana · 30s cooldown. Select 3/5/7 connected cells; right click cancels the selection for free.";
                case "ActiveB": return "Ember Writ · 25% native mana · 40s cooldown. Select 1/2/3 distinct hostile pawns; right click cancels the selection for free.";
                default: return "Crown · 60% native mana · 300-tick visible preparation · 120000-tick cooldown. Interruption pays 6% and locks 6000 ticks. Select center then a cardinal corridor axis. Stationary and no mana regeneration for 1200 ticks.";
            }
        }
        internal static bool CanUse(Pawn p, string id, out string reason)
        {
            reason = null;
            if (FireMageGameplay.Owner(p).Owner != CareerOwner.Reforge) { reason = FireMageGameplay.Suspension(p); return false; }
            if (!FireboltHitDescriptor.Living(p) || p.Downed || p.jobs == null || p.stances == null || p.stances.stunner.Stunned)
            { reason = "The caster must be conscious and on the map."; return false; }
            var a = PawnCareerRepository.TryGet(p); var f = a.Ledger.GetFamily("InnerFire");
            if(FireMageNpc.EnemyOnly(p) && (id!="Core1" || p.Faction==Faction.OfPlayer))
            {reason="The prepaid career requires explicit safe player transfer.";return false;}
            int now = FireboltHitDescriptor.Now, until = 0;
            bool learned;
            switch (id)
            {
                case "Core1": learned = f.HasCoreAccess("Core1"); until = a.FireboltCast?.CooldownUntil ?? 0; break;
                case "Core2": learned = f.HasCoreAccess("Core2"); until = a.FireballCast?.CooldownUntil ?? 0; break;
                case "Fireclaw": learned = f.Build.Rank("Core2") == 3; until = a.FireballCast?.CooldownUntil ?? 0; break;
                case "Core3":
                    if (a.InnerFireSource?.Phase == InnerFireSourcePhase.Active) return true;
                    learned = f.HasCoreAccess("Core3"); until = a.InnerFireSource?.CooldownUntil ?? 0; break;
                case "ActiveA": learned = f.Build.Rank("ActiveA") > 0; until = a.FirebreakCast?.CooldownUntil ?? 0; break;
                case "ActiveB": learned = f.Build.Rank("ActiveB") > 0; until = a.EmberWritCast?.CooldownUntil ?? 0; break;
                case "Ultimate": return CrownCast.CanBegin(p, p.Position, 0, FireMageGameplay.Registry, ProcessStartup.ActiveMode, FireMageGameplay.Selectors(p), out reason);
                default: reason = "Unsupported owned command."; return false;
            }
            if (!learned) { reason = "This ability has not been unlocked."; return false; }
            if (now < until) { reason = "Cooldown: " + (until - now) + " ticks remaining."; return false; }
            if (a.Crown != null && !a.Crown.Terminal) { reason = "Finish or interrupt the current Crown preparation/effect first."; return false; }
            if (id == "Core3") return true;
            string policy = id == "Core1" ? ClosedCastPolicy.Firebolt : id == "Core2" || id == "Fireclaw" ? ClosedCastPolicy.Fireball
                : id == "ActiveA" ? ClosedCastPolicy.Firebreak : ClosedCastPolicy.EmberWrit;
            if (!NativeManaPayment.TryPrepareFor(p, policy, out _)) { reason = "Insufficient available native mana or resource ownership."; return false; }
            return true;
        }
        internal static bool Execute(Pawn p, string id, LocalTargetInfo target)
        {
            if (!CanUse(p, id, out _)) return false;
            var a = PawnCareerRepository.TryGet(p); var r = FireMageGameplay.Registry; var s = FireMageGameplay.Selectors(p); string m = ProcessStartup.ActiveMode;
            switch (id)
            {
                case "Core1": return target.HasThing && PaidFireboltCast.Begin(p, target.Thing,
                    Next(a.FireboltPreparation?.Generation ?? 0), Next(a.FireboltCast?.Sequence ?? 0), r, m, s);
                case "Core2": return PaidFireballCast.Begin(p, target, Next(a.FireballPreparation?.Generation ?? 0), Next(a.FireballCast?.Sequence ?? 0), r, m, s);
                case "Fireclaw": return PaidFireballCast.BeginFireclaw(p, target, Next(a.FireballPreparation?.Generation ?? 0), Next(a.FireballCast?.Sequence ?? 0), r, m, s);
                case "Core3": return InnerFireSourceCast.Begin(p, Next(a.InnerFireSource?.Generation ?? 0), r, m, s);
                default: return false;
            }
        }
        internal static bool ExecuteFirebreak(Pawn p, IntVec3[] cells)
        {
            if (!CanUse(p, "ActiveA", out _) || cells == null || cells.Any(c => !FireMageTargeting.NativeAllows(p, c, 24f, true, false))) return false;
            var a = PawnCareerRepository.TryGet(p);
            return PaidFirebreakCast.TryExecute(p, Next(a.FirebreakCast?.Sequence ?? 0), cells, FireMageGameplay.Registry,
                ProcessStartup.ActiveMode, FireMageGameplay.Selectors(p)) == PaidFirebreakResult.Success;
        }
        internal static bool ExecuteWrit(Pawn p, Pawn[] targets)
        {
            if (!CanUse(p, "ActiveB", out _) || targets == null || targets.Any(t => !FireMageTargeting.NativeAllows(p, t, 26f, false, true))) return false;
            var a = PawnCareerRepository.TryGet(p);
            return PaidEmberWritCast.TryExecute(p, Next(a.EmberWritCast?.Sequence ?? 0), targets, FireMageGameplay.Registry,
                ProcessStartup.ActiveMode, FireMageGameplay.Selectors(p)) == PaidEmberWritResult.Success;
        }
        static void Failed() => Messages.Message("The Fire Mage cast is no longer available; recheck targets, mana and cooldown.", MessageTypeDefOf.RejectInput, false);
        static void Target(Pawn p, string id)
        {
            bool location = id != "Core1"; float range = id == "Core2" ? 120f : 40f;
            Find.Targeter.BeginTargeting(new TargetingParameters { canTargetPawns = true, canTargetBuildings = true, canTargetLocations = location, canTargetSelf = false },
                t => { if (!Execute(p, id, t)) Failed(); },
                t => { if (t.IsValid) GenDraw.DrawTargetHighlight(t); GenDraw.DrawRadiusRing(p.Position, range); },
                t => CanUse(p, id, out _) && FireMageTargeting.NativeAllows(p, t, range, location, true), p);
        }
        static void SelectFirebreak(Pawn p)
        {
            var cells = new List<IntVec3>();
            int limit = 1 + 2 * PawnCareerRepository.TryGet(p).Ledger.GetFamily("InnerFire").Build.Rank("ActiveA");
            Action next = null;
            next = () => Find.Targeter.BeginTargeting(new TargetingParameters { canTargetLocations = true }, t =>
            {
                cells.Add(t.Cell);
                if (cells.Count == limit) { if (!ExecuteFirebreak(p, cells.ToArray())) Failed(); }
                else next();
            }, t => { GenDraw.DrawFieldEdges(cells); if (t.IsValid) GenDraw.DrawTargetHighlight(t); GenDraw.DrawRadiusRing(p.Position, 24f); },
                t => CanUse(p, "ActiveA", out _) && FireMageTargeting.NativeAllows(p, t.Cell, 24f, true, false)
                    && !cells.Contains(t.Cell) && (cells.Count == 0 || cells.Any(c => Math.Abs(c.x - t.Cell.x) + Math.Abs(c.z - t.Cell.z) == 1)), p);
            next();
        }
        static void SelectWrit(Pawn p)
        {
            var targets = new List<Pawn>(); int limit = PawnCareerRepository.TryGet(p).Ledger.GetFamily("InnerFire").Build.Rank("ActiveB");
            Action next = null;
            next = () => Find.Targeter.BeginTargeting(new TargetingParameters { canTargetPawns = true, canTargetSelf = false }, t =>
            {
                targets.Add(t.Pawn);
                if (targets.Count == limit) { if (!ExecuteWrit(p, targets.ToArray())) Failed(); }
                else next();
            }, t => { foreach (var target in targets) GenDraw.DrawTargetHighlight(target); if (t.IsValid) GenDraw.DrawTargetHighlight(t); GenDraw.DrawRadiusRing(p.Position, 26f); },
                t => CanUse(p, "ActiveB", out _) && t.Pawn != null && !t.Pawn.Downed && t.Pawn.HostileTo(p) && !targets.Contains(t.Pawn)
                    && FireMageTargeting.NativeAllows(p, t, 26f, false, true), p);
            next();
        }
        static void SelectCrown(Pawn p)
        {
            Find.Targeter.BeginTargeting(new TargetingParameters { canTargetLocations = true }, selected =>
            {
                IntVec3 center = selected.Cell;
                Func<LocalTargetInfo, int> axis = t => t.Cell.x == center.x ? 0 : 1;
                Find.Targeter.BeginTargeting(new TargetingParameters { canTargetLocations = true }, direction =>
                {
                    var a = PawnCareerRepository.TryGet(p);
                    if (!CanUse(p, "Ultimate", out _) || !CrownCast.Begin(p, center, axis(direction), Next(a.Crown?.Generation ?? 0),
                        FireMageGameplay.Registry, ProcessStartup.ActiveMode, FireMageGameplay.Selectors(p))) Failed();
                }, direction =>
                {
                    GenDraw.DrawFieldEdges(CrownCast.Preview(p.Map, center, 0, false).ToList(), Color.red);
                    if (direction.IsValid) GenDraw.DrawFieldEdges(CrownCast.Preview(p.Map, center, axis(direction), true).ToList(), Color.green);
                }, direction => direction.IsValid && direction.Cell != center
                    && (direction.Cell.x == center.x || direction.Cell.z == center.z) && CanUse(p, "Ultimate", out _), p);
            }, t => { if (t.IsValid) GenDraw.DrawFieldEdges(CrownCast.Preview(p.Map, t.Cell, 0, false).ToList(), Color.red); GenDraw.DrawRadiusRing(p.Position, 28f); },
                t => CanUse(p, "Ultimate", out _) && CrownCast.Geometry(p, t.Cell, 0), p);
        }
    }
}
#endif

