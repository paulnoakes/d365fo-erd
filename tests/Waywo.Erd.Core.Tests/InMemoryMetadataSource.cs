using Waywo.Erd.Metadata;
using Waywo.Erd.Model;

namespace Waywo.Erd.Tests
{
    /// <summary>A small fake AOT for tests.</summary>
    internal class InMemoryMetadataSource : IMetadataSource
    {
        private readonly Dictionary<string, Table> tables = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<RelationLink> relations = new();
        private readonly Dictionary<string, List<string>> models = new(StringComparer.OrdinalIgnoreCase);

        public int ReadCount { get; private set; }

        public InMemoryMetadataSource Table(string name, string model, params Field[] fields) =>
            Table(name, model, "Regular", fields);

        public InMemoryMetadataSource Table(string name, string model, string tableType, params Field[] fields)
        {
            var table = new Table
            {
                Name = name,
                Model = model,
                TableType = tableType,
                Description = name + " description",
                Fields = new List<Field> { new() { Name = "RecId", DataType = "RecId", KeyType = KeyType.Surrogate, IsMandatory = true } }
            };
            table.Fields.AddRange(fields);
            table.Properties.Add(new("Group", "Main"));
            tables[name] = table;
            InModel(model, name);
            return this;
        }

        public InMemoryMetadataSource InModel(string model, string table)
        {
            if (!models.TryGetValue(model, out var list))
            {
                models[model] = list = new List<string>();
            }

            list.Add(table);
            return this;
        }

        public InMemoryMetadataSource Relation(string from, string to, bool many, params (string From, string To)[] fields)
        {
            relations.Add(new RelationLink
            {
                Name = to,
                FromTable = from,
                ToTable = to,
                IsMany = many,
                Fields = fields.Select(f => new FieldPair(f.From, f.To)).ToList()
            });
            return this;
        }

        public IReadOnlyList<string> ListModels() => models.Keys.OrderBy(m => m).ToList();

        public string ResolveTableName(string name) =>
            name != null && tables.TryGetValue(name, out var t) ? t.Name : null;

        public Table ReadTable(string name, bool simplifyTypes)
        {
            ReadCount++;
            if (!tables.TryGetValue(name, out var t))
            {
                return null;
            }

            return new Table
            {
                Name = t.Name,
                Model = t.Model,
                TableType = t.TableType,
                Description = t.Description,
                Properties = t.Properties.ToList(),
                Fields = t.Fields.Select(f => new Field
                {
                    Name = f.Name,
                    DataType = simplifyTypes ? "Simple" : f.DataType,
                    KeyType = f.KeyType,
                    IsMandatory = f.IsMandatory,
                    IsClustered = f.IsClustered,
                    IsExtension = f.IsExtension
                }).ToList()
            };
        }

        public IEnumerable<string> TablesInModel(string model) =>
            models.TryGetValue(model, out var list) ? list : Enumerable.Empty<string>();

        public IEnumerable<RelationLink> RelationsFrom(string table) =>
            relations.Where(r => string.Equals(r.FromTable, table, StringComparison.OrdinalIgnoreCase));

        public IEnumerable<RelationLink> RelationsTo(string table) =>
            relations.Where(r => string.Equals(r.ToTable, table, StringComparison.OrdinalIgnoreCase));

        public static Field F(string name, string type, KeyType key = KeyType.None, bool mandatory = false, bool clustered = false, bool extension = false) =>
            new() { Name = name, DataType = type, KeyType = key, IsMandatory = mandatory, IsClustered = clustered, IsExtension = extension };

        /// <summary>Customers, groups, transactions and a staging table, like a small slice of the AOT.</summary>
        public static InMemoryMetadataSource Sample()
        {
            return new InMemoryMetadataSource()
                .Table("CustTable", "ApplicationSuite",
                    F("AccountNum", "CustAccount", KeyType.Primary, mandatory: true, clustered: true),
                    F("CustGroup", "CustGroupId", KeyType.Foreign, mandatory: true),
                    F("InvoiceAccount", "CustInvoiceAccount", KeyType.Foreign),
                    F("Party", "DirPartyRecId", KeyType.Foreign),
                    F("CreditMax", "AmountMST"),
                    F("WayLoyaltyTier", "WayLoyaltyTier", extension: true))
                .Table("CustGroup", "ApplicationSuite",
                    F("CustGroup", "CustGroupId", KeyType.Primary, mandatory: true, clustered: true),
                    F("Name", "Description"))
                .Table("CustTrans", "ApplicationSuite",
                    F("AccountNum", "CustAccount", KeyType.Foreign, mandatory: true),
                    F("Voucher", "Voucher"),
                    F("AmountCur", "AmountCur"))
                .Table("DirPartyTable", "Directory",
                    F("PartyNumber", "DirPartyNumber", KeyType.Primary, mandatory: true),
                    F("Name", "DirPartyName"))
                .Table("CustCustomerV3Staging", "ApplicationSuite", "Regular",
                    F("CustomerAccount", "CustAccount"))
                .Table("CustTmpReport", "ApplicationSuite", "TempDB",
                    F("AccountNum", "CustAccount"))
                .InModel("WayCustom", "CustTable")
                .Relation("CustTable", "CustGroup", true, ("CustGroup", "CustGroup"))
                .Relation("CustTable", "CustTable", true, ("InvoiceAccount", "AccountNum"))
                .Relation("CustTable", "DirPartyTable", true, ("Party", "RecId"))
                .Relation("CustTrans", "CustTable", true, ("AccountNum", "AccountNum"))
                .Relation("CustTmpReport", "CustTable", true, ("AccountNum", "AccountNum"))
                .Relation("CustCustomerV3Staging", "CustTable", true, ("CustomerAccount", "AccountNum"));
        }
    }
}
