using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Waywo.Erd.Metadata;

namespace Waywo.Erd.D365
{
    /// <summary>
    /// Every table relation in the application, grouped by the object that declares it (a table or a table extension),
    /// so one object can be re-read without rebuilding the rest. Saved as JSON between Visual Studio sessions.
    /// </summary>
    public sealed class RelationIndex
    {
        public const int CurrentVersion = 1;

        public int Version { get; set; } = CurrentVersion;

        /// <summary>When the scan that produced this index started (UTC). Objects changed after this are re-read.</summary>
        public DateTime BuiltUtc { get; set; }

        public Dictionary<string, List<RelationLink>> Tables { get; set; } =
            new Dictionary<string, List<RelationLink>>(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, List<RelationLink>> Extensions { get; set; } =
            new Dictionary<string, List<RelationLink>>(StringComparer.OrdinalIgnoreCase);

        private Dictionary<string, List<RelationLink>> inbound;

        /// <summary>Related table -> links that point at it.</summary>
        [JsonIgnore]
        public Dictionary<string, List<RelationLink>> Inbound => inbound ?? (inbound = BuildInbound());

        public void Invalidate() => inbound = null;

        private Dictionary<string, List<RelationLink>> BuildInbound()
        {
            var result = new Dictionary<string, List<RelationLink>>(StringComparer.OrdinalIgnoreCase);
            foreach (var link in Tables.Values.Concat(Extensions.Values).SelectMany(l => l))
            {
                if (string.IsNullOrEmpty(link.ToTable))
                {
                    continue;
                }

                if (!result.TryGetValue(link.ToTable, out var list))
                {
                    result[link.ToTable] = list = new List<RelationLink>();
                }

                list.Add(link);
            }

            return result;
        }

        public static RelationIndex TryLoad(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }

                var index = Json.Deserialize<RelationIndex>(File.ReadAllText(path, Encoding.UTF8));
                if (index == null || index.Version != CurrentVersion)
                {
                    return null;
                }

                // Dictionaries come back case-sensitive from JSON.
                index.Tables = new Dictionary<string, List<RelationLink>>(index.Tables ?? new Dictionary<string, List<RelationLink>>(), StringComparer.OrdinalIgnoreCase);
                index.Extensions = new Dictionary<string, List<RelationLink>>(index.Extensions ?? new Dictionary<string, List<RelationLink>>(), StringComparer.OrdinalIgnoreCase);
                return index;
            }
            catch (Exception)
            {
                return null; // a damaged cache is rebuilt
            }
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp = path + ".tmp";
            File.WriteAllText(temp, Json.Serialize(this), new UTF8Encoding(false));
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            File.Move(temp, path);
        }
    }
}
