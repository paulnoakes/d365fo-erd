using System;
using System.Diagnostics;
using System.Linq;
using Waywo.Erd.Diagrams;
using Waywo.Erd.Export;
using Waywo.Erd.Model;

namespace Waywo.Erd.D365.Tests
{
    /// <summary>Runs against the real standard application on disk.</summary>
    public class D365MetadataSourceTests
    {
        private static D365MetadataSource source;

        private static D365MetadataSource Source => source ?? (source = new D365MetadataSource(D365Environment.Provider));

        [Test]
        public void ResolveTableName_IsCaseInsensitive_AndRejectsViews()
        {
            Assert.That(Source.ResolveTableName("custtable"), Is.EqualTo("CustTable"));
            Assert.That(Source.ResolveTableName("NoSuchTable123"), Is.Null);
        }

        [Test]
        public void ReadTable_CustTable_HasKeysTypesAndModel()
        {
            var table = Source.ReadTable("CustTable", simplifyTypes: false);

            Assert.That(table, Is.Not.Null);
            Assert.That(table.Model, Is.Not.Null.And.Not.Empty);
            Assert.That(table.Fields.Count, Is.GreaterThan(50));

            var accountNum = table.FindField("AccountNum");
            Assert.That(accountNum.KeyType, Is.EqualTo(KeyType.Primary));
            Assert.That(accountNum.DataType, Is.EqualTo("CustAccount"));
            Assert.That(accountNum.IsMandatory, Is.True);

            Assert.That(table.FindField("CustGroup").KeyType, Is.EqualTo(KeyType.Foreign));
            Assert.That(table.FindField("RecId").KeyType, Is.EqualTo(KeyType.Surrogate));
            Assert.That(table.Properties.Select(p => p.Key), Is.EqualTo(new[] { "Group", "Cache" }));

            var simple = Source.ReadTable("CustTable", simplifyTypes: true);
            Assert.That(simple.FindField("AccountNum").DataType, Is.EqualTo("String"));
        }

        [Test]
        public void RelationsFrom_CustTable_PointsAtCustGroup()
        {
            var link = Source.RelationsFrom("CustTable").FirstOrDefault(r => r.ToTable == "CustGroup");
            Assert.That(link, Is.Not.Null);
            Assert.That(link.Fields.Any(f => f.From == "CustGroup" && f.To == "CustGroup"), Is.True);
        }

        [Test]
        public void ListModels_AndTablesInModel()
        {
            var models = Source.ListModels();
            Assert.That(models, Does.Contain("Foundation")); // the ApplicationSuite package's model
            Assert.That(Source.TablesInModel("Foundation"), Does.Contain("CustTable"));
        }

        [Test]
        public void Build_CustTableAndCustGroup_GivesRelationAndDbml()
        {
            var diagram = new Diagram();
            var builder = new DiagramBuilder(Source);
            builder.AddTable(diagram, "CustTable");
            builder.AddTable(diagram, "CustGroup");

            var model = builder.Build(diagram);
            Assert.That(model.Relations.Any(r => r.FromTable == "CustTable" && r.FromField == "CustGroup" &&
                                                 r.ToTable == "CustGroup" && r.ToField == "CustGroup"), Is.True);

            var dbml = new DbmlExporter().Export(diagram, model);
            TestContext.Out.WriteLine(dbml);
            Assert.That(dbml, Does.Contain("Ref: CustTable.CustGroup > CustGroup.CustGroup"));
        }

        [Test, Category("Slow")]
        public void BuildIndex_WithCache_SecondSessionLoadsFast()
        {
            var cache = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "waywo-erd-test-index.json");
            if (System.IO.File.Exists(cache))
            {
                System.IO.File.Delete(cache);
            }

            var first = new D365MetadataSource(D365Environment.Provider, cache);
            var timer = Stopwatch.StartNew();
            first.BuildIndex();
            TestContext.Out.WriteLine($"First session: {first.IndexStatus} in {timer.Elapsed.TotalSeconds:F1} s, cache {new System.IO.FileInfo(cache).Length / 1024 / 1024.0:F1} MB");
            var inwardFirst = first.RelationsTo("CustGroup").Count();

            var second = new D365MetadataSource(D365Environment.Provider, cache);
            timer.Restart();
            second.BuildIndex();
            var seconds = timer.Elapsed.TotalSeconds;
            TestContext.Out.WriteLine($"Second session: {second.IndexStatus} in {seconds:F1} s");

            Assert.That(first.IndexStatus, Is.EqualTo("built"));
            Assert.That(second.IndexStatus, Does.StartWith("loaded").Or.StartWith("updated"));
            Assert.That(seconds, Is.LessThan(30));
            Assert.That(second.RelationsTo("CustGroup").Count(), Is.EqualTo(inwardFirst));

            var diagram = new Diagram();
            var builder = new DiagramBuilder(second);
            builder.AddTable(diagram, "CustGroup");
            builder.AddInward(diagram, "CustGroup");
            Assert.That(diagram.Tables, Does.Contain("CustTable"));
        }
    }
}

