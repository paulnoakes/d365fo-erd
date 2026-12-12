using Waywo.Erd.Diagrams;
using Waywo.Erd.Export;
using Waywo.Erd.Model;

namespace Waywo.Erd.Tests
{
    public class ExporterTests
    {
        private static (Diagram, DataModel) Build(FieldMode mode, bool markMandatory = false, params string[] tables)
        {
            var diagram = new Diagram();
            diagram.AddTables(tables);
            diagram.Options.FieldMode = mode;
            diagram.Options.MarkMandatory = markMandatory;
            return (diagram, new DiagramBuilder(InMemoryMetadataSource.Sample()).Build(diagram));
        }

        [Test]
        public void Dbml_KeysMode_ShowsKeysAndRelatedFieldsOnly()
        {
            var (diagram, model) = Build(FieldMode.Keys, false, "CustTable", "CustGroup");
            var dbml = new DbmlExporter().Export(diagram, model).Replace("\r\n", "\n");

            const string expectedCustGroup =
                "Table CustGroup {\n" +
                "  RecId RecId [pk]\n" +
                "  CustGroup CustGroupId [pk]\n" +
                "\n" +
                "  Note: '''\n" +
                "\n" +
                "  CustGroup description\n" +
                "\n" +
                "  Clustered    : CustGroup\n" +
                "  Group        : Main\n" +
                "  '''\n" +
                "}\n";
            Assert.That(dbml, Does.Contain(expectedCustGroup));

            Assert.That(dbml, Does.Contain("  CustGroup CustGroupId\n"));      // related field shown
            Assert.That(dbml, Does.Contain("  InvoiceAccount CustInvoiceAccount\n")); // self relation field shown
            Assert.That(dbml, Does.Not.Contain("CreditMax"));
            Assert.That(dbml, Does.Not.Contain("WayLoyaltyTier"));
            Assert.That(dbml, Does.Contain("Ref: CustTable.CustGroup > CustGroup.CustGroup\n"));
            Assert.That(dbml, Does.Contain("Ref: CustTable.InvoiceAccount > CustTable.AccountNum\n"));
        }

        [Test]
        public void Dbml_FieldModes_ControlStandardAndExtensionFields()
        {
            var (d1, m1) = Build(FieldMode.Standard, false, "CustTable");
            var standard = new DbmlExporter().Export(d1, m1);
            Assert.That(standard, Does.Contain("CreditMax"));
            Assert.That(standard, Does.Not.Contain("WayLoyaltyTier"));

            var (d2, m2) = Build(FieldMode.All, false, "CustTable");
            Assert.That(new DbmlExporter().Export(d2, m2), Does.Contain("WayLoyaltyTier"));
        }

        [Test]
        public void Dbml_MarkMandatory_SortsMandatoryFirstAndAddsNotNull()
        {
            var (diagram, model) = Build(FieldMode.Standard, true, "CustTable");
            var lines = new DbmlExporter().Export(diagram, model).Replace("\r\n", "\n").Split('\n')
                .SkipWhile(l => !l.StartsWith("Table CustTable")).Skip(1).TakeWhile(l => l.Length > 0).ToList();

            Assert.That(lines, Is.EqualTo(new[]
            {
                "  RecId RecId [pk, not null]",
                "  AccountNum CustAccount [pk, not null]",
                "  CustGroup CustGroupId [not null]",
                "  InvoiceAccount CustInvoiceAccount",   // foreign keys before plain fields
                "  Party DirPartyRecId",
                "  CreditMax AmountMST"
            }));
        }

        [Test]
        public void Dbml_ManyAndOneRelations_UseDifferentArrows()
        {
            var src = new InMemoryMetadataSource()
                .Table("A", "M", InMemoryMetadataSource.F("BId", "Id"))
                .Table("B", "M", InMemoryMetadataSource.F("BId", "Id", KeyType.Primary))
                .Relation("A", "B", false, ("BId", "BId"));
            var d = new Diagram();
            d.AddTables(new[] { "A", "B" });
            Assert.That(new DbmlExporter().Export(d, new DiagramBuilder(src).Build(d)), Does.Contain("Ref: A.BId - B.BId"));
        }

        [Test]
        public void Wiki_HasTableSectionsFieldsAndRelations()
        {
            var (diagram, model) = Build(FieldMode.Keys, false, "CustTable", "CustGroup");
            var wiki = new WikiExporter().Export(diagram, model).Replace("\r\n", "\n");

            Assert.That(wiki, Does.Contain("[[_TOC_]]"));
            Assert.That(wiki, Does.Contain("# CustTable\nCustTable description\n"));
            Assert.That(wiki, Does.Contain("|Group|Main|\n|Clustered|AccountNum|\n"));
            Assert.That(wiki, Does.Contain("|AccountNum|CustAccount|Yes|Yes|"));
            Assert.That(wiki, Does.Contain("|CustGroup|CustGroup|CustGroup|Many to one|"));
        }
    }
}
