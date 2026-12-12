namespace Waywo.Erd.Model
{
    /// <summary>One field-to-field link of a table relation. A relation with two constraint fields gives two links.</summary>
    public class Relation
    {
        public string Name { get; set; }
        public string FromTable { get; set; }
        public string FromField { get; set; }
        public string ToTable { get; set; }
        public string ToField { get; set; }

        /// <summary>True when many FromTable rows point at one ToTable row.</summary>
        public bool IsMany { get; set; }

        public bool Touches(string table, string field)
        {
            return (Same(FromTable, table) && Same(FromField, field)) || (Same(ToTable, table) && Same(ToField, field));
        }

        internal static bool Same(string a, string b) => string.Equals(a, b, System.StringComparison.OrdinalIgnoreCase);
    }
}
