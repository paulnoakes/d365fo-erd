using System.Collections.Generic;
using Waywo.Erd.Model;

namespace Waywo.Erd.Metadata
{
    /// <summary>
    /// Read-only view of D365FO table metadata. The D365 implementation wraps IMetadataProvider;
    /// tests use an in-memory one. Table names are matched case-insensitively.
    /// </summary>
    public interface IMetadataSource
    {
        IReadOnlyList<string> ListModels();

        /// <summary>The canonical table name, or null when there is no such table (views and maps return null).</summary>
        string ResolveTableName(string name);

        /// <summary>Reads a table with the fields of all its extensions, or null.</summary>
        Table ReadTable(string name, bool simplifyTypes);

        /// <summary>Tables defined in the model, plus tables the model extends.</summary>
        IEnumerable<string> TablesInModel(string model);

        /// <summary>Relations declared on the table and on its extensions.</summary>
        IEnumerable<RelationLink> RelationsFrom(string table);

        /// <summary>Relations on any table (or extension) that point at this table.</summary>
        IEnumerable<RelationLink> RelationsTo(string table);
    }
}
