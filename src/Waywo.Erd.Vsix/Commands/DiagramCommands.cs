using System;
using System.ComponentModel.Design;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.Win32;
using Waywo.Erd.Diagrams;
using Waywo.Erd.Services;
using Waywo.Erd.Vsix.D365;
using Waywo.Erd.Vsix.ToolWindow;
using Task = System.Threading.Tasks.Task;

namespace Waywo.Erd.Vsix.Commands
{
    internal static class DiagramCommands
    {
        public static async Task InitializeAsync(ErdPackage package)
        {
            var commands = (OleMenuCommandService)await package.GetServiceAsync(typeof(IMenuCommandService));
            // Each command takes an optional argument when run from the Command Window or by automation:
            //   D365FOERDiagram.New CustTable        D365FOERDiagram.Open C:\x.erd.json
            //   D365FOERDiagram.Diagnostics C:\temp\report.txt   (writes the report instead of showing it)
            Add(commands, package, PackageIds.NewDiagram, arg => OpenAsync(package, new Diagram { Name = string.IsNullOrEmpty(arg) ? "ER Diagram" : arg + " ER Diagram" }, null, arg), true);
            Add(commands, package, PackageIds.DiagramForActiveTable, arg => ForActiveTableAsync(package));
            Add(commands, package, PackageIds.OpenDiagram, arg => OpenFileAsync(package, arg), true);
            Add(commands, package, PackageIds.Diagnostics, arg => DiagnosticsAsync(package, arg), true);
        }

        private static void Add(OleMenuCommandService commands, ErdPackage package, int id, Func<string, Task> run, bool acceptsArgument = false)
        {
            var command = new OleMenuCommand((s, e) =>
            {
                var arg = ((e as OleMenuCmdEventArgs)?.InValue as string)?.Trim().Trim('"');
                package.JoinableTaskFactory.RunAsync(async () =>
            {
                try
                {
                    Log.Write($"command {id:x} {arg}");
                    await run(string.IsNullOrEmpty(arg) ? null : arg);
                }
                catch (Exception ex)
                {
                    Log.Write($"command {id:x} failed: {ex}");
                    await package.JoinableTaskFactory.SwitchToMainThreadAsync();
                    VsShellUtilities.ShowMessageBox(package, ex.Message, "D365FO ER Diagram",
                        OLEMSGICON.OLEMSGICON_CRITICAL, OLEMSGBUTTON.OLEMSGBUTTON_OK, OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
                }
            }).FileAndForget("Waywo/Erd/Command");
            }, new CommandID(PackageIds.CommandSet, id));

            if (acceptsArgument)
            {
                command.ParametersDescription = "$";
            }

            commands.AddCommand(command);
        }

        internal static async Task OpenAsync(ErdPackage package, Diagram diagram, string filePath, string firstTable)
        {
            var window = await package.OpenWindowAsync();
            var session = new DiagramSession(package, window, diagram, filePath);
            await session.StartAsync(firstTable);
        }

        private static async Task ForActiveTableAsync(ErdPackage package)
        {
            await package.JoinableTaskFactory.SwitchToMainThreadAsync();
            var dte = await package.GetServiceAsync(typeof(EnvDTE.DTE)) as EnvDTE.DTE;
            var table = ActiveTable.Find(dte);
            var diagram = new Diagram { Name = table == null ? "ER Diagram" : table + " ER Diagram" };
            await OpenAsync(package, diagram, null, table);
        }

        private static async Task OpenFileAsync(ErdPackage package, string path)
        {
            await package.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (string.IsNullOrEmpty(path))
            {
                var dialog = new OpenFileDialog { Filter = "ER diagram (*.erd.json)|*.erd.json|All files (*.*)|*.*" };
                if (dialog.ShowDialog() != true)
                {
                    return;
                }

                path = dialog.FileName;
            }

            var diagram = new FileDiagramStore().Load(path);
            await OpenAsync(package, diagram, path, null);
        }

        /// <summary>The spike checks, kept as a support command: what loaded, from where, and how fast.</summary>
        private static async Task DiagnosticsAsync(ErdPackage package, string reportFile)
        {
            var report = new StringBuilder();
            report.AppendLine("D365 tools folder: " + (D365Assemblies.ToolsPath ?? "NOT FOUND"));
            report.AppendLine("Viewer folder: " + ViewerHost.ViewerFolder + (File.Exists(Path.Combine(ViewerHost.ViewerFolder, "index.html")) ? "" : "  (index.html MISSING)"));

            try
            {
                report.AppendLine("WebView2 runtime: " + Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString());
            }
            catch (Exception ex)
            {
                report.AppendLine("WebView2 runtime: NOT AVAILABLE (" + ex.Message + ")");
            }

            var timer = System.Diagnostics.Stopwatch.StartNew();
            var source = await package.Metadata.GetSourceAsync();
            report.AppendLine($"Metadata source: {(source == null ? "NOT AVAILABLE - " + package.Metadata.LastError : "ok")} ({timer.ElapsedMilliseconds} ms)");
            if (source != null)
            {
                var summary = await Task.Run(() =>
                {
                    var t = System.Diagnostics.Stopwatch.StartNew();
                    var names = source.AllTableNames();
                    var cust = source.ReadTable("CustTable", false);
                    return $"Tables: {names.Count}; CustTable fields: {cust?.Fields.Count.ToString() ?? "not found"}; " +
                           $"metadata roots: {string.Join("; ", source.MetadataRoots)}; " +
                           $"CustTable file: {source.FindTableFile("CustTable") ?? "not found"} ({t.ElapsedMilliseconds} ms)";
                });
                report.AppendLine(summary);
                report.AppendLine("Relation index: " + (source.IsIndexed ? source.IndexStatus : "not loaded yet") +
                                  "; cache folder " + D365Metadata.IndexCacheFolder);
            }

            var loaded = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a.GetName().Name.StartsWith("Waywo.Erd", StringComparison.Ordinal) || a.GetName().Name.StartsWith("Microsoft.Web.WebView2", StringComparison.Ordinal))
                .Select(a => $"  {a.GetName().Name} {a.GetName().Version} - {(a.IsDynamic ? "dynamic" : a.Location)}");
            report.AppendLine("Loaded assemblies:");
            report.AppendLine(string.Join(Environment.NewLine, loaded));

            report.AppendLine("Log file: " + Log.FilePath);
            Log.Write("diagnostics:" + Environment.NewLine + report);

            await package.JoinableTaskFactory.SwitchToMainThreadAsync();
            WriteOutput(package, report.ToString());
            if (!string.IsNullOrEmpty(reportFile))
            {
                File.WriteAllText(reportFile, report.ToString());
                return;
            }

            VsShellUtilities.ShowMessageBox(package, report.ToString(), "D365FO ER Diagram - Diagnostics",
                OLEMSGICON.OLEMSGICON_INFO, OLEMSGBUTTON.OLEMSGBUTTON_OK, OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
        }

        private static void WriteOutput(ErdPackage package, string text)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (Package.GetGlobalService(typeof(SVsOutputWindow)) is IVsOutputWindow output)
            {
                var pane = new Guid("5f1b8a3c-7d2e-4b6a-9c0f-3e1d2a4b6c8e");
                output.CreatePane(ref pane, "D365FO ER Diagram", 1, 1);
                output.GetPane(ref pane, out var window);
                window?.OutputStringThreadSafe(text + Environment.NewLine);
                window?.Activate();
            }
        }
    }
}
