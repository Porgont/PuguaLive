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
        string roomNumber, roomAlias;
        bool playingRoom;
        int roomFailures, roomNavigation;
        Form signIn;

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
                    if (fields.Length == 2 && fields[0] == "login") { ShowSignIn(fields[1] == "en"); return; }
                    if (fields[0] == "close") { CloseRoom("closed"); return; }
                    if (fields[0] == "show") { if (roomReady) SelectRoom(true); return; }
                    if (fields.Length == 6 && fields[0] == "open" && fields[1] == "supplement" &&
                        Regex.IsMatch(fields[2], @"\A[1-9][0-9]{0,15}\z") && Regex.IsMatch(fields[3], @"\A[a-f0-9]{48}\z") &&
                        (fields[5] == "" || Regex.IsMatch(fields[5], @"\A[1-9][0-9]{0,15}\z")))
                        OpenRoom(fields[2], fields[3], fields[4] == "en", fields[5]);
                }));
            };
        }
        void ReportRoom(string state) {
            if (IsDisposed || Disposing || view == null || view.IsDisposed) return;
            try {
                var editor = ((WebView2)view).CoreWebView2;
                if (editor != null && EditorPage(editor.Source))
                    editor.PostWebMessageAsString(RoomPrefix + state + "|supplement|" + roomNumber);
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
            var stop = RoomButton(Local("停止补收", "Stop supplement"),
                                  () => CloseRoom("stop"), true);
            stop.ForeColor = Color.FromArgb(167, 45, 57);
            refresh = RoomButton(Local("刷新", "Refresh"), () => {
                if (roomReady) roomView.CoreWebView2.Navigate(RoomAddress);
            }, true);
            sound = RoomButton(Local("播放直播", "Play stream"), () => SetRoomPlayback(!playingRoom), true);
            sound.ToolTipText = Local("默认只收弹幕。播放会刷新直播间，返回控制台时停止播放。",
                                      "Chat only by default. Playback reloads the room and stops on return.");
            liveTab.Enabled = refresh.Enabled = sound.Enabled = false;
            Controls.Add(roomBar);
            roomBar.SendToBack();
            SelectRoom(false);
        }
        void SelectRoom(bool live) {
            if (roomBar == null || (live && !roomReady)) return;
            roomSelected = live;
            roomBar.Visible = live;
            editTab.Checked = !live;
            liveTab.Checked = live;
            UpdateVisibility();
            if (Visible && ContainsFocus) (live ? (Control)roomView : view).Focus();
        }
        void CloseRoom(string state) {
            if (roomView == null) return;
            var old = roomView;
            roomView = null;
            roomNavigation++;roomFailures = 0;
            roomSelected = roomReady = playingRoom = false;
            roomBar?.Dispose();
            roomBar = null;
            old.Dispose();
            UpdateVisibility();
            ReportRoom(state);
        }
        bool Current(WebView2 web) {
            return !IsDisposed && !Disposing && web == roomView && !web.IsDisposed;
        }
        // Only retry a failed network navigation in the selected room. A
        // manual refresh, room switch or disconnect invalidates the pending job.
        async void RetryRoom(WebView2 web) {
            if (!Current(web) || !roomReady) return;
            int ticket = ++roomNavigation;
            int seconds = Math.Min(60, 4 << Math.Min(4, roomFailures++));
            ReportRoom("retry-" + seconds);
            for (int left = seconds; left > 0; --left) {
                if (ticket != roomNavigation || !Current(web) || !roomReady) return;
                if (roomSelected) roomState.Text = Local(left + " 秒后重连", "Reconnecting in " + left + "s");
                await Task.Delay(1000);
            }
            if (ticket != roomNavigation || !Current(web) || !roomReady) return;
            try { web.CoreWebView2.Navigate(RoomAddress); }
            catch (InvalidOperationException) { FailRoom(web); }
            catch (System.Runtime.InteropServices.COMException) { FailRoom(web); }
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
            var match = Regex.Match(uri.AbsolutePath, @"\A/(?:(?:blanc|h5|room)/)?([1-9][0-9]{0,15})(?:/|\z)", RegexOptions.IgnoreCase);
            return uri.Host == "live.bilibili.com" && match.Success &&
                (match.Groups[1].Value == roomNumber || match.Groups[1].Value == roomAlias);
        }
        Task EnsureRoomView(WebView2 web) {
            // One runtime for the console, sign-in and room. Cookies, storage
            // and the extension belong only to the dedicated Bilibili profile.
            var environment = ((WebView2)view).CoreWebView2.Environment;
            var options = environment.CreateCoreWebView2ControllerOptions();
            options.ProfileName = "PuguaLiveRoom";
            return web.EnsureCoreWebView2Async(environment, options);
        }
        void SetRoomPlayback(bool play) {
            if (!roomReady || roomView == null || playingRoom == play) return;
            try {
                var core = roomView.CoreWebView2;
                playingRoom = play;
                core.IsMuted = !play;
                sound.Text = play ? Local("停止播放", "Stop stream") : Local("播放直播", "Play stream");
                // Reload only on an explicit playback session. This also drops
                // already-open FLV streams and releases the player's buffers.
                core.Navigate(RoomAddress);
            } catch (InvalidOperationException) { FailRoom(roomView); }
        }
        void ConfigureChatOnly(WebView2 web) {
            var core = web.CoreWebView2;
            core.IsMuted = true;
            // Native request filters avoid marshalling every script, avatar or
            // API request to the UI thread. WebSocket chat stays connected.
            const CoreWebView2WebResourceRequestSourceKinds sources = CoreWebView2WebResourceRequestSourceKinds.All;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Media, sources);
            foreach (var format in new[] { "flv", "m3u8", "m4s", "mp4", "mpd", "ts" })
                core.AddWebResourceRequestedFilter("https://*/*." + format + "*", CoreWebView2WebResourceContext.All, sources);
            core.WebResourceRequested += (s,e) => {
                if (playingRoom || !Current(web)) return;
                if (e.ResourceContext != CoreWebView2WebResourceContext.Media) {
                    Uri uri;
                    if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out uri) ||
                        !Regex.IsMatch(uri.AbsolutePath, @"\.(flv|m3u8|m4s|mp4|mpd|ts)$", RegexOptions.IgnoreCase)) return;
                }
                e.Response = core.Environment.CreateWebResourceResponse(null, 204, "No Content", "Cache-Control: no-store");
            };
            SetMemoryTarget(web, false);
        }
        // Sign in on Bilibili's own site. The room and this window share a
        // WebView2 profile, never a token, cookie or script with the editor.
        async void ShowSignIn(bool english) {
            if (signIn != null && !signIn.IsDisposed) {
                if (signIn.WindowState == FormWindowState.Minimized) signIn.WindowState = FormWindowState.Normal;
                signIn.Activate();
                return;
            }
            var area = Screen.FromControl(this).WorkingArea;
            var window = signIn = new Form {
                Text = english ? "Sign in to Bilibili · passport.bilibili.com" : "登录 B 站 · passport.bilibili.com",
                Icon = Icon, StartPosition = FormStartPosition.CenterParent,
                Size = new Size(Math.Min(1100, area.Width), Math.Min(750, area.Height)),
                MinimizeBox = false, ShowInTaskbar = false
            };
            var browser = new WebView2 { Dock = DockStyle.Fill };
            var done = new Button { Dock = DockStyle.Bottom, Height = 44,
                Text = english ? "Return to console and refresh room" : "返回控制台并刷新直播间" };
            var refreshRoom = false;
            Action complete = () => {
                if (signIn != window || window.IsDisposed) return;
                refreshRoom = true;
                window.Close();
            };
            done.Click += (s,e) => complete();
            window.Controls.Add(browser);
            window.Controls.Add(done);
            window.FormClosed += (s,e) => {
                if (signIn == window) signIn = null;
                if (refreshRoom && roomReady && roomView != null && Current(roomView)) {
                    try { roomView.CoreWebView2.Navigate(RoomAddress); }
                    catch (InvalidOperationException) { FailRoom(roomView); }
                }
            };
            try {
                window.Show(this);
                await EnsureRoomView(browser);
                if (signIn != window || window.IsDisposed) return;
                var core = browser.CoreWebView2;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.IsWebMessageEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.PermissionRequested += (s,e) => e.State = CoreWebView2PermissionState.Deny;
                core.DownloadStarting += (s,e) => e.Cancel = true;
                core.NewWindowRequested += (s,e) => e.Handled = true;
                core.NavigationStarting += (s,e) => {
                    Uri target;
                    if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out target) || target.Scheme != "https" ||
                        !target.IsDefaultPort || target.UserInfo.Length != 0) { e.Cancel = true; return; }
                    if (target.Host == "passport.bilibili.com") return;
                    e.Cancel = true;
                    if (target.Host == "www.bilibili.com" && target.AbsolutePath == "/" && !window.IsDisposed)
                        window.BeginInvoke(complete);
                };
                core.NavigationCompleted += (s,e) => {
                    if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled && !window.IsDisposed)
                        done.Text = english ? "Could not load sign-in · Return to console" : "登录页加载失败，点此返回控制台";
                };
                core.Navigate("https://passport.bilibili.com/login?gourl=https%3A%2F%2Fwww.bilibili.com%2F");
            } catch {
                if (signIn != window || window.IsDisposed) return;
                window.Close();
                ReportRoom("loginFailed");
            }
        }
        async void OpenRoom(string number, string secret, bool english, string alias) {
            if (roomView != null && roomNumber == number && roomAlias == alias) {
                ReportRoom(roomReady ? "on" : "opening");
                return;
            }
            CloseRoom("closed");
            roomNumber = number;
            roomAlias = alias;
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
                await EnsureRoomView(web);
                if (!Current(web)) return;
                var core = web.CoreWebView2;
                ConfigureChatOnly(web);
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
                    if (RoomUrl(e.Uri)) { roomNavigation++; return; }
                    e.Cancel = true;
                    roomState.Text = Local("请在控制台切换直播间", "Switch rooms in Console");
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
                        core.PostWebMessageAsString(number + ":" + home.Port + ":" + secret + ":" + alias);
                        secret = null;
                    } else if (message == "bound" && sent) {
                        roomReady = true;
                        core.Settings.IsWebMessageEnabled = false;
                        liveTab.Enabled = refresh.Enabled = sound.Enabled = true;
                        roomState.Text = Local("加载中…", "Loading…");
                        // Leave focus in the editor until the user asks to see the room.
                        ReportRoom("on");
                        core.Navigate(RoomAddress);
                    } else if (message == "failed") FailRoom(web);
                };
                core.NavigationCompleted += (s,e) => {
                    if (!Current(web)) return;
                    if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled) {
                        switch (e.WebErrorStatus) {
                            case CoreWebView2WebErrorStatus.CannotConnect:
                            case CoreWebView2WebErrorStatus.ConnectionAborted:
                            case CoreWebView2WebErrorStatus.ConnectionReset:
                            case CoreWebView2WebErrorStatus.Disconnected:
                            case CoreWebView2WebErrorStatus.HostNameNotResolved:
                            case CoreWebView2WebErrorStatus.Timeout:
                            case CoreWebView2WebErrorStatus.ServerUnreachable:
                                if (roomReady) { RetryRoom(web); return; }
                                break;
                        }
                        FailRoom(web);
                    } else if (e.IsSuccess && roomReady && RoomUrl(core.Source)) {
                        roomFailures = 0; ReportRoom("on");
                        roomState.Text = Local("请保持聊天区展开", "Keep chat open");
                    }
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
