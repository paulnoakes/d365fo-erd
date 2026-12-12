using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Dynamics.AX.Metadata.MetaModel;
using Microsoft.Dynamics.AX.Metadata.Providers;
using Waywo.Erd.Metadata;
using Waywo.Erd.Model;
using Cardinality = Microsoft.Dynamics.AX.Metadata.Core.MetaModel.Cardinality;

namespace Waywo.Erd.D365
{
    /// <summary>
    /// IMetadataSource over the D365FO metadata provider (the one Visual Studio uses, or a disk provider).
    /// Inbound relations need an index of every relation in the application: the first use loads it from the
    /// cache file and re-reads only objects changed since, or reads everything when there is no cache.
    /// Call Refresh after metadata changes in the session.
    /// </summary>
    public sealed class D365MetadataSource : IMetadataSource
    {
        private readonly IMetadataProvider provider;
        private readonly AxTableMapper mapper;
        private readonly object gate = new object();

        private Dictionary<string, string> tableNames;          // any case -> canonical name
        private Dictionary<string, List<string>> extensions;    // table -> extension object names
        private RelationIndex index;                            // every relation, by declaring object
        private readonly string indexCachePath;

        /// <param name="provider">The metadata provider (Visual Studio's cached provider, or a disk provider).</param>
        /// <param name="indexCachePath">Where to keep the relation index between sessions; null keeps it in memory only.</param>
        /// <param name="labelResolver">Turns label ids into text; defaults to the D365 label helper.</param>
        public D365MetadataSource(IMetadataProvider provider, string indexCachePath = null, Func<string, string> labelResolver = null)
        {
            this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
            this.indexCachePath = indexCachePath;
            mapper = new AxTableMapper(labelResolver ?? Labels.Resolve);
        }

        /// <summary>True once the inbound-relation index is loaded or built.</summary>
        public bool IsIndexed => index != null;

        /// <summary>Folders that hold packages (Module\Model\AxTable\*.xml). Used to find a table's file.</summary>
        public IList<string> MetadataRoots { get; set; } = new List<string>();

        /// <summary>Every table name, sorted.</summary>
        public IReadOnlyList<string> AllTableNames() =>
            TableNames().Values.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>Model name -> display name (for example Foundation -> Application Suite).</summary>
        public IDictionary<string, string> ModelDisplayNames()
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var model in ListModels())
            {
                try
                {
                    var info = provider.ModelManifest.Read(model);
                    if (info != null && !string.IsNullOrEmpty(info.DisplayName))
                    {
                        result[model] = info.DisplayName;
                    }
                }
                catch (Exception)
                {
                    // leave it out; the picker shows the name
                }
            }

            return result;
        }

        /// <summary>The AxTable XML file of a table, or null when it is not under any of the MetadataRoots.</summary>
        public string FindTableFile(string table)
        {
            var canonical = ResolveTableName(table);
            if (canonical == null)
            {
                return null;
            }

            try
            {
                foreach (var info in provider.Tables.GetModelInfo(canonical) ?? Enumerable.Empty<Microsoft.Dynamics.AX.Metadata.MetaModel.ModelInfo>())
                {
                    foreach (var root in MetadataRoots.Where(r => !string.IsNullOrEmpty(r)))
                    {
                        var file = System.IO.Path.Combine(root, info.Module, info.Name, "AxTable", canonical + ".xml");
                        if (System.IO.File.Exists(file))
                        {
                            return file;
                        }
                    }
                }
            }
            catch (Exception)
            {
            }

            return null;
        }

        /// <summary>What the last BuildIndex did, for logs: "loaded", "updated N objects" or "built".</summary>
        public string IndexStatus { get; private set; }

        /// <summary>Forget cached names and relations, for example after a build or a model change.</summary>
        public void Refresh()
        {
            lock (gate)
            {
                tableNames = null;
                extensions = null;
                index = null; // the next use loads the cache and re-reads what changed
            }
        }

        public IReadOnlyList<string> ListModels() =>
            provider.ModelManifest.ListModels().OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();

        public string ResolveTableName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            return TableNames().TryGetValue(name.Trim(), out var canonical) ? canonical : null;
        }

        public Table ReadTable(string name, bool simplifyTypes)
        {
            var canonical = ResolveTableName(name);
            var axTable = canonical == null ? null : provider.Tables.Read(canonical);
            if (axTable == null)
            {
                return null;
            }

            return mapper.Map(axTable, ReadExtensions(axTable.Name), ModelOf(axTable.Name), simplifyTypes);
        }

        public IEnumerable<string> TablesInModel(string model)
        {
            if (string.IsNullOrEmpty(model))
            {
                return Enumerable.Empty<string>();
            }

            var tables = provider.Tables.ListObjectsForModel(model).ToList();
            tables.AddRange(provider.TableExtensions.ListObjectsForModel(model)
                .Where(e => e.Contains('.'))
                .Select(BaseTableOf));
            return tables;
        }

        public IEnumerable<RelationLink> RelationsFrom(string table)
        {
            var canonical = ResolveTableName(table);
            var axTable = canonical == null ? null : provider.Tables.Read(canonical);
            if (axTable == null)
            {
                return Enumerable.Empty<RelationLink>();
            }

            var links = axTable.Relations.Select(r => ToLink(axTable.Name, r)).ToList();
            foreach (var extension in ReadExtensions(axTable.Name))
            {
                links.AddRange(extension.Relations.Select(r => ToLink(axTable.Name, r)));
            }

            return links;
        }

        public IEnumerable<RelationLink> RelationsTo(string table)
        {
            var canonical = ResolveTableName(table);
            if (canonical == null)
            {
                return Enumerable.Empty<RelationLink>();
            }

            return Index().Inbound.TryGetValue(canonical, out var links) ? links : Enumerable.Empty<RelationLink>();
        }

        /// <summary>
        /// Loads the relation index from the cache and re-reads objects changed since it was saved,
        /// or reads every table and table extension when there is no cache (minutes on a full application).
        /// Call from a background thread; progress reports 0..100.
        /// </summary>
        public void BuildIndex(IProgress<int> progress = null, CancellationToken cancellationToken = default)
        {
            lock (gate)
            {
                if (index != null)
                {
                    return;
                }

                var started = DateTime.UtcNow;
                var cached = indexCachePath == null ? null : RelationIndex.TryLoad(indexCachePath);
                var result = cached ?? new RelationIndex();

                var tableKeys = provider.Tables.GetPrimaryKeys();
                var extensionKeys = provider.TableExtensions.GetPrimaryKeys();

                HashSet<string> changedTables = null, changedExtensions = null;
                if (cached != null)
                {
                    // A day of margin covers clock and time zone differences in file stamps.
                    var since = cached.BuiltUtc.AddDays(-1);
                    var until = started.AddDays(1);
                    changedTables = ModifiedSince(() => provider.Tables.GetPrimaryKeysModifiedInRange(since, until));
                    changedExtensions = ModifiedSince(() => provider.TableExtensions.GetPrimaryKeysModifiedInRange(since, until));
                    if (changedTables == null || changedExtensions == null)
                    {
                        result = new RelationIndex(); // the provider cannot say what changed: read everything
                    }
                }

                var readTables = Refresh(result.Tables, tableKeys, changedTables,
                    key => SafeRead(() => provider.Tables.Read(key)) is AxTable t ? t.Relations.Select(r => ToLink(t.Name, r)).ToList() : null);
                var readExtensions = Refresh(result.Extensions, extensionKeys, changedExtensions,
                    key => SafeRead(() => provider.TableExtensions.Read(key)) is AxTableExtension e ? e.Relations.Select(r => ToLink(BaseTableOf(e.Name), r)).ToList() : null);

                int total = readTables.Count + readExtensions.Count, done = 0, lastReported = -1;
                void Step()
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int percent = total == 0 ? 100 : ++done * 100 / total;
                    if (percent != lastReported)
                    {
                        lastReported = percent;
                        progress?.Report(percent);
                    }
                }

                foreach (var read in readTables.Concat(readExtensions))
                {
                    Step();
                    read();
                }

                progress?.Report(100);
                result.BuiltUtc = started;
                result.Invalidate();
                index = result;
                IndexStatus = cached == null ? "built" : total == 0 ? "loaded" : $"updated {total} objects";

                if (indexCachePath != null) // always, so BuiltUtc moves on and the next refresh window stays small
                {
                    try
                    {
                        result.Save(indexCachePath);
                    }
                    catch (Exception)
                    {
                        // A cache we cannot write only costs time next session.
                    }
                }
            }
        }

        /// <summary>
        /// Drops objects that no longer exist and returns a read action for each object that is new or changed.
        /// With changed == null every object is read.
        /// </summary>
        private static List<Action> Refresh(Dictionary<string, List<RelationLink>> byObject, IList<string> keys,
            HashSet<string> changed, Func<string, List<RelationLink>> read)
        {
            var current = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
            foreach (var gone in byObject.Keys.Where(k => !current.Contains(k)).ToList())
            {
                byObject.Remove(gone);
            }

            var reads = new List<Action>();
            foreach (var key in keys)
            {
                if (changed == null || changed.Contains(key) || !byObject.ContainsKey(key))
                {
                    var k = key;
                    reads.Add(() =>
                    {
                        var links = read(k);
                        if (links == null)
                        {
                            byObject.Remove(k);
                        }
                        else
                        {
                            byObject[k] = links;
                        }
                    });
                }
            }

            return reads;
        }

        private static HashSet<string> ModifiedSince(Func<IList<string>> query)
        {
            try
            {
                return new HashSet<string>(query(), StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private RelationIndex Index()
        {
            if (index == null)
            {
                BuildIndex();
            }

            return index;
        }

        private static RelationLink ToLink(string fromTable, AxTableRelation relation) => new RelationLink
        {
            Name = relation.Name,
            FromTable = fromTable,
            ToTable = relation.RelatedTable,
            IsMany = relation.Cardinality == Cardinality.OneMore || relation.Cardinality == Cardinality.ZeroMore,
            Fields = relation.Constraints
                .OfType<AxTableRelationConstraintField>()
                .Select(c => new FieldPair(c.Field, c.RelatedField))
                .ToList()
        };

        private IEnumerable<AxTableExtension> ReadExtensions(string table)
        {
            if (!Extensions().TryGetValue(table, out var names))
            {
                yield break;
            }

            foreach (var name in names)
            {
                var extension = SafeRead(() => provider.TableExtensions.Read(name));
                if (extension != null)
                {
                    yield return extension;
                }
            }
        }

        private string ModelOf(string table)
        {
            try
            {
                return provider.Tables.GetModelInfo(table)?.FirstOrDefault()?.Name;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private Dictionary<string, string> TableNames()
        {
            var names = tableNames;
            if (names != null)
            {
                return names;
            }

            lock (gate)
            {
                if (tableNames == null)
                {
                    var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var key in provider.Tables.GetPrimaryKeys())
                    {
                        map[key] = key;
                    }

                    tableNames = map;
                }

                return tableNames;
            }
        }

        private Dictionary<string, List<string>> Extensions()
        {
            var map = extensions;
            if (map != null)
            {
                return map;
            }

            lock (gate)
            {
                if (extensions == null)
                {
                    var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    foreach (var key in provider.TableExtensions.GetPrimaryKeys())
                    {
                        var table = BaseTableOf(key);
                        if (!result.TryGetValue(table, out var list))
                        {
                            result[table] = list = new List<string>();
                        }

                        list.Add(key);
                    }

                    extensions = result;
                }

                return extensions;
            }
        }

        /// <summary>"CustTable.WayExtension" -> "CustTable".</summary>
        internal static string BaseTableOf(string extensionName)
        {
            int dot = extensionName.IndexOf('.');
            return dot > 0 ? extensionName.Substring(0, dot) : extensionName;
        }

        // A broken object in one model must not stop the whole diagram.
        private static T SafeRead<T>(Func<T> read) where T : class
        {
            try
            {
                return read();
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
