using System.Collections.Generic;
using System.Linq;
using Waywo.Erd.Diagrams;
using Waywo.Erd.Model;

namespace Waywo.Erd.Export
{
    /// <summary>Which fields of a table an export shows, and in what order. Shared by the text exporters.</summary>
    public static class FieldSelection
    {
        public static IEnumerable<Field> Visible(DataModel model, Table table, DiagramOptions options)
        {
            return Ordered(table, options).Where(f =>
                model.IsKeyOrRelated(table, f) ||
                (f.IsExtension && options.IncludeExtensionFields) ||
                (!f.IsExtension && options.IncludeStandardFields));
        }

        public static IEnumerable<Field> Ordered(Table table, DiagramOptions options)
        {
            return table.Fields
                .OrderBy(f => f.IsMandatory && options.MarkMandatory ? 0 : 1)
                .ThenBy(f => f.KeyType)
                .ThenBy(f => f.Name, System.StringComparer.OrdinalIgnoreCase);
        }
    }
}
