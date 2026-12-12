using System;
using System.Collections.Generic;
using System.Linq;
using Waywo.Erd.Metadata;
using Waywo.Erd.Model;

namespace Waywo.Erd.Diagrams
{
    /// <summary>
    /// Changes which tables a diagram holds, and resolves a diagram into a DataModel.
    /// Ported from the rules of the original add-in (D365FODataModelProvider).
    /// </summary>
    public class DiagramBuilder
    {
        private readonly IMetadataSource source;

        public DiagramBuilder(IMetadataSource source)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
        }

        public IMetadataSource Source => source;

        /// <summary>Adds one table. Returns false when the table does not exist (or is a view).</summary>
        public bool AddTable(Diagram diagram, string name)
        {
            var resolved = source.ResolveTableName(name?.Trim());
            if (resolved == null)
            {
                return false;
            }

            diagram.AddTables(new[] { resolved });
            return true;
        }

        /// <summary>Adds every table with a relation that points at the given table.</summary>
        public int AddInward(Diagram diagram, string table) =>
            diagram.AddTables(Existing(source.RelationsTo(table).Select(r => r.FromTable)));

        /// <summary>Adds every table the given table points at.</summary>
        public int AddOutward(Diagram diagram, string table) =>
            diagram.AddTables(Existing(source.RelationsFrom(table).Select(r => r.ToTable)));

        /// <summary>Adds the inward and outward tables of every table already in the diagram.</summary>
        public int AddRelated(Diagram diagram)
        {
            var related = new List<string>();
            foreach (var table in diagram.Tables.ToList())
            {
                related.AddRange(source.RelationsTo(table).Select(r => r.FromTable));
                related.AddRange(source.RelationsFrom(table).Select(r => r.ToTable));
            }

            return diagram.AddTables(Existing(related));
        }

        /// <summary>Adds every table defined or extended in the model.</summary>
        public int AddModel(Diagram diagram, string model) =>
            diagram.AddTables(Existing(source.TablesInModel(model)));

        /// <summary>Reads the diagram's tables and links them through their field relations.</summary>
        public DataModel Build(Diagram diagram)
        {
            var options = diagram.Options ?? new DiagramOptions();
            var model = new DataModel();

            foreach (var name in diagram.Tables)
            {
                if (options.IgnoreStaging && IsStagingName(name))
                {
                    continue;
                }

                var table = source.ReadTable(name, options.SimplifyTypes);
                if (table == null || (options.IgnoreStaging && !table.IsRegular))
                {
                    continue;
                }

                model.Tables.Add(table);
            }

            foreach (var fromTable in model.Tables)
            {
                foreach (var link in source.RelationsFrom(fromTable.Name))
                {
                    var toTable = model.FindTable(link.ToTable);
                    if (toTable == null)
                    {
                        continue;
                    }

                    foreach (var pair in link.Fields)
                    {
                        var relation = CreateRelation(fromTable, toTable, link, pair);
                        if (ShouldAdd(fromTable, toTable, model.Relations, relation, options))
                        {
                            model.Relations.Add(relation);
                        }
                    }
                }
            }

            return model;
        }

        public static bool IsStagingName(string table) =>
            table.IndexOf("Staging", StringComparison.Ordinal) >= 0;

        private IEnumerable<string> Existing(IEnumerable<string> names)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
            {
                if (seen.Add(name))
                {
                    var resolved = source.ResolveTableName(name);
                    if (resolved != null)
                    {
                        yield return resolved;
                    }
                }
            }
        }

        private static Relation CreateRelation(Table fromTable, Table toTable, RelationLink link, FieldPair pair)
        {
            // Array field constraints, for example ProjTable.SortingId[1] > ProjSorting.SortingId
            var fromName = pair.From ?? string.Empty;
            int bracket = fromName.IndexOf('[');
            if (bracket >= 0)
            {
                fromName = fromName.Substring(0, bracket);
            }

            var fromField = fromTable.FindField(fromName);
            var toField = toTable.FindField(pair.To ?? string.Empty);

            return new Relation
            {
                Name = link.Name,
                FromTable = fromTable.Name,
                FromField = fromField != null ? fromField.Name : fromName,
                ToTable = toTable.Name,
                ToField = toField != null ? toField.Name : pair.To,
                IsMany = link.IsMany
            };
        }

        private static bool ShouldAdd(Table fromTable, Table toTable, List<Relation> existing, Relation relation, DiagramOptions options)
        {
            bool duplicate = existing.Any(r =>
                (Relation.Same(r.FromTable, relation.FromTable) && Relation.Same(r.FromField, relation.FromField) &&
                 Relation.Same(r.ToTable, relation.ToTable) && Relation.Same(r.ToField, relation.ToField)) ||
                (Relation.Same(r.FromTable, relation.ToTable) && Relation.Same(r.FromField, relation.ToField) &&
                 Relation.Same(r.ToTable, relation.FromTable) && Relation.Same(r.ToField, relation.FromField)));

            if (duplicate)
            {
                return false;
            }

            // Both ends must be real fields of the tables.
            if (fromTable.FindField(relation.FromField) == null || toTable.FindField(relation.ToField) == null)
            {
                return false;
            }

            bool selfReference = Relation.Same(relation.FromTable, relation.ToTable);
            if (selfReference && Relation.Same(relation.FromField, relation.ToField))
            {
                return false;
            }

            return !(selfReference && options.IgnoreSelfReferences);
        }
    }
}
