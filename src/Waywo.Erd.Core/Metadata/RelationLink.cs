using System.Collections.Generic;

namespace Waywo.Erd.Metadata
{
    /// <summary>A relation as declared on a table (or one of its extensions), before it is resolved against a diagram.</summary>
    public class RelationLink
    {
        public string Name { get; set; }

        /// <summary>The table that declares the relation (for an extension, the extended table).</summary>
        public string FromTable { get; set; }
        public string ToTable { get; set; }
        public bool IsMany { get; set; }

        /// <summary>Field constraints only: (field on FromTable, field on ToTable). Fixed-value constraints are left out.</summary>
        public List<FieldPair> Fields { get; set; } = new List<FieldPair>();
    }

    public class FieldPair
    {
        public FieldPair() { }

        public FieldPair(string from, string to)
        {
            From = from;
            To = to;
        }

        public string From { get; set; }
        public string To { get; set; }
    }
}
