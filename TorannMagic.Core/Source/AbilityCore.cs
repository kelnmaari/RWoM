using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Verse;

namespace TorannMagic.Core
{
    public static class AbilityCore
    {
        private static Dictionary<string, Def> byId;
        private static IReadOnlyDictionary<string, Def> view;
        // Keep names rather than Def instances across database reloads.
        private static readonly Dictionary<string, (Type type, string name)> aliases = new();
        private static readonly HashSet<Type> aliasTypes = new();

        public static void Invalidate()
        {
            byId = null;
            view = null;
        }

        public static void Register(string spellId, Def def)
        {
            if (string.IsNullOrWhiteSpace(spellId) || string.IsNullOrEmpty(def?.defName)) return;
            EnsureRegistry();
            if (Add(byId, spellId, def))
            {
                string declaredId = def.GetModExtension<SpellIdentityExtension>()?.spellId;
                if (!string.Equals(declaredId, spellId, StringComparison.Ordinal))
                {
                    Type defType = def.GetType();
                    aliases[spellId] = (defType, def.defName);
                    aliasTypes.Add(defType);
                }
            }
        }

        public static Def Resolve(string spellId) => TryResolve(spellId, out var def) ? def : null;

        public static bool TryResolve(string spellId, out Def def)
        {
            def = null;
            if (string.IsNullOrWhiteSpace(spellId)) return false;
            EnsureRegistry();
            return byId.TryGetValue(spellId, out def);
        }

        public static IReadOnlyDictionary<string, Def> Registry
        {
            get { EnsureRegistry(); return view; }
        }

        private static bool Add(Dictionary<string, Def> map, string id, Def def)
        {
            if (map.TryAdd(id, def) || ReferenceEquals(map[id], def)) return true;
            Log.WarningOnce("[RWoM Core] Duplicate spell ID '" + id + "' on " + def.defName
                + "; keeping " + map[id].defName + ".", GenText.StableStringHash("rwom.core.duplicate." + id));
            return false;
        }

        private static void EnsureRegistry()
        {
            if (byId != null) return;
            var map = new Dictionary<string, Def>(StringComparer.Ordinal);
            var current = aliases.Count != 0 ? new Dictionary<(Type, string), Def>() : null;
            foreach (var type in GenDefDatabase.AllDefTypesWithDatabases())
                foreach (var def in GenDefDatabase.GetAllDefsInDatabaseForDef(type))
                {
                    if (current != null && aliasTypes.Contains(def.GetType()))
                        current[(def.GetType(), def.defName)] = def;
                    string id = def.GetModExtension<SpellIdentityExtension>()?.spellId;
                    if (!string.IsNullOrWhiteSpace(id)) Add(map, id, def);
                }
            if (current != null)
            {
                foreach (var alias in aliases)
                    if (current.TryGetValue(alias.Value, out var def)) Add(map, alias.Key, def);
            }
            byId = map;
            view = new ReadOnlyDictionary<string, Def>(map);
        }
    }
}
