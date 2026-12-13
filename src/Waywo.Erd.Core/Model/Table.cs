using System.Collections.Generic;

namespace Waywo.Erd.Model
{
    public class Table
    {
        public string Name { get; set; }
        public string Label { get; set; }
        public string Description { get; set; }
        public string Model { get; set; }

        /// <summary>D365FO table type, for example Regular, TempDB or InMemory.</summary>
        public string TableType { get; set; } = "Regular";

        public bool IsRegular => string.IsNullOrEmpty(TableType) || TableType == "Regular";

        public List<Field> Fields { get; set; } = new List<Field>();

        /// <summary>Extra properties shown in notes, in display order (for example Group, Cache).</summary>
        public List<KeyValuePair<string, string>> Properties { get; set; } = new List<KeyValuePair<string, string>>();

        public Field FindField(string name)
        {
            return Fields.Find(f => string.Equals(f.Name, name, System.StringComparison.OrdinalIgnoreCase));
        }
    }
}
