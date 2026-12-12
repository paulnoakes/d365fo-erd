using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Waywo.Erd.Viewer;

namespace Waywo.Erd.Vsix.ToolWindow
{
    /// <summary>WPF control that hosts the bundled web viewer in WebView2 and passes JSON messages both ways.</summary>
    internal sealed class ViewerHost : UserControl
    {
        private const string VirtualHost = "erd.viewer.local";

        private readonly WebView2 webView = new WebView2();
        private readonly TextBlock message = new TextBlock
        {
            Margin = new Thickness(16),
            TextWrapping = TextWrapping.Wrap,
            Text = "Starting the diagram viewer..."
        };

        public ViewerHost()
        {
            var grid = new Grid();
            grid.Children.Add(message);
            grid.Children.Add(webView);
            webView.Visibility = Visibility.Hidden;
            Content = grid;
            message.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            VSColorTheme.ThemeChanged += _ => SendTheme();
        }

        public event EventHandler<ViewerMessage> MessageReceived;

        public bool IsReady { get; private set; }

        public static string ViewerFolder =>
            Path.Combine(Path.GetDirectoryName(typeof(ViewerHost).Assembly.Location), "Viewer");

        public async Task InitializeAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            try
            {
                var userData = Path.Combine(D365.D365Metadata.IndexCacheFolder, "WebView2");
                var environment = await CoreWebView2Environment.CreateAsync(null, userData, DebugOptions());
                await webView.EnsureCoreWebView2Async(environment);

                var core = webView.CoreWebView2;
                core.Settings.AreDevToolsEnabled = true;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.SetVirtualHostNameToFolderMapping(VirtualHost, ViewerFolder, CoreWebView2HostResourceAccessKind.Deny);
                core.WebMessageReceived += OnWebMessage;
                core.NavigationCompleted += (s, e) =>
                {
                    webView.Visibility = Visibility.Visible;
                    message.Visibility = Visibility.Collapsed;
                };
                core.Navigate($"https://{VirtualHost}/index.html");
            }
            catch (Exception ex)
            {
                Log.Write("WebView2 failed: " + ex);
                message.Text = "The diagram viewer could not start. It needs the Microsoft Edge WebView2 runtime, which Visual Studio normally installs.\n\n" + ex.Message;
            }
        }

        private static string DebugPortFile => Path.Combine(D365.D365Metadata.IndexCacheFolder, "webview-debug-port.txt");

        /// <summary>
        /// In test mode (the debug port file exists) a save or export message may name its file, so tests need no
        /// dialog. Otherwise the path is ignored, so page content can never choose where files are written.
        /// </summary>
        public static string TestPath(string path) =>
            !string.IsNullOrWhiteSpace(path) && System.IO.Path.IsPathRooted(path) && File.Exists(DebugPortFile) ? path : null;

        /// <summary>
        /// Developer switch for automated tests: a port number in %LOCALAPPDATA%\Waywo\Erd\webview-debug-port.txt
        /// opens the Chrome DevTools protocol on localhost. Without the file nothing changes.
        /// </summary>
        private static CoreWebView2EnvironmentOptions DebugOptions()
        {
            try
            {
                var file = DebugPortFile;
                if (File.Exists(file) && int.TryParse(File.ReadAllText(file).Trim(), out var port) && port > 1024 && port < 65536)
                {
                    Log.Write("WebView2 remote debugging on localhost:" + port);
                    return new CoreWebView2EnvironmentOptions($"--remote-debugging-port={port} --remote-debugging-address=127.0.0.1");
                }
            }
            catch (Exception)
            {
            }

            return null;
        }

        public void Post(string type, object payload = null)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (webView.CoreWebView2 == null)
            {
                return;
            }

            var json = Newtonsoft.Json.Linq.JObject.FromObject(payload ?? new object(), Newtonsoft.Json.JsonSerializer.Create(Json.Settings));
            json["type"] = type;
            var text = json.ToString(Newtonsoft.Json.Formatting.None);
            Log.Write("host -> viewer " + type + " (" + text.Length + " chars)" + (type == ViewerMessageTypes.Error || type == ViewerMessageTypes.Status ? ": " + json["text"] : ""));
            webView.CoreWebView2.PostWebMessageAsJson(text);
        }

        public void SendTheme()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            string Hex(ThemeResourceKey key)
            {
                var c = VSColorTheme.GetThemedColor(key);
                return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            }

            var background = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey);
            Post(ViewerMessageTypes.Theme, new
            {
                dark = (background.R * 299 + background.G * 587 + background.B * 114) / 1000 < 128,
                colors = new
                {
                    background = Hex(EnvironmentColors.ToolWindowBackgroundColorKey),
                    foreground = Hex(EnvironmentColors.ToolWindowTextColorKey),
                    accent = Hex(EnvironmentColors.AccentMediumColorKey),
                    border = Hex(EnvironmentColors.ToolWindowBorderColorKey),
                    panel = Hex(EnvironmentColors.CommandBarGradientBeginColorKey)
                }
            });
        }

        private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            ViewerMessage received;
            try
            {
                received = Json.Deserialize<ViewerMessage>(e.WebMessageAsJson);
            }
            catch (Exception)
            {
                return; // not ours
            }

            Log.Write("viewer -> host " + (received?.Type ?? "?") +
                (received?.Table != null ? " " + received.Table : "") +
                (received?.Type == ViewerMessageTypes.LogText ? ": " + received.Data : ""));

            if (received?.Type == ViewerMessageTypes.Ready)
            {
                IsReady = true;
                SendTheme();
            }

            if (received != null)
            {
                MessageReceived?.Invoke(this, received);
            }
        }
    }
}
