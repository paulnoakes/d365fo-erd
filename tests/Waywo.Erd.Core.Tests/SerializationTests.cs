using Newtonsoft.Json.Linq;
using Waywo.Erd.Diagrams;
using Waywo.Erd.Services;
using Waywo.Erd.Viewer;

namespace Waywo.Erd.Tests
{
    public class SerializationTests
    {
        [Test]
        public void ErdJson_RoundTrip_KeepsTablesOptionsAndPositions()
        {
            var diagram = new Diagram { Name = "Customers" };
            diagram.AddTables(new[] { "CustTable", "CustGroup" });
            diagram.Options.FieldMode = FieldMode.All;
            diagram.Options.IgnoreSelfReferences = true;
            diagram.Positions["CustTable"] = new Position(10.5, 20);

            var json = FileDiagramStore.ToJson(diagram);
            var obj = JObject.Parse(json);
            Assert.That((string)obj["options"]!["fieldMode"], Is.EqualTo("all"));
            Assert.That(obj["positions"]!["CustTable"], Is.Not.Null, "table names in keys must keep their case");

            var loaded = FileDiagramStore.Parse(json);
            Assert.That(loaded.Name, Is.EqualTo("Customers"));
            Assert.That(loaded.Tables, Is.EqualTo(new[] { "CustGroup", "CustTable" }));
            Assert.That(loaded.Options.FieldMode, Is.EqualTo(FieldMode.All));
            Assert.That(loaded.Options.IgnoreSelfReferences, Is.True);
            Assert.That(loaded.Positions["custtable"].X, Is.EqualTo(10.5));
        }

        [Test]
        public void ErdJson_NewerVersion_IsRefused()
        {
            Assert.Throws<InvalidDataException>(() => FileDiagramStore.Parse("{\"version\": 99}"));
        }

        [Test]
        public void ViewerJson_MatchesContract()
        {
            var diagram = new Diagram { Name = "Customers" };
            diagram.AddTables(new[] { "CustTable", "CustGroup" });
            diagram.Positions["CustGroup"] = new Position(5, 6);
            var model = new DiagramBuilder(InMemoryMetadataSource.Sample()).Build(diagram);

            var obj = JObject.Parse(Json.Serialize(ViewerMapper.ToViewer(diagram, model)));

            Assert.That((int)obj["version"]!, Is.EqualTo(1));
            Assert.That((string)obj["options"]!["fieldMode"], Is.EqualTo("keys"));
            var custGroup = obj["tables"]!.First(t => (string)t["name"]! == "CustGroup");
            Assert.That((double)custGroup["position"]!["x"]!, Is.EqualTo(5));
            Assert.That((string)custGroup["properties"]!["Group"], Is.EqualTo("Main"));
            var field = custGroup["fields"]!.First(f => (string)f["name"]! == "CustGroup");
            Assert.That((string)field["key"], Is.EqualTo("primary"));
            Assert.That((bool)field["mandatory"]!, Is.True);
            Assert.That((bool)field["clustered"]!, Is.True);
            Assert.That(obj["tables"]!.First(t => (string)t["name"]! == "CustTable")["position"], Is.Null);

            var relation = obj["relations"]!.First(r => (string)r["to"]!["table"]! == "CustGroup");
            Assert.That((string)relation["from"]!["field"], Is.EqualTo("CustGroup"));
            Assert.That((bool)relation["many"]!, Is.True);
        }

        [Test]
        public void ViewerMessage_ParsesPositionsAndAppliesThem()
        {
            var message = Json.Deserialize<ViewerMessage>(
                "{\"type\":\"positionsChanged\",\"positions\":{\"CustTable\":{\"x\":1,\"y\":2},\"Unknown\":{\"x\":3,\"y\":4}}}");
            var diagram = new Diagram();
            diagram.AddTables(new[] { "CustTable" });

            ViewerMapper.ApplyPositions(diagram, message.Positions);

            Assert.That(message.Type, Is.EqualTo(ViewerMessageTypes.PositionsChanged));
            Assert.That(diagram.Positions.Keys, Is.EqualTo(new[] { "CustTable" }));
            Assert.That(diagram.Positions["CustTable"].Y, Is.EqualTo(2));
        }

        [TestCase("keys", FieldMode.Keys)]
        [TestCase("STANDARD", FieldMode.Standard)]
        [TestCase("all", FieldMode.All)]
        public void FieldMode_Parses(string text, FieldMode expected)
        {
            Assert.That(ViewerMapper.TryParseFieldMode(text, out var mode), Is.True);
            Assert.That(mode, Is.EqualTo(expected));
        }

        [Test]
        public void FieldMode_RejectsJunk() => Assert.That(ViewerMapper.TryParseFieldMode("7", out _), Is.False);
    }
}

namespace Waywo.Erd.Tests
{
    public class ViewerOptionsTests
    {
        [Test]
        public void Options_RoundTripThroughViewer()
        {
            var options = new DiagramOptions { FieldMode = FieldMode.Standard, IgnoreStaging = false, MarkMandatory = true };
            var json = Json.Serialize(new { type = "setOptions", options = ViewerMapper.ToViewer(options) });
            Assert.That(json, Does.Contain("\"fieldMode\":\"standard\"").And.Contain("\"ignoreStaging\":false"));

            var message = Json.Deserialize<ViewerMessage>(json);
            var target = new DiagramOptions();
            var reread = ViewerMapper.ApplyOptions(target, message.Options);

            Assert.That(reread, Is.False);
            Assert.That(target.FieldMode, Is.EqualTo(FieldMode.Standard));
            Assert.That(target.IgnoreStaging, Is.False);
            Assert.That(target.MarkMandatory, Is.True);

            message.Options.SimplifyTypes = true;
            Assert.That(ViewerMapper.ApplyOptions(target, message.Options), Is.True, "type change needs a re-read");
        }
    }
}
