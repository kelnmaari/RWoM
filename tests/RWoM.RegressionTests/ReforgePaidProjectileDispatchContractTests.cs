using System.Reflection;
using TorannMagic;
using Verse;
namespace RWoM.RegressionTests;
internal static class ReforgePaidProjectileDispatchContractTests
{
    internal interface IWorld
    {
        Need_Mana Mana { get; }
        object? Receipt { get; }
        IReadOnlyList<Projectile> Created { get; }
        int CreationAttempts { get; }
        Action? BeforeCreate { set; }
        Action<Projectile>? OnCandidate { set; }
        bool UnexpectedSpawnReturn { set; }
        Action? BeforeDebit { set; }
        bool Begin();
        void StripGraphics();
        void Tick(int tick);
    }
    internal sealed record FaultVector(int LastTick, float PaidMana, float DebitMana, int Cooldown);
    internal static readonly IReadOnlyList<string> Boundaries = new[] { "create", "candidate", "spawnReturn", "debit" };
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static object? Get(object value, string name) => value.GetType().GetProperty(name, Instance)!.GetValue(value);
    internal static void EarlyDispatchFault(IWorld w, string boundary, FaultVector expected)
    {
        Check.Equal(true, w.Begin(), "begin"); w.StripGraphics(); Projectile? retained = null;
        if (boundary == "create") w.BeforeCreate = () => throw new InvalidOperationException("native creation fault");
        if (boundary == "candidate") w.OnCandidate = p => { retained = p; throw new InvalidOperationException("after candidate retention"); };
        if (boundary == "spawnReturn") w.UnexpectedSpawnReturn = true;
        if (boundary == "debit") w.BeforeDebit = () => w.Mana.CurLevel = expected.DebitMana;
        for (int tick = 101; tick <= expected.LastTick; tick++) w.Tick(tick);
        Check.Equal("Faulted", Get(w.Receipt!, "Status")!.ToString(), "accepted failure terminal"); Check.Equal(expected.Cooldown, (int)Get(w.Receipt!, "CooldownUntil")!, "accepted cooldown remains");
        Check.Equal(boundary == "debit" ? expected.DebitMana : expected.PaidMana, w.Mana.CurLevel, "no invented rollback"); Check.Equal(boundary == "debit" ? 0 : 1, w.CreationAttempts, "at most one native object attempt");
        if (retained != null) Check.Equal(0, retained.DamageAmount, "retained unspawned object revoked"); if (w.Created.Count > 0) Check.Equal(0, w.Created[0].DamageAmount, "unexpected spawn object revoked");
    }
}
