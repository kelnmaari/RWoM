using System.Linq;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.Odyssey
{
    // Only presentation differs: launch, cooldown, capture and save state stay native.
    public class Building_MagicalGravEngine : Building_GravEngine
    {
        // Spawned things resolve their map by index in the current game. Keep
        // the registry per game so an old engine cannot match a reused index.
        private static readonly ConditionalWeakTable<Game, List<System.WeakReference<Building_MagicalGravEngine>>> enginesByGame
            = new ConditionalWeakTable<Game, List<System.WeakReference<Building_MagicalGravEngine>>>();

        private static List<System.WeakReference<Building_MagicalGravEngine>> CurrentEngines
            => Current.Game != null && enginesByGame.TryGetValue(Current.Game, out var engines) ? engines : null;

        public Building_MagicalGravEngine() => RegisterInCurrentGame();

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            RegisterInCurrentGame();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.PostLoadInit) RegisterInCurrentGame();
        }

        private void RegisterInCurrentGame()
        {
            if (Current.Game == null) return;
            var knownEngines = enginesByGame.GetOrCreateValue(Current.Game);
            for (int i = knownEngines.Count - 1; i >= 0; i--)
            {
                if (!knownEngines[i].TryGetTarget(out var existing) || existing.Destroyed) knownEngines.RemoveAt(i);
                else if (ReferenceEquals(existing, this)) return;
            }
            knownEngines.Add(new System.WeakReference<Building_MagicalGravEngine>(this));
        }

        internal static Building_MagicalGravEngine FindPlayerEngineOnMap(Map map)
        {
            var knownEngines = CurrentEngines;
            if (knownEngines == null) return null;
            Building_MagicalGravEngine localEngine = null;
            Building_MagicalGravEngine heldEngine = null;
            for (int i = knownEngines.Count - 1; i >= 0; i--)
            {
                if (!knownEngines[i].TryGetTarget(out var engine) || engine.Destroyed)
                { knownEngines.RemoveAt(i); continue; }
                if (engine.Faction?.IsPlayer != true || engine.MapHeld != map) continue;
                // MapHeld walks only this engine's owners, including nested minified
                // containers. Prefer map things to engines held inside inventories.
                if (engine.Spawned || engine.ParentHolder is MinifiedThing { Spawned: true })
                    localEngine = engine;
                else
                    heldEngine = engine;
            }
            return localEngine ?? heldEngine;
        }

        internal static bool PlayerHasWorldEngine()
        {
            var knownEngines = CurrentEngines;
            if (knownEngines == null) return false;
            var objects = Find.WorldObjects.AllWorldObjects;
            for (int i = knownEngines.Count - 1; i >= 0; i--)
            {
                if (!knownEngines[i].TryGetTarget(out var engine) || engine.Destroyed)
                { knownEngines.RemoveAt(i); continue; }
                if (engine.Faction?.IsPlayer != true) continue;
                IThingHolder holder = engine.ParentHolder;
                while (holder != null)
                {
                    if (holder is RimWorld.Planet.WorldObject worldObject && !(worldObject is RimWorld.Planet.MapParent)
                        && worldObject.Faction?.IsPlayer == true && objects.Contains(worldObject)) return true;
                    holder = holder.ParentHolder;
                }
            }
            return false;
        }

        public override Graphic Graphic => DefaultGraphic;
        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            if (!AllComps.Any(comp => comp.DontDrawParent()))
            {
                if (def.drawerType == DrawerType.RealtimeOnly || !Spawned)
                    Graphic.Draw(drawLoc, flip ? Rotation.Opposite : Rotation, this);
                SilhouetteUtility.DrawGraphicSilhouette(this, drawLoc);
            }
            Comps_DrawAt(drawLoc, flip);
            Comps_PostDraw();
        }
    }
}
