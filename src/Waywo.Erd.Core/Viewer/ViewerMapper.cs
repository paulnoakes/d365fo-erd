using System;
using System.Collections.Generic;
using System.Linq;
using Waywo.Erd.Diagrams;
using Waywo.Erd.Model;

namespace Waywo.Erd.Viewer
{
    /// <summary>Maps between the C# model and the viewer contract.</summary>
    public static class ViewerMapper
    {
        public static ViewerDiagram ToViewer(Diagram diagram, DataModel model)
        {
            var result = new ViewerDiagram
            {
                Name = diagram.Name,
                Options = new ViewerOptions { FieldMode = FieldModeToString(diagram.Options.FieldMode) }
            };

            foreach (var table in model.Tables)
            {
                var viewerTable = new ViewerTable
                {
                    Name = table.Name,
                    Label = table.Label,
                    Description = table.Description,
                    Model = table.Model,
                    Properties = table.Properties
                        .GroupBy(p => p.Key)
                        .ToDictionary(g => g.Key, g => g.First().Value),
                    Fields = table.Fields.Select(ToViewer).ToList()
                };

                if (diagram.Positions.TryGetValue(table.Name, out var position))
                {
                    viewerTable.Position = new ViewerPosition { X = position.X, Y = position.Y };
                }

                result.Tables.Add(viewerTable);
            }

            result.Relations = model.Relations.Select(r => new ViewerRelation
            {
                Name = r.Name,
                From = new ViewerEnd { Table = r.FromTable, Field = r.FromField },
                To = new ViewerEnd { Table = r.ToTable, Field = r.ToField },
                Many = r.IsMany
            }).ToList();

            return result;
        }

        public static void ApplyPositions(Diagram diagram, IDictionary<string, ViewerPosition> positions)
        {
            if (positions == null)
            {
                return;
            }

            foreach (var entry in positions)
            {
                if (entry.Value != null && diagram.Contains(entry.Key))
                {
                    diagram.Positions[entry.Key] = new Position(entry.Value.X, entry.Value.Y);
                }
            }
        }

        public static string FieldModeToString(FieldMode mode) => mode.ToString().ToLowerInvariant();

        public static bool TryParseFieldMode(string text, out FieldMode mode) =>
            Enum.TryParse(text, true, out mode) && Enum.IsDefined(typeof(FieldMode), mode);

        private static ViewerField ToViewer(Field field) => new ViewerField
        {
            Name = field.Name,
            Type = field.DataType,
            Key = field.KeyType.ToString().ToLowerInvariant(),
            Mandatory = field.IsMandatory,
            Clustered = field.IsClustered,
            Extension = field.IsExtension
        };
    }
}
