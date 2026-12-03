using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace TorannMagic
{
    public class CompProperties_MagicyteGrowthPower : CompProperties_Power
    {
        public CompProperties_MagicyteGrowthPower()
        {
            compClass = typeof(CompMagicyteGrowthPower);
        }
    }

    /// <summary>
    /// Supplies virtual power to an Arcane Growth Vat directly from its CompRefuelable
    /// (RawMagicyte) so Building_GrowthVat runs natively in medieval / off-grid colonies
    /// without electricity or industrial components.
    /// </summary>
    public class CompMagicyteGrowthPower : CompPowerTrader
    {
        private CompRefuelable refuelable;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            DetachFromPowerNet();
            refuelable = parent.GetComp<CompRefuelable>();
            PowerOutput = 0f;
            SyncPowerState();
        }

        private void DetachFromPowerNet()
        {
            if (parent?.Map?.powerNetManager != null)
            {
                parent.Map.powerNetManager.Notify_ConnectorDespawned(this);
            }
            connectParent = null;
        }

        public override void CompTick()
        {
            SyncPowerState();
        }

        public override void ReceiveCompSignal(string signal)
        {
            if (signal == "FlickedOn" || signal == "FlickedOff" || signal == "Refueled" || signal == "RanOutOfFuel")
            {
                SyncPowerState();
            }
        }

        public void SyncPowerState()
        {
            if (parent == null || parent.Destroyed) return;
            if (connectParent != null || PowerNet != null)
            {
                DetachFromPowerNet();
            }
            refuelable ??= parent.GetComp<CompRefuelable>();
            bool shouldBeOn = FlickUtility.WantsToBeOn(parent) && refuelable != null && refuelable.HasFuel;
            PowerOutput = 0f;
            if (PowerOn != shouldBeOn)
            {
                PowerOn = shouldBeOn;
            }
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            return Enumerable.Empty<Gizmo>();
        }

        public override string CompInspectStringExtra()
        {
            // CompRefuelable already displays the magicyte fuel status; suppress
            // vanilla's "Not connected to power" inspect line.
            return null;
        }
    }

    public class Building_ArcaneGrowthVat : Building_GrowthVat
    {
        private CompMagicyteGrowthPower magicytePower;
        private CompRefuelable magicyteFuel;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            magicytePower = GetComp<CompMagicyteGrowthPower>();
            magicyteFuel = GetComp<CompRefuelable>();
            magicytePower?.SyncPowerState();
        }

        protected override void Tick()
        {
            magicyteFuel ??= GetComp<CompRefuelable>();
            base.Tick();
            if (Working && magicyteFuel != null && magicyteFuel.HasFuel)
            {
                magicyteFuel.Notify_UsedThisTick();
            }
        }
    }
}
