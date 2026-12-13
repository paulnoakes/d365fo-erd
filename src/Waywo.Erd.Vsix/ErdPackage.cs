using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.VisualStudio.Shell;
using Waywo.Erd.Vsix.Commands;
using Waywo.Erd.Vsix.D365;
using Waywo.Erd.Vsix.ToolWindow;
using Task = System.Threading.Tasks.Task;

namespace Waywo.Erd.Vsix
{
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [InstalledProductRegistration("D365FO ER Diagram", "Entity relationship diagrams for D365FO tables", "2.0")]
    [Guid(PackageIds.PackageGuidString)]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideToolWindow(typeof(ErdToolWindow), Style = VsDockStyle.MDI, MultiInstances = true, Transient = true)]
    public sealed class ErdPackage : AsyncPackage
    {
        private int nextWindowId;

        internal D365Metadata Metadata { get; private set; }

        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            D365Assemblies.InstallResolver();
            Metadata = new D365Metadata(this);

            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            await DiagramCommands.InitializeAsync(this);
        }

        /// <summary>Opens a new diagram window (each diagram gets its own document tab).</summary>
        internal async System.Threading.Tasks.Task<ErdToolWindow> OpenWindowAsync()
        {
            await JoinableTaskFactory.SwitchToMainThreadAsync();
            var window = (ErdToolWindow)await FindToolWindowAsync(typeof(ErdToolWindow), Interlocked.Increment(ref nextWindowId), true, DisposalToken);
            if (window?.Frame is Microsoft.VisualStudio.Shell.Interop.IVsWindowFrame frame)
            {
                Microsoft.VisualStudio.ErrorHandler.ThrowOnFailure(frame.Show());
            }

            return window;
        }
    }
}
