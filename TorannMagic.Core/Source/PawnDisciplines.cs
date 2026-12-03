using System;
using System.Collections.Generic;
using Verse;

namespace TorannMagic.Core
{
    [Flags]
    public enum DisciplineKind { None = 0, Magic = 1, Might = 2 }
    public enum DisciplineStage { Classic = 0, Foundation = 1, Adept = 2, Master = 3, Ascended = 4 }
    public readonly record struct DisciplineSnapshot(string Id, DisciplineKind Kind, DisciplineStage Stage);

    public static class PawnDisciplines
    {
        internal static Action<Pawn, Action<string, int, int>> HostReader { private get; set; }

        public static bool TryRead(Pawn pawn, out IReadOnlyList<DisciplineSnapshot> disciplines)
        {
            disciplines = Array.Empty<DisciplineSnapshot>();
            if (pawn == null || HostReader == null) return false;
            List<DisciplineSnapshot> rows = null;
            HostReader(pawn, (id, kind, stage) =>
            {
                if (string.IsNullOrEmpty(id)) return;
                DisciplineKind validKind = (DisciplineKind)(kind & (int)(DisciplineKind.Magic | DisciplineKind.Might));
                DisciplineStage validStage = Enum.IsDefined(typeof(DisciplineStage), stage)
                    ? (DisciplineStage)stage
                    : DisciplineStage.Classic;
                rows ??= new List<DisciplineSnapshot>();
                rows.Add(new(id, validKind, validStage));
            });
            disciplines = rows != null ? rows.AsReadOnly() : Array.Empty<DisciplineSnapshot>();
            return true;
        }
    }
}
