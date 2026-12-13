using System;
using System.Collections.Generic;
using System.Linq;

namespace Waywo.Erd.Diagrams
{
    /// <summary>
    /// What the user chose to show: table names, options and table positions.
    /// This is what is saved in an .erd.json file. Resolved metadata lives in DataModel.
    /// </summary>
    public class Diagram
    {
        public const int CurrentVersion = 1;

        public int Version { get; set; } = CurrentVersion;
        public string Name { get; set; } = "ER Diagram";
        public DiagramOptions Options { get; set; } = new DiagramOptions();

        /// <summary>Table names, sorted, no duplicates (case-insensitive).</summary>
        public List<string> Tables { get; set; } = new List<string>();

        public Dictionary<string, Position> Positions { get; set; } =
            new Dictionary<string, Position>(StringComparer.OrdinalIgnoreCase);

        public bool Contains(string table) =>
            Tables.Any(t => string.Equals(t, table, StringComparison.OrdinalIgnoreCase));

        /// <summary>Adds the names that are not there yet. Returns how many were added.</summary>
        public int AddTables(IEnumerable<string> tables)
        {
            int added = 0;
            foreach (var table in tables)
            {
                if (!string.IsNullOrEmpty(table) && !Contains(table))
                {
                    Tables.Add(table);
                    added++;
                }
            }

            if (added > 0)
            {
                Tables.Sort(StringComparer.OrdinalIgnoreCase);
            }

            return added;
        }

        public int RemoveTables(IEnumerable<string> tables)
        {
            var remove = new HashSet<string>(tables, StringComparer.OrdinalIgnoreCase);
            foreach (var table in remove)
            {
                Positions.Remove(table);
            }

            return Tables.RemoveAll(remove.Contains);
        }

        public void Clear()
        {
            Tables.Clear();
            Positions.Clear();
        }
    }
}
