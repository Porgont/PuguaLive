using System;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace PuguaLive {
    internal sealed partial class ConsoleWindow {
        const string RoomPrefix = "pugua.room|";
        WebView2 roomView;
        ToolStrip roomBar;
        ToolStripButton editTab, liveTab, sound, refresh;
        ToolStripLabel roomState;
        bool roomSelected, roomReady, roomEnglish;
        string roomNumber, roomMode;

        bool EditorPage(string source) {
            Uri uri;
            return Uri.TryCreate(source, UriKind.Absolute, out uri) && uri.Scheme == home.Scheme &&
                uri.Authority == home.Authority && (uri.AbsolutePath == "/" || uri.AbsolutePath == "/index.html");
        }
        static string ReadString(CoreWebView2WebMessageReceivedEventArgs e) {
            try { return e.TryGetWebMessageAsString() ?? ""; }
            catch (ArgumentException) { return ""; }
        }
        async Task BindRoomControls(CoreWebView2 editor) {
            if (!File.Exists(Path.Combine(Program.AppDir, "room-bridge", "manifest.json"))) return;
            // Only the local editor can request a room. Never add this bridge
            // to the remote webview or to a nested frame.
            await editor.AddScriptToExecuteOnDocumentCreatedAsync(
                "if(window===top&&location.origin==='" + home.GetLeftPart(UriPartial.Authority) +
                "'&&(location.pathname==='/'||location.pathname==='/index.html'))" +
                "Object.defineProperty(window,'puguaRoomHost',{value:true});");
            editor.WebMessageReceived += (s,e) => {
                if (IsDisposed || Disposing || !EditorPage(e.Source) || !EditorPage(editor.Source)) return;
                var message = ReadString(e);
                if (message.Length > 150 || !message.StartsWith(RoomPrefix, StringComparison.Ordinal)) return;
                var fields = message.Substring(RoomPrefix.Length).Split('|');
                // Run outside the WebView2 callback (the command may dispose a controller).
                BeginInvoke((Action)(() => {
                    if (Disposing || IsDisposed || !EditorPage(editor.Source)) return;
                    if (fields[0] == "query") { if (roomView != null) ReportRoom(roomReady ? "on" : "opening"); return; }
                    if (fields[0] == "close") { CloseRoom("closed"); return; }
                    if (fields[0] == "show") { if (roomReady) SelectRoom(true); return; }
                    if (fields.Length == 5 && fields[0] == "open" && (fields[1] == "relay" || fields[1] == "supplement") &&
                        Regex.IsMatch(fields[2], @"\A[1-9][0-9]{0,15}\z") && Regex.IsMatch(fields[3], @"\A[a-f0-9]{48}\z"))
                        OpenRoom(fields[1], fields[2], fields[3], fields[4] == "en");
                }));
            };
        }
        void ReportRoom(string state) {
            if (IsDisposed || Disposing || view == null || view.IsDisposed) return;
            try {
                var editor = ((WebView2)view).CoreWebView2;
                if (editor != null && EditorPage(editor.Source))
                    editor.PostWebMessageAsString(RoomPrefix + state + "|" + roomMode + "|" + roomNumber);
            } catch (InvalidOperationException) { }
        }
        string Local(string zh, string en) { return roomEnglish ? en : zh; }
        ToolStripButton RoomButton(string text, Action action, bool right = false) {
            var button = new ToolStripButton(text) {
                DisplayStyle = ToolStripItemDisplayStyle.Text,
                Alignment = right ? ToolStripItemAlignment.Right : ToolStripItemAlignment.Left,
                Padding = new Padding(9, 5, 9, 5), Margin = new Padding(2, 2, 2, 2)
            };
            button.Click += (s,e) => action();
            roomBar.Items.Add(button);
            return button;
        }
        void MakeRoomBar() {
            roomBar = new ToolStrip {
                Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden, RenderMode = ToolStripRenderMode.System,
                BackColor = Color.FromArgb(232, 241, 254), ForeColor = Color.FromArgb(28, 55, 96),
                Font = new Font("Microsoft YaHei UI", 9.5f), Padding = new Padding(6, 3, 6, 3)
            };
            editTab = RoomButton(Local("控制台", "Console"), () => SelectRoom(false));
            liveTab = RoomButton(Local("直播间 ", "Room ") + roomNumber, () => SelectRoom(true));
            roomState = new ToolStripLabel(Local("正在打开…", "Opening…")) { Margin = new Padding(10, 0, 0, 0) };
            roomBar.Items.Add(roomState);
            var stop = RoomButton(roomMode == "relay" ? Local("停止转发", "Stop relay") : Local("停止补收", "Stop supplement"),
                                  () => CloseRoom("stop"), true);
            stop.ForeColor = Color.FromArgb(167, 45, 57);
            refresh = RoomButton(Local("刷新", "Refresh"), () => {
                if (roomReady) roomView.CoreWebView2.Navigate(RoomAddress);
            }, true);
            sound = RoomButton(Local("开启声音", "Unmute"), () => {
                if (!roomReady) return;
                var core = roomView.CoreWebView2;
                core.IsMuted = !core.IsMuted;
                sound.Text = core.IsMuted ? Local("开启声音", "Unmute") : Local("静音", "Mute");
            }, true);
            liveTab.Enabled = refresh.Enabled = sound.Enabled = false;
            Controls.Add(roomBar);
            roomBar.SendToBack();
            SelectRoom(false);
        }
        void SelectRoom(bool live) {
            if (roomBar == null || (live && !roomReady)) return;
            roomSelected = live;
            editTab.Checked = !live;
            liveTab.Checked = live;
            UpdateVisibility();
            if (Visible && ContainsFocus) (live ? (Control)roomView : view).Focus();
        }
        void CloseRoom(string state) {
            if (roomView == null) return;
            var old = roomView;
            roomView = null;
            roomSelected = roomReady = false;
            roomBar?.Dispose();
            roomBar = null;
            old.Dispose();
            UpdateVisibility();
            ReportRoom(state);
        }
        bool Current(WebView2 web) {
            return !IsDisposed && !Disposing && web == roomView && !web.IsDisposed;
        }
        void FailRoom(WebView2 web) {
            if (Current(web)) BeginInvoke((Action)(() => { if (Current(web)) CloseRoom("failed"); }));
        }
        string RoomAddress { get { return "https://live.bilibili.com/" + roomNumber; } }
        bool RoomUrl(string address) {
            Uri uri;
            if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.Scheme != "https" ||
                !uri.IsDefaultPort || uri.UserInfo.Length != 0) return false;
            if (uri.Host == "passport.bilibili.com") return true;
            return uri.Host == "live.bilibili.com" &&
                Regex.IsMatch(uri.AbsolutePath, @"\A/(?:(?:blanc|h5|room)/)?" + roomNumber + @"(?:/|\z)", RegexOptions.IgnoreCase);
        }
        async void OpenRoom(string mode, string number, string secret, bool english) {
            if (roomView != null && roomMode == mode && roomNumber == number) {
                SelectRoom(true);
                ReportRoom(roomReady ? "on" : "opening");
                return;
            }
            CloseRoom("closed");
            roomMode = mode;
            roomNumber = number;
            roomEnglish = english;
            var web = new WebView2 { Dock = DockStyle.Fill, Visible = false, DefaultBackgroundColor = BackColor };
            roomView = web;
            try {
                Controls.Add(web);
                MakeRoomBar();
                ReportRoom("opening");
                WatchStartup(web);
                // Keep Bilibili's sign-in and the unpacked MV3 extension in a
                // separate browser profile, away from the editor and system Edge.
                var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                           "PuguaLive", "Rooms", Program.FolderId);
                var env = await CreateEnvironment(profile, true);
                if (!Current(web)) return;
                await web.EnsureCoreWebView2Async(env);
                if (!Current(web)) return;
                var core = web.CoreWebView2;
                core.IsMuted = true;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;
                core.PermissionRequested += (s,e) => e.State = CoreWebView2PermissionState.Deny;
                core.DownloadStarting += (s,e) => e.Cancel = true;
                var extension = await core.Profile.AddBrowserExtensionAsync(Path.Combine(Program.AppDir, "room-bridge"));
                if (!Current(web)) return;
                if (!extension.IsEnabled) throw new InvalidOperationException();
                var setup = "chrome-extension://" + extension.Id + "/setup.html";
                bool sent = false;
                core.NavigationStarting += (s,e) => {
                    if (!Current(web)) { e.Cancel = true; return; }
                    if (!roomReady) { e.Cancel = e.Uri != setup; return; }
                    if (!RoomUrl(e.Uri)) {
                        e.Cancel = true;
                        roomState.Text = Local("请在控制台切换直播间", "Switch rooms in Console");
                    }
                };
                core.NewWindowRequested += (s,e) => {
                    e.Handled = true;
                    if (Current(web) && roomReady && e.IsUserInitiated && RoomUrl(e.Uri)) core.Navigate(e.Uri);
                };
                core.WebMessageReceived += (s,e) => {
                    if (!Current(web) || roomReady || e.Source != setup || core.Source != setup) return;
                    var message = ReadString(e);
                    if (message == "ready" && !sent) {
                        sent = true;
                        core.PostWebMessageAsString(number + ":" + home.Port + ":" + secret);
                        secret = null;
                    } else if (message == "bound" && sent) {
                        roomReady = true;
                        core.Settings.IsWebMessageEnabled = false;
                        liveTab.Enabled = refresh.Enabled = sound.Enabled = true;
                        roomState.Text = Local("加载中…", "Loading…");
                        SelectRoom(true);
                        ReportRoom("on");
                        core.Navigate(RoomAddress);
                    } else if (message == "failed") FailRoom(web);
                };
                core.NavigationCompleted += (s,e) => {
                    if (!Current(web)) return;
                    if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled) {
                        if (!roomReady) FailRoom(web);
                        else roomState.Text = Local("加载失败，请刷新", "Load failed. Refresh");
                    } else if (e.IsSuccess && roomReady && RoomUrl(core.Source))
                        roomState.Text = Local("请保持聊天区展开", "Keep chat open");
                };
                core.ProcessFailed += (s,e) => {
                    if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited ||
                        e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) FailRoom(web);
                };
                core.Navigate(setup);
            } catch { if (Current(web)) CloseRoom("failed"); }
        }
        async void WatchStartup(WebView2 web) {
            await Task.Delay(20000);
            if (Current(web) && !roomReady) CloseRoom("failed");
        }
    }
}
