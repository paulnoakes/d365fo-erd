using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Waywo.Erd.D365;

namespace Waywo.Erd.Vsix.D365
{
    /// <summary>Gets the metadata provider of the D365FO tools and wraps it in a D365MetadataSource.</summary>
    internal sealed class D365Metadata
    {
        /// <summary>ConfigurationPackage of the D365FO developer tools (from its pkgdef).</summary>
        private static readonly Guid D365ConfigurationPackage = new Guid("0f1355ea-08eb-404d-ae20-fdfaab4c1afc");

        private readonly AsyncPackage package;
        private D365MetadataSource source;

        public D365Metadata(AsyncPackage package)
        {
            this.package = package;
        }

        /// <summary>Null when the D365FO tools are missing or not configured; see LastError.</summary>
        public string LastError { get; private set; }

        public static string IndexCacheFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Waywo", "Erd");

        public async Task<D365MetadataSource> GetSourceAsync()
        {
            if (source != null)
            {
                return source;
            }

            if (D365Assemblies.ToolsPath == null)
            {
                LastError = "The Dynamics 365 Finance and Operations developer tools are not installed in this Visual Studio.";
                return null;
            }

            await package.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (await package.GetServiceAsync(typeof(SVsShell)) is IVsShell shell)
            {
                var guid = D365ConfigurationPackage;
                shell.LoadPackage(ref guid, out _);
            }

            try
            {
                source = CreateSource();
                LastError = source == null ? "The D365FO metadata service is not available yet. Open a D365FO project or the Application Explorer, then try again." : null;
            }
            catch (Exception ex)
            {
                LastError = "Could not reach the D365FO metadata: " + ex.Message;
            }

            return source;
        }

        /// <summary>Forget cached names and relations (after a build or a model change).</summary>
        public void Refresh() => source?.Refresh();

        // Separate method: the JIT loads the D365 types only when this runs, after the resolver is in place.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static D365MetadataSource CreateSource()
        {
            var service = Microsoft.Dynamics.Framework.Tools.Core.AxServiceProvider
                .GetService<Microsoft.Dynamics.Framework.Tools.MetaModel.Core.IDesignMetaModelService>();
            var provider = service?.CurrentMetadataProvider ?? service?.CachedProvider?.MetadataProvider;
            if (provider == null)
            {
                return null;
            }

            var cacheFile = Path.Combine(IndexCacheFolder, "relation-index-" + CacheKey() + ".json");
            var source = new D365MetadataSource(provider, cacheFile);

            var configuration = service.CurrentConfiguration;
            if (configuration != null)
            {
                if (!string.IsNullOrEmpty(configuration.ModelStoreFolder))
                {
                    source.MetadataRoots.Add(configuration.ModelStoreFolder);
                }

                foreach (var path in configuration.ReferencePackagesPaths ?? Enumerable.Empty<string>())
                {
                    if (!source.MetadataRoots.Contains(path, StringComparer.OrdinalIgnoreCase))
                    {
                        source.MetadataRoots.Add(path);
                    }
                }
            }

            return source;
        }

        /// <summary>One cache per D365 tools install and Visual Studio version, so two installs do not share an index.</summary>
        private static string CacheKey()
        {
            var text = (D365Assemblies.ToolsPath ?? string.Empty).ToLowerInvariant();
            unchecked
            {
                uint hash = 2166136261;
                foreach (var c in text)
                {
                    hash = (hash ^ c) * 16777619;
                }

                return hash.ToString("x8");
            }
        }
    }
}
