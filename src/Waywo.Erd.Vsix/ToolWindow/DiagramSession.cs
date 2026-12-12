using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Shell;
using Microsoft.Win32;
using Waywo.Erd.D365;
using Waywo.Erd.Diagrams;
using Waywo.Erd.Export;
using Waywo.Erd.Services;
using Waywo.Erd.Viewer;
using Task = System.Threading.Tasks.Task;

namespace Waywo.Erd.Vsix.ToolWindow
{
    /// <summary>
    /// The controller behind one diagram window: holds the Diagram, answers the viewer's messages with the
    /// DiagramBuilder, and saves and exports. Metadata work runs on a background thread.
    /// </summary>
    internal sealed class DiagramSession : IDisposable
    {
        private readonly ErdPackage package;
        private readonly ErdToolWindow window;
        private readonly FileDiagramStore store = new FileDiagramStore();
        private readonly SemaphoreSlim busy = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource closing = new CancellationTokenSource();

        private Diagram diagram;
        private string filePath;
        private bool dirty;
        private D365MetadataSource source;
        private DiagramBuilder builder;
        private readonly List<string> pendingTables = new List<string>();

        public DiagramSession(ErdPackage package, ErdToolWindow window, Diagram diagram, string filePath)
        {
            this.package = package;
            this.window = window;
            this.diagram = diagram ?? new Diagram();
            this.filePath = filePath;
            window.Session = this;
            window.Host.MessageReceived += (s, m) => package.JoinableTaskFactory.RunAsync(() => HandleAsync(m)).FileAndForget("Waywo/Erd/Message");
        }

        public string FilePath => filePath;

        public async Task StartAsync(string firstTable = null)
        {
            if (!string.IsNullOrEmpty(firstTable))
            {
                pendingTables.Add(firstTable);
            }

            UpdateCaption();
            await window.Host.InitializeAsync();
        }

        public void Dispose() => closing.Cancel();

        private async Task HandleAsync(ViewerMessage message)
        {
            await package.JoinableTaskFactory.SwitchToMainThreadAsync();
            try
            {
                switch (message.Type)
                {
                    case ViewerMessageTypes.Ready:
                        await OnReadyAsync();
                        break;
                    case ViewerMessageTypes.AddTable:
                        await ChangeAsync(b => b.AddTable(diagram, message.Table) ? 1 : NotFound(message.Table));
                        break;
                    case ViewerMessageTypes.AddInward:
                        await ChangeAsync(b => b.AddInward(diagram, message.Table), needsIndex: true);
                        break;
                    case ViewerMessageTypes.AddOutward:
                        await ChangeAsync(b => b.AddOutward(diagram, message.Table));
                        break;
                    case ViewerMessageTypes.AddRelated:
                        await ChangeAsync(b => b.AddRelated(diagram), needsIndex: true);
                        break;
                    case ViewerMessageTypes.AddModel:
                        await ChangeAsync(b => b.AddModel(diagram, message.Model));
                        break;
                    case ViewerMessageTypes.Remove:
                        await ChangeAsync(b => diagram.RemoveTables(message.Tables ?? new List<string>()));
                        break;
                    case ViewerMessageTypes.Clear:
                        await ChangeAsync(b => { var n = diagram.Tables.Count; diagram.Clear(); return n; });
                        break;
                    case ViewerMessageTypes.SetOptions:
                        ViewerMapper.ApplyOptions(diagram.Options, message.Options);
                        await ChangeAsync(b => 1);
                        break;
                    case ViewerMessageTypes.FieldModeChanged:
                        if (ViewerMapper.TryParseFieldMode(message.FieldMode, out var mode))
                        {
                            diagram.Options.FieldMode = mode; // the viewer already redrew
                            MarkDirty();
                        }
                        break;
                    case ViewerMessageTypes.PositionsChanged:
                        ViewerMapper.ApplyPositions(diagram, message.Positions);
                        MarkDirty();
                        break;
                    case ViewerMessageTypes.Refresh:
                        package.Metadata.Refresh();
                        await ChangeAsync(b => 1);
                        break;
                    case ViewerMessageTypes.Save:
                        Save(saveAs: false, ViewerHost.TestPath(message.Path));
                        break;
                    case ViewerMessageTypes.SaveAs:
                        Save(saveAs: true, ViewerHost.TestPath(message.Path));
                        break;
                    case ViewerMessageTypes.Export:
                        ExportImage(message.Format, message.Data, ViewerHost.TestPath(message.Path));
                        break;
                    case ViewerMessageTypes.RequestExport:
                        await ExportTextAsync(message.Format);
                        break;
                    case ViewerMessageTypes.OpenInDesigner:
                        OpenInDesigner(message.Table);
                        break;
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                window.Host.Post(ViewerMessageTypes.Error, new { text = ex.Message });
            }
        }

        private async Task OnReadyAsync()
        {
            window.Host.Post(ViewerMessageTypes.Status, new { text = "Connecting to the D365FO metadata..." });
            source = await package.Metadata.GetSourceAsync();
            if (source == null)
            {
                window.Host.Post(ViewerMessageTypes.Error, new { text = package.Metadata.LastError });
                return;
            }

            builder = new DiagramBuilder(source);
            var catalog = await Task.Run(() => new ViewerCatalog
            {
                Tables = source.AllTableNames().ToList(),
                Models = source.ListModels().ToList(),
                ModelLabels = source.ModelDisplayNames()
                    .Where(kv => !string.Equals(kv.Key, kv.Value, StringComparison.OrdinalIgnoreCase))
                    .ToDictionary(kv => kv.Key, kv => kv.Value)
            });
            window.Host.Post(ViewerMessageTypes.Catalog, new { catalog });

            foreach (var table in pendingTables)
            {
                builder.AddTable(diagram, table);
            }

            pendingTables.Clear();
            await PushAsync();
            window.Host.Post(ViewerMessageTypes.Status, new { text = "" });
        }

        /// <summary>Applies a change on a background thread, then redraws.</summary>
        private async Task ChangeAsync(Func<DiagramBuilder, int> change, bool needsIndex = false)
        {
            if (builder == null)
            {
                window.Host.Post(ViewerMessageTypes.Error, new { text = package.Metadata.LastError ?? "The D365FO metadata is not available." });
                return;
            }

            await busy.WaitAsync(closing.Token);
            try
            {
                if (needsIndex && !source.IsIndexed)
                {
                    await BuildIndexAsync();
                }

                await Task.Run(() => change(builder), closing.Token);
                MarkDirty();
                await PushAsync();
            }
            finally
            {
                busy.Release();
            }
        }

        private async Task BuildIndexAsync()
        {
            await package.JoinableTaskFactory.SwitchToMainThreadAsync();
            window.Host.Post(ViewerMessageTypes.Status, new { text = "Reading table relations (the first time takes a few minutes)...", progress = 0 });
            var progress = new Progress<int>(p => package.JoinableTaskFactory.RunAsync(async () =>
            {
                await package.JoinableTaskFactory.SwitchToMainThreadAsync();
                window.Host.Post(ViewerMessageTypes.Status, new { text = $"Reading table relations... {p}%", progress = p });
            }).FileAndForget("Waywo/Erd/Progress"));

            await Task.Run(() => source.BuildIndex(progress, closing.Token), closing.Token);
            await package.JoinableTaskFactory.SwitchToMainThreadAsync();
            window.Host.Post(ViewerMessageTypes.Status, new { text = "" });
        }

        private async Task PushAsync()
        {
            var model = await Task.Run(() => builder.Build(diagram), closing.Token);
            await package.JoinableTaskFactory.SwitchToMainThreadAsync();
            window.Host.Post(ViewerMessageTypes.Load, new { diagram = ViewerMapper.ToViewer(diagram, model) });
        }

        private int NotFound(string table)
        {
            package.JoinableTaskFactory.RunAsync(async () =>
            {
                await package.JoinableTaskFactory.SwitchToMainThreadAsync();
                window.Host.Post(ViewerMessageTypes.Error, new { text = $"There is no table named '{table}'. Views and maps are not shown." });
            }).FileAndForget("Waywo/Erd/NotFound");
            return 0;
        }

        private void Save(bool saveAs, string testPath = null)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (testPath != null)
            {
                filePath = testPath;
                diagram.Name = Path.GetFileName(filePath).Replace(FileDiagramStore.Extension, string.Empty);
            }
            else if (saveAs || filePath == null)
            {
                var dialog = new SaveFileDialog
                {
                    Filter = "ER diagram (*.erd.json)|*.erd.json",
                    FileName = SafeFileName(diagram.Name) + FileDiagramStore.Extension,
                    AddExtension = false
                };
                if (dialog.ShowDialog() != true)
                {
                    return;
                }

                filePath = dialog.FileName.EndsWith(FileDiagramStore.Extension, StringComparison.OrdinalIgnoreCase)
                    ? dialog.FileName
                    : Path.ChangeExtension(dialog.FileName, null) + FileDiagramStore.Extension;
                diagram.Name = Path.GetFileName(filePath).Replace(FileDiagramStore.Extension, string.Empty);
            }

            store.Save(filePath, diagram);
            dirty = false;
            UpdateCaption();
        }

        private void ExportImage(string format, string data, string testPath = null)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (string.IsNullOrEmpty(data))
            {
                return;
            }

            bool png = string.Equals(format, "png", StringComparison.OrdinalIgnoreCase);
            var target = testPath;
            if (target == null)
            {
                var dialog = new SaveFileDialog
                {
                    Filter = png ? "PNG image (*.png)|*.png" : "SVG image (*.svg)|*.svg",
                    FileName = SafeFileName(diagram.Name) + (png ? ".png" : ".svg")
                };
                if (dialog.ShowDialog() != true)
                {
                    return;
                }

                target = dialog.FileName;
            }

            if (png)
            {
                var comma = data.IndexOf(',');
                File.WriteAllBytes(target, Convert.FromBase64String(comma >= 0 ? data.Substring(comma + 1) : data));
            }
            else
            {
                File.WriteAllText(target, data, new System.Text.UTF8Encoding(false));
            }

            Log.Write($"exported {format} to {target}");
        }

        /// <summary>Opens DBML or wiki markdown as a new, unsaved document, like the original add-in.</summary>
        private async Task ExportTextAsync(string format)
        {
            if (builder == null)
            {
                return;
            }

            IExporter exporter = string.Equals(format, "wiki", StringComparison.OrdinalIgnoreCase) ? (IExporter)new WikiExporter() : new DbmlExporter();
            var model = await Task.Run(() => builder.Build(diagram), closing.Token);
            var text = exporter.Export(diagram, model);

            await package.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (await package.GetServiceAsync(typeof(EnvDTE.DTE)) is EnvDTE.DTE dte)
            {
                dte.ItemOperations.NewFile(@"General\Text File", SafeFileName(diagram.Name) + exporter.FileExtension);
                if (dte.ActiveDocument?.Object("TextDocument") is EnvDTE.TextDocument document)
                {
                    document.StartPoint.CreateEditPoint().Insert(text);
                }
            }
        }

        private void OpenInDesigner(string table)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            // Without the D365 add-in API the dependable route is the table's XML file, which the D365 tools open in their designer.
            var file = source?.FindTableFile(table);
            if (file != null && File.Exists(file))
            {
                VsShellUtilities.OpenDocument(package, file);
            }
            else
            {
                window.Host.Post(ViewerMessageTypes.Error, new { text = $"Could not find the file for {table}. Open it from the Application Explorer." });
            }
        }

        private void MarkDirty()
        {
            if (!dirty)
            {
                dirty = true;
                UpdateCaption();
            }
        }

        private void UpdateCaption()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            window.SetCaption((diagram.Name ?? "ER Diagram") + (dirty ? " *" : string.Empty));
        }

        private static string SafeFileName(string name)
        {
            name = string.IsNullOrWhiteSpace(name) ? "ER Diagram" : name;
            foreach (var c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }

            return name;
        }
    }
}
