using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Dynamics.AX.Metadata.MetaModel;
using Waywo.Erd.Model;
using NoYes = Microsoft.Dynamics.AX.Metadata.Core.MetaModel.NoYes;

namespace Waywo.Erd.D365
{
    /// <summary>Maps AxTable and its extensions to the core Table. Ported from the old AxTableAdapter and AxTableFieldAdapter.</summary>
    internal sealed class AxTableMapper
    {
        private readonly Func<string, string> label;

        public AxTableMapper(Func<string, string> label)
        {
            this.label = label;
        }

        public Table Map(AxTable axTable, IEnumerable<AxTableExtension> extensions, string model, bool simplifyTypes)
        {
            var primaryKey = IndexFields(axTable, axTable.PrimaryIndex);
            var clustered = IndexFields(axTable, axTable.ClusteredIndex);

            var table = new Table
            {
                Name = axTable.Name,
                Label = label(axTable.Label),
                Description = label(axTable.DeveloperDocumentation),
                Model = model,
                TableType = axTable.TableType.ToString()
            };
            table.Properties.Add(new KeyValuePair<string, string>("Group", axTable.TableGroup.ToString()));
            table.Properties.Add(new KeyValuePair<string, string>("Cache", axTable.CacheLookup.ToString()));

            table.Fields.Add(new Field
            {
                Name = "RecId",
                DataType = simplifyTypes ? "Long" : "RecId",
                KeyType = axTable.PrimaryIndex == "SurrogateKey" ? KeyType.Primary : KeyType.Surrogate,
                IsClustered = axTable.ClusteredIndex == "SurrogateKey",
                IsMandatory = true
            });

            AddFields(table, axTable.Fields, RelationFields(axTable.Relations), primaryKey, clustered, simplifyTypes, isExtension: false);

            foreach (var extension in extensions)
            {
                AddFields(table, extension.Fields, RelationFields(extension.Relations), primaryKey, clustered, simplifyTypes, isExtension: true);
            }

            return table;
        }

        private static void AddFields(Table table, IEnumerable<AxTableField> fields, HashSet<string> relationFields,
            HashSet<string> primaryKey, HashSet<string> clustered, bool simplifyTypes, bool isExtension)
        {
            foreach (var axField in fields)
            {
                if (table.FindField(axField.Name) != null)
                {
                    continue;
                }

                var field = new Field
                {
                    Name = axField.Name,
                    DataType = DataType(axField, simplifyTypes),
                    IsExtension = isExtension,
                    IsMandatory = axField.Mandatory == NoYes.Yes
                };

                if (primaryKey.Contains(axField.Name))
                {
                    field.KeyType = KeyType.Primary;
                    field.IsMandatory = true;
                }
                else if (relationFields.Contains(axField.Name))
                {
                    field.KeyType = KeyType.Foreign;
                }

                if (clustered.Contains(axField.Name))
                {
                    field.IsClustered = true;
                    field.IsMandatory = true;
                }

                table.Fields.Add(field);
            }
        }

        internal static string DataType(AxTableField field, bool simplifyTypes)
        {
            string type = string.Empty;
            if (field is AxTableFieldEnum enumField)
            {
                type = enumField.EnumType;
            }
            else if (!string.IsNullOrEmpty(field.ExtendedDataType))
            {
                type = field.ExtendedDataType;
            }

            if (!string.IsNullOrEmpty(type) && !simplifyTypes)
            {
                return type;
            }

            switch (field)
            {
                case AxTableFieldEnum _: return "Enum";
                case AxTableFieldInt _: return "Integer";
                case AxTableFieldInt64 _: return "Long";
                case AxTableFieldString _: return "String";
                case AxTableFieldContainer _: return "Container";
                case AxTableFieldDate _: return "Date";
                case AxTableFieldTime _: return "Time";
                case AxTableFieldUtcDateTime _: return "DateTime";
                case AxTableFieldGuid _: return "Guid";
                case AxTableFieldReal _: return "Real";
                default: return string.IsNullOrEmpty(type) ? "Unknown" : type;
            }
        }

        private static HashSet<string> IndexFields(AxTable table, string indexName)
        {
            var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var index = table.Indexes.FirstOrDefault(i => string.Equals(i.Name, indexName, StringComparison.OrdinalIgnoreCase));
            if (index != null)
            {
                foreach (var field in index.Fields)
                {
                    fields.Add(field.DataField);
                }
            }

            return fields;
        }

        private static HashSet<string> RelationFields(IEnumerable<AxTableRelation> relations)
        {
            var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var relation in relations)
            {
                foreach (var constraint in relation.Constraints.OfType<AxTableRelationConstraintField>())
                {
                    var name = constraint.Field ?? string.Empty;
                    int bracket = name.IndexOf('[');
                    fields.Add(bracket >= 0 ? name.Substring(0, bracket) : name);
                }
            }

            return fields;
        }
    }
}
