using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Waywo.Erd.Vsix.D365
{
    /// <summary>
    /// Our extension references the D365FO developer tools assemblies but does not ship them: they live in the
    /// D365 tools extension folder (random name, for example Extensions\zpdlz251.hj1). This resolver hands back the
    /// copy Visual Studio already loaded, or loads it from that folder.
    /// </summary>
    internal static class D365Assemblies
    {
        private const string MarkerAssembly = "Microsoft.Dynamics.Framework.Tools.Core.17.0";
        private static bool installed;
        private static string toolsPath;

        public static string ToolsPath => toolsPath ?? (toolsPath = FindToolsPath());

        public static void InstallResolver()
        {
            if (installed)
            {
                return;
            }

            installed = true;
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        }

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            var name = new AssemblyName(args.Name).Name;
            if (!name.StartsWith("Microsoft.Dynamics.", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            // Same assembly as the D365 tools use, so types such as IMetadataProvider match.
            var loaded = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, name, StringComparison.OrdinalIgnoreCase));
            if (loaded != null)
            {
                return loaded;
            }

            var folder = ToolsPath;
            var file = folder == null ? null : Path.Combine(folder, name + ".dll");
            return file != null && File.Exists(file) ? Assembly.LoadFrom(file) : null;
        }

        private static string FindToolsPath()
        {
            var loaded = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == MarkerAssembly && !a.IsDynamic);
            if (loaded != null)
            {
                return Path.GetDirectoryName(loaded.Location);
            }

            // devenv.exe is in Common7\IDE; per-machine extensions are in Common7\IDE\Extensions\<random>.
            var ide = AppDomain.CurrentDomain.BaseDirectory;
            var extensions = Path.Combine(ide, "Extensions");
            if (!Directory.Exists(extensions))
            {
                return null;
            }

            return Directory.EnumerateDirectories(extensions)
                .FirstOrDefault(dir => File.Exists(Path.Combine(dir, MarkerAssembly + ".dll")));
        }
    }
}
