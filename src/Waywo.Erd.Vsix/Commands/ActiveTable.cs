using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using EnvDTE;
using Microsoft.VisualStudio.Shell;

namespace Waywo.Erd.Vsix.Commands
{
    /// <summary>Works out which D365FO table the user is looking at, without the D365 add-in API.</summary>
    internal static class ActiveTable
    {
        private static readonly Regex CaptionName = new Regex(@"^\s*(?<name>[A-Za-z_][A-Za-z0-9_]*)(\.[A-Za-z0-9_]+)?\s*(\[|\(|\*|$)");

        public static string Find(DTE dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (dte == null)
            {
                return null;
            }

            // 1. Solution Explorer has focus: the selected project item.
            if (dte.ActiveWindow?.Type == vsWindowType.vsWindowTypeSolutionExplorer)
            {
                foreach (SelectedItem item in dte.SelectedItems)
                {
                    var name = FromProjectItem(item.ProjectItem);
                    if (name != null)
                    {
                        return name;
                    }
                }
            }

            // 2. The active document: D365 designers open the object's XML file.
            var fromPath = FromPath(dte.ActiveDocument?.FullName);
            if (fromPath != null)
            {
                return fromPath;
            }

            // 3. The window caption, for example "CustTable [AOT]".
            return FromCaption(dte.ActiveWindow?.Caption);
        }

        private static string FromProjectItem(ProjectItem item)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (item == null)
            {
                return null;
            }

            string file = null;
            try
            {
                file = item.FileCount > 0 ? item.FileNames[1] : null;
            }
            catch (ArgumentException)
            {
            }

            return FromPath(file) ?? FromCaption(item.Name);
        }

        internal static string FromPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            var parts = path.Split('\\', '/');
            if (parts.Length < 2)
            {
                return null;
            }

            var folder = parts[parts.Length - 2];
            if (!folder.Equals("AxTable", StringComparison.OrdinalIgnoreCase) &&
                !folder.Equals("AxTableExtension", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var name = Path.GetFileNameWithoutExtension(parts.Last());
            int dot = name.IndexOf('.');
            return dot > 0 ? name.Substring(0, dot) : name;
        }

        internal static string FromCaption(string caption)
        {
            if (string.IsNullOrEmpty(caption))
            {
                return null;
            }

            var match = CaptionName.Match(caption);
            return match.Success ? match.Groups["name"].Value : null;
        }
    }
}
