using Waywo.Erd.Diagrams;
using Waywo.Erd.Model;
using static Waywo.Erd.Tests.InMemoryMetadataSource;

namespace Waywo.Erd.Tests
{
    public class DiagramBuilderTests
    {
        private InMemoryMetadataSource source;
        private DiagramBuilder builder;
        private Diagram diagram;

        [SetUp]
        public void SetUp()
        {
            source = Sample();
            builder = new DiagramBuilder(source);
            diagram = new Diagram();
        }

        [Test]
        public void AddTable_UsesCanonicalName_AndSkipsDuplicates()
        {
            Assert.That(builder.AddTable(diagram, " custtable "), Is.True);
            Assert.That(builder.AddTable(diagram, "CUSTTABLE"), Is.True);
            Assert.That(diagram.Tables, Is.EqualTo(new[] { "CustTable" }));
        }

        [Test]
        public void AddTable_UnknownTable_ReturnsFalse()
        {
            Assert.That(builder.AddTable(diagram, "NoSuchTable"), Is.False);
            Assert.That(diagram.Tables, Is.Empty);
        }

        [Test]
        public void AddOutward_AddsTablesThatTheTablePointsAt()
        {
            builder.AddTable(diagram, "CustTable");
            builder.AddOutward(diagram, "CustTable");
            Assert.That(diagram.Tables, Is.EqualTo(new[] { "CustGroup", "CustTable", "DirPartyTable" }));
        }

        [Test]
        public void AddInward_AddsTablesThatPointAtTheTable()
        {
            builder.AddTable(diagram, "CustGroup");
            builder.AddInward(diagram, "CustGroup");
            Assert.That(diagram.Tables, Is.EqualTo(new[] { "CustGroup", "CustTable" }));
        }

        [Test]
        public void AddRelated_AddsInwardAndOutwardOfEveryTable()
        {
            builder.AddTable(diagram, "CustGroup");
            builder.AddRelated(diagram);
            Assert.That(diagram.Tables, Is.EqualTo(new[] { "CustGroup", "CustTable" }));

            builder.AddRelated(diagram);
            Assert.That(diagram.Tables, Is.EqualTo(new[]
            {
                "CustCustomerV3Staging", "CustGroup", "CustTable", "CustTmpReport", "CustTrans", "DirPartyTable"
            }));
        }

        [Test]
        public void AddModel_AddsTablesInTheModel()
        {
            builder.AddModel(diagram, "Directory");
            builder.AddModel(diagram, "WayCustom");
            Assert.That(diagram.Tables, Is.EqualTo(new[] { "CustTable", "DirPartyTable" }));
        }

        [Test]
        public void Build_IgnoreStaging_LeavesOutStagingAndTempTables()
        {
            diagram.AddTables(new[] { "CustTable", "CustCustomerV3Staging", "CustTmpReport" });

            diagram.Options.IgnoreStaging = true;
            Assert.That(builder.Build(diagram).Tables.Select(t => t.Name), Is.EqualTo(new[] { "CustTable" }));

            diagram.Options.IgnoreStaging = false;
            Assert.That(builder.Build(diagram).Tables, Has.Count.EqualTo(3));
        }

        [Test]
        public void Build_LinksFieldsBetweenTablesInTheDiagram()
        {
            diagram.AddTables(new[] { "CustTable", "CustGroup", "CustTrans" });
            var model = builder.Build(diagram);

            var refs = model.Relations.Select(r => $"{r.FromTable}.{r.FromField} > {r.ToTable}.{r.ToField}").ToList();
            Assert.That(refs, Is.EquivalentTo(new[]
            {
                "CustTable.CustGroup > CustGroup.CustGroup",
                "CustTable.InvoiceAccount > CustTable.AccountNum",
                "CustTrans.AccountNum > CustTable.AccountNum"
            }));
        }

        [Test]
        public void Build_IgnoreSelfReferences_DropsSelfRelations()
        {
            diagram.AddTables(new[] { "CustTable" });
            diagram.Options.IgnoreSelfReferences = true;
            Assert.That(builder.Build(diagram).Relations, Is.Empty);
        }

        [Test]
        public void Build_ArrayFieldConstraint_UsesBaseFieldName()
        {
            var src = new InMemoryMetadataSource()
                .Table("ProjTable", "M", F("SortingId", "ProjSortingId", KeyType.Foreign))
                .Table("ProjSorting", "M", F("SortingId", "ProjSortingId", KeyType.Primary))
                .Relation("ProjTable", "ProjSorting", true, ("SortingId[1]", "sortingid"));
            var d = new Diagram();
            d.AddTables(new[] { "ProjTable", "ProjSorting" });

            var relation = new DiagramBuilder(src).Build(d).Relations.Single();
            Assert.That(relation.FromField, Is.EqualTo("SortingId"));
            Assert.That(relation.ToField, Is.EqualTo("SortingId"));
        }

        [Test]
        public void Build_ReverseDuplicateAndMissingFields_AreSkipped()
        {
            var src = new InMemoryMetadataSource()
                .Table("A", "M", F("BId", "Id"))
                .Table("B", "M", F("BId", "Id", KeyType.Primary))
                .Relation("A", "B", true, ("BId", "BId"))
                .Relation("B", "A", false, ("BId", "BId"))
                .Relation("A", "B", true, ("Missing", "BId"));
            var d = new Diagram();
            d.AddTables(new[] { "A", "B" });

            Assert.That(new DiagramBuilder(src).Build(d).Relations, Has.Count.EqualTo(1));
        }

        [Test]
        public void RemoveTables_AlsoForgetsPositions()
        {
            diagram.AddTables(new[] { "CustTable", "CustGroup" });
            diagram.Positions["custtable"] = new Position(1, 2);
            diagram.RemoveTables(new[] { "CUSTTABLE" });
            Assert.That(diagram.Tables, Is.EqualTo(new[] { "CustGroup" }));
            Assert.That(diagram.Positions, Is.Empty);
        }
    }
}
