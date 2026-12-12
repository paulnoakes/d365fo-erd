using System;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.Shell;

namespace Waywo.Erd.Vsix.ToolWindow
{
    /// <summary>One diagram per window, shown as a document tab.</summary>
    [Guid(PackageIds.ToolWindowGuidString)]
    public sealed class ErdToolWindow : ToolWindowPane
    {
        internal ViewerHost Host { get; }
        internal DiagramSession Session { get; set; }

        public ErdToolWindow() : base(null)
        {
            Caption = "ER Diagram";
            Host = new ViewerHost();
            Content = Host;
        }

        internal void SetCaption(string caption)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            Caption = caption;
        }

        protected override void OnClose()
        {
            Session?.Dispose();
            base.OnClose();
        }
    }
}
