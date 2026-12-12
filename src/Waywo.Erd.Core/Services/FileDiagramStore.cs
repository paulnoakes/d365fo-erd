using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Waywo.Erd.Diagrams;

namespace Waywo.Erd.Services
{
    /// <summary>Reads and writes *.erd.json files.</summary>
    public class FileDiagramStore : IDiagramStore
    {
        public const string Extension = ".erd.json";

        public Diagram Load(string location) => Parse(File.ReadAllText(location, Encoding.UTF8));

        public void Save(string location, Diagram diagram) =>
            File.WriteAllText(location, ToJson(diagram), new UTF8Encoding(false));

        public static string ToJson(Diagram diagram) => Json.Serialize(diagram, indented: true);

        public static Diagram Parse(string json)
        {
            var diagram = Json.Deserialize<Diagram>(json) ?? throw new InvalidDataException("The file is empty.");
            if (diagram.Version > Diagram.CurrentVersion)
            {
                throw new InvalidDataException(
                    $"This diagram was saved by a newer version of the extension (file version {diagram.Version}).");
            }

            diagram.Options = diagram.Options ?? new DiagramOptions();
            diagram.Tables = diagram.Tables ?? new List<string>();
            diagram.Tables.Sort(StringComparer.OrdinalIgnoreCase);
            diagram.Positions = new Dictionary<string, Position>(
                diagram.Positions ?? new Dictionary<string, Position>(), StringComparer.OrdinalIgnoreCase);
            return diagram;
        }
    }
}
