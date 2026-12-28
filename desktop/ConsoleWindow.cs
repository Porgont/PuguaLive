using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace PuguaLive {
    // The tray owns the Node service. There is only one editor per instance,
    // including while it is hidden, so restoring it keeps the undo stack.
    internal sealed partial class ConsoleWindow : Form {
        readonly Uri home;
        readonly Action quit, fallback;
        readonly Label status;
        readonly bool softwareRendering;
        readonly int serverId;
        Control view;
        bool asking, failed, wasMinimized;
        FormWindowState lastState = FormWindowState.Normal;

        internal ConsoleWindow(string address, Icon logo, Version version, Action quit, Action fallback, bool softwareRendering, int serverId) {
            home = new Uri(address);
            this.serverId = serverId;
            this.softwareRendering = softwareRendering;
            this.quit = quit;
            this.fallback = fallback;
            Text = Program.Name + "  ·  控制台   V" + version;
            Icon = logo;
            StartPosition = FormStartPosition.CenterScreen;
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(1540, area.Width * 94 / 100), Math.Min(990, area.Height * 92 / 100));
            MinimumSize = new Size(Math.Min(780, area.Width), Math.Min(520, area.Height));
            if (area.Width < 1350 || area.Height < 820) WindowState = FormWindowState.Maximized;
            BackColor = Color.FromArgb(24, 27, 35);
            status = new Label {
                Text = "正在打开直播控制台…", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.White, Font = new Font("Microsoft YaHei UI", 11)
            };
            Controls.Add(status);
        }
        internal void ShowConsole() {
            if (asking) return;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = lastState;
            Activate();
            if (roomSelected) roomView?.Focus(); else view?.Focus();
        }
        protected override async void OnShown(EventArgs e) {
            base.OnShown(e);
            // Allow the native window and the tray to respond while the
            // evergreen runtime loads. A silent tray launch never gets here.
            try { await LoadEditor(); }
            catch { UseBrowser(); }
        }
        // Drop only complete GPU switches. Preserve quoted values, escaped quotes,
        // unrelated arguments (including --disable-gpu-*) and the end of options.
        internal static string AutoRenderingArguments(string args) {
            if (string.IsNullOrEmpty(args)) return args;
            var output = new StringBuilder(args.Length);
            int start = 0;
            bool removed = false, quoted = false;
            int slashes = 0;
            for (int i = 0; i <= args.Length; i++) {
                if (i < args.Length) {
                    char c = args[i];
                    if (c == '\\') { slashes++; continue; }
                    if (c == '"' && slashes % 2 == 0) quoted = !quoted;
                    slashes = 0;
                    if (quoted || !char.IsWhiteSpace(c)) continue;
                }
                string token = args.Substring(start, i - start).Trim('"');
                if (token == "--") { output.Append(args, start, args.Length - start); break; }
                if (token == "--disable-gpu" || token == "--disable-gpu-compositing") {
                    removed = true;
                } else {
                    output.Append(args, start, i - start);
                    if (i < args.Length) output.Append(args[i]);
                }
                start = i + 1;
            }
            if (!removed) return args;
            return output.Length == 0 || string.IsNullOrWhiteSpace(output.ToString()) ? null : output.ToString();
        }
        async Task<CoreWebView2Environment> CreateEnvironment(string profile) {
            var options = new CoreWebView2EnvironmentOptions();
            if (File.Exists(Path.Combine(Program.AppDir, "room-bridge", "manifest.json"))) {
                try { options.AreBrowserExtensionsEnabled = true; }
                catch (NotImplementedException) { } // Keep the regular editor usable on older runtimes.
            }
            if (softwareRendering) {
                options.AdditionalBrowserArguments = "--disable-gpu --disable-gpu-compositing";
                return await CoreWebView2Environment.CreateAsync(null, profile, options);
            }
            const string key = "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS";
            string inherited = Environment.GetEnvironmentVariable(key);
            string local = AutoRenderingArguments(inherited);
            if (local == inherited) return await CoreWebView2Environment.CreateAsync(null, profile, options);
            // WebView2 appends inherited flags to its options. Limit the change
            // to this process while creating the environment, even on failure.
            Environment.SetEnvironmentVariable(key, local, EnvironmentVariableTarget.Process);
            try { return await CoreWebView2Environment.CreateAsync(null, profile, options); }
            finally { Environment.SetEnvironmentVariable(key, inherited, EnvironmentVariableTarget.Process); }
        }
        async Task LoadEditor() {
            CoreWebView2Environment.SetLoaderDllFolderPath(Program.Runtime);
            var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                       "PuguaLive", "WebView2", Program.FolderId);
            var environment = await CreateEnvironment(profile);
            if (IsDisposed || Disposing) return;
            var web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
            view = web;
            Controls.Add(web);
            await web.EnsureCoreWebView2Async(environment);
            if (IsDisposed || Disposing) return;
            var core = web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            BindResourceMeter(core, serverId);
            await BindRoomControls(core);
            if (IsDisposed || Disposing) return;
            core.NavigationStarting += (sender, args) => {
                Uri target;
                if (Uri.TryCreate(args.Uri, UriKind.Absolute, out target) &&
                    target.Scheme == home.Scheme && target.Authority == home.Authority) return;
                args.Cancel = true;
                if (args.IsUserInitiated) OpenLink(args.Uri);
            };
            core.NewWindowRequested += (sender, args) => {
                args.Handled = true;
                OpenLink(args.Uri);
            };
            core.ProcessFailed += (sender, args) => {
                if (args.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited ||
                    args.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) UseBrowser();
            };
            core.NavigationCompleted += (sender, args) => {
                if (IsDisposed || failed) return;
                if (!args.IsSuccess) {
                    if (args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled) UseBrowser();
                    return;
                }
                ReportEditorVisibility(core);
                if (status.IsDisposed) return;
                status.Dispose();
                web.BringToFront();
                if (ContainsFocus) web.Focus();
            };
            UpdateVisibility();
            core.Navigate(home.AbsoluteUri);
        }
        void OpenLink(string address) {
            Uri target;
            if (!Uri.TryCreate(address, UriKind.Absolute, out target) ||
                (target.Scheme != Uri.UriSchemeHttp && target.Scheme != Uri.UriSchemeHttps)) return;
            try { Program.Shell(target.AbsoluteUri); }
            catch { BeginInvoke((Action)(() => Program.Warn("请检查系统默认浏览器。"))); }
        }
        void UseBrowser() {
            if (failed || IsDisposed || Disposing || !IsHandleCreated) return;
            failed = true;
            // Never dispose a controller from inside its own COM callback.
            BeginInvoke((Action)(() => { if (!IsDisposed) fallback(); }));
        }
        // The hidden controller must continue to receive messages and audio
        // events. Request a smaller working set without suspending its scripts.
        static void SetMemoryTarget(Control control, bool visible) {
            try {
                var core = (control as WebView2)?.CoreWebView2;
                if (core != null) core.MemoryUsageTargetLevel = visible ?
                    CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low;
            } catch (NotImplementedException) { } // Older evergreen runtimes
              catch (InvalidOperationException) { }
              catch (System.Runtime.InteropServices.COMException) { }
        }
        void UpdateVisibility() {
            if (view == null || view.IsDisposed) return;
            // Some WebView2 versions keep document.hidden false in the tray.
            // Notify the editor only. The relay and OBS keep running.
            bool shown = Visible && WindowState != FormWindowState.Minimized;
            view.Visible = shown && !roomSelected;
            ReportEditorVisibility((view as WebView2)?.CoreWebView2);
            SetMemoryTarget(view, shown && !roomSelected);
            if (roomView != null && !roomView.IsDisposed) {
                bool front = shown && roomSelected;
                roomView.Visible = front;
                SetMemoryTarget(roomView, front);
                if (!front && playingRoom) SetRoomPlayback(false);
            }
        }
        protected override void OnVisibleChanged(EventArgs e) {
            base.OnVisibleChanged(e);
            UpdateVisibility();
        }
        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            var minimized = WindowState == FormWindowState.Minimized;
            if (!minimized) lastState = WindowState;
            if (wasMinimized == minimized) return;
            wasMinimized = minimized;
            UpdateVisibility();
        }
        protected override void OnFormClosing(FormClosingEventArgs e) {
            base.OnFormClosing(e);
            if (e.CloseReason != CloseReason.UserClosing) {
                if (e.CloseReason == CloseReason.WindowsShutDown || e.CloseReason == CloseReason.TaskManagerClosing)
                    quit();
                return;
            }
            e.Cancel = true;
            if (asking) return;
            asking = true;
            try {
                using (var prompt = new ClosePrompt()) {
                    var answer = prompt.ShowDialog(this);
                    if (IsDisposed) return;
                    if (answer == DialogResult.Yes) Hide();
                    if (answer == DialogResult.No) BeginInvoke(quit);
                }
            } finally { asking = false; }
        }
    }

    internal sealed class ClosePrompt : Form {
        internal ClosePrompt() {
            Font = new Font("Microsoft YaHei UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            Text = Program.Name;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = ShowIcon = MinimizeBox = MaximizeBox = false;
            ClientSize = new Size(466, 179);
            BackColor = SystemColors.Window;
            Controls.Add(new Label {
                Text = "要把控制台最小化到托盘，还是关闭？",
                Font = new Font(Font.FontFamily, 12f, FontStyle.Bold),
                AutoSize = true, Location = new Point(18, 17)
            });
            Controls.Add(new Label {
                Text = "最小化后，直播画面和弹幕继续运行，单击托盘图标可恢复。\r\n关闭控制台会退出程序，OBS 和直播姬的本地来源将停止更新。",
                AutoSize = true, Location = new Point(19, 57)
            });
            var row = new FlowLayoutPanel {
                Dock = DockStyle.Bottom, Height = 59, FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(10, 9, 12, 0), BackColor = SystemColors.Control, WrapContents = false
            };
            var cancel = Choice("取消", 78, DialogResult.Cancel);
            var hide = Choice("最小化到托盘", 139, DialogResult.Yes);
            row.Controls.AddRange(new Control[] { cancel, Choice("关闭控制台", 114, DialogResult.No), hide });
            Controls.Add(row);
            CancelButton = cancel;
            AcceptButton = hide;
            ActiveControl = hide;
        }
        static Button Choice(string caption, int width, DialogResult result) {
            return new Button { Text = caption, Size = new Size(width, 32), DialogResult = result, UseVisualStyleBackColor = true };
        }
    }
}
