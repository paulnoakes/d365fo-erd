using System;
using System.IO;

namespace Waywo.Erd.Vsix
{
    /// <summary>Small support log at %LOCALAPPDATA%\Waywo\Erd\erd.log (rolled at 1 MB).</summary>
    internal static class Log
    {
        private static readonly object Gate = new object();

        public static string FilePath => Path.Combine(D365.D365Metadata.IndexCacheFolder, "erd.log");

        public static void Write(string text)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    var file = new FileInfo(FilePath);
                    if (file.Exists && file.Length > 1024 * 1024)
                    {
                        File.Copy(FilePath, FilePath + ".old", true);
                        File.Delete(FilePath);
                    }

                    File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {text}{Environment.NewLine}");
                }
            }
            catch (Exception)
            {
                // logging must never break the extension
            }
        }
    }
}
