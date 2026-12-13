using System.Collections.Generic;
using System.Linq;

namespace Waywo.Erd.Model
{
    /// <summary>Resolved tables and the relations between them, ready to render or export.</summary>
    public class DataModel
    {
        public List<Table> Tables { get; set; } = new List<Table>();
        public List<Relation> Relations { get; set; } = new List<Relation>();

        public Table FindTable(string name) =>
            Tables.FirstOrDefault(t => Relation.Same(t.Name, name));

        /// <summary>True when the field is a key or takes part in a relation shown in this model.</summary>
        public bool IsKeyOrRelated(Table table, Field field) =>
            field.IsKey || Relations.Any(r => r.Touches(table.Name, field.Name));
    }
}
