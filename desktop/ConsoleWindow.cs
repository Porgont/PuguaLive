using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace PuguaLive {
    // The tray owns the Node service. There is only one editor per instance,
    // including while it is hidden, so restoring it keeps the undo stack.
    internal sealed class ConsoleWindow : Form {
        readonly Uri home;
        readonly Action quit, fallback;
        readonly Label status;
        Control view;
        bool asking, failed;
        FormWindowState lastState = FormWindowState.Normal;

        internal ConsoleWindow(string address, Icon logo, Version version, Action quit, Action fallback) {
            home = new Uri(address);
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
            view?.Focus();
        }
        protected override async void OnShown(EventArgs e) {
            base.OnShown(e);
            // Allow the native window and the tray to respond while the
            // evergreen runtime loads. A silent tray launch never gets here.
            try { await LoadEditor(); }
            catch { UseBrowser(); }
        }
        async Task LoadEditor() {
            CoreWebView2Environment.SetLoaderDllFolderPath(Program.Runtime);
            var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                       "PuguaLive", "WebView2", Program.FolderId);
            var environment = await CoreWebView2Environment.CreateAsync(null, profile);
            if (IsDisposed || Disposing) return;
            var web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
            view = web;
            Controls.Add(web);
            await web.EnsureCoreWebView2Async(environment);
            if (IsDisposed || Disposing) return;
            var core = web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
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
        void UpdateVisibility() {
            if (view == null || view.IsDisposed) return;
            // WebView2 propagates this to document.hidden. The editor already
            // pauses the preview and progress timers without suspending OBS.
            view.Visible = Visible && WindowState != FormWindowState.Minimized;
        }
        protected override void OnVisibleChanged(EventArgs e) {
            base.OnVisibleChanged(e);
            UpdateVisibility();
        }
        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            if (WindowState != FormWindowState.Minimized) lastState = WindowState;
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
