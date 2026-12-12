using System;
using System.IO;
using System.Linq;
using Waywo.Erd.Diagrams;
using Waywo.Erd.Viewer;

namespace Waywo.Erd.D365.Tests
{
    /// <summary>
    /// Writes viewer/sample/*.json from the real standard application, so the viewer can be developed in a
    /// browser without Visual Studio. Run on demand: dotnet test --filter Category=Sample
    /// </summary>
    public class SampleDiagramWriter
    {
        [Test, Category("Sample"), Explicit("Writes files into viewer/sample")]
        public void WriteSample()
        {
            var source = new D365MetadataSource(D365Environment.Provider);
            var builder = new DiagramBuilder(source);
            var diagram = new Diagram { Name = "CustTable (sample)" };
            builder.AddTable(diagram, "CustTable");
            builder.AddOutward(diagram, "CustTable");

            var viewer = ViewerMapper.ToViewer(diagram, builder.Build(diagram));
            var prefixes = new[] { "Cust", "Vend", "Sales", "Purch", "Invent", "Dir", "Logistics" };
            var catalog = new ViewerCatalog
            {
                Tables = source.AllTableNames().Where(t => prefixes.Any(p => t.StartsWith(p, StringComparison.OrdinalIgnoreCase))).ToList(),
                Models = source.ListModels().ToList(),
                ModelLabels = source.ModelDisplayNames()
                    .Where(kv => !string.Equals(kv.Key, kv.Value, StringComparison.OrdinalIgnoreCase))
                    .ToDictionary(kv => kv.Key, kv => kv.Value)
            };

            var folder = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, @"..\..\..\..\..\viewer\sample"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "sample-diagram.json"), Json.Serialize(viewer, indented: true));
            File.WriteAllText(Path.Combine(folder, "sample-catalog.json"), Json.Serialize(catalog, indented: false));
            TestContext.Out.WriteLine($"{viewer.Tables.Count} tables, {viewer.Relations.Count} relations -> {folder}");
        }
    }
}
