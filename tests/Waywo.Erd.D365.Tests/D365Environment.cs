using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Dynamics.AX.Metadata.Providers;
using Microsoft.Dynamics.AX.Metadata.Storage;

namespace Waywo.Erd.D365.Tests
{
    /// <summary>
    /// Loads the D365 assemblies from the installed developer tools and opens a disk metadata provider
    /// over the local packages folder. Tests are skipped on machines without them.
    /// Override with D365_TOOLS_PATH and D365_PACKAGES_PATH.
    /// </summary>
    [SetUpFixture]
    public class D365Environment
    {
        public static string ToolsPath { get; private set; }
        public static string PackagesPath { get; private set; }

        private static IMetadataProvider provider;

        [OneTimeSetUp]
        public void Setup()
        {
            ToolsPath = Environment.GetEnvironmentVariable("D365_TOOLS_PATH") ?? FindTools();
            PackagesPath = Environment.GetEnvironmentVariable("D365_PACKAGES_PATH") ?? @"C:\AosService\PackagesLocalDirectory";

            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
            {
                if (ToolsPath == null)
                {
                    return null;
                }

                var file = Path.Combine(ToolsPath, new AssemblyName(args.Name).Name + ".dll");
                return File.Exists(file) ? Assembly.LoadFrom(file) : null;
            };
        }

        public static IMetadataProvider Provider
        {
            get
            {
                if (ToolsPath == null || !Directory.Exists(PackagesPath))
                {
                    Assert.Ignore("D365FO developer tools or packages folder not found.");
                }

                return provider ?? (provider = CreateProvider());
            }
        }

        // Kept in its own method so the D365 types load only after the resolver is in place.
        private static IMetadataProvider CreateProvider() => new MetadataProviderFactory().CreateDiskProvider(PackagesPath);

        private static string FindTools()
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            foreach (var version in new[] { "2022", "18" })
            {
                var root = Path.Combine(programFiles, "Microsoft Visual Studio", version);
                if (!Directory.Exists(root))
                {
                    continue;
                }

                var hit = Directory.EnumerateDirectories(root)
                    .Select(edition => Path.Combine(edition, @"Common7\IDE\Extensions"))
                    .Where(Directory.Exists)
                    .SelectMany(Directory.EnumerateDirectories)
                    .FirstOrDefault(dir => File.Exists(Path.Combine(dir, "Microsoft.Dynamics.Framework.Tools.Core.17.0.dll")));
                if (hit != null)
                {
                    return hit;
                }
            }

            return null;
        }
    }
}
