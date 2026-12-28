using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32.SafeHandles;

namespace PuguaLive {
    internal sealed partial class ConsoleWindow {
        // Query only this tray, its server and its WebView2 environment. Private
        // commit avoids counting shared Chromium pages again for every process.
        [StructLayout(LayoutKind.Sequential)]
        struct MemoryCounters {
            internal uint Size, Faults;
            internal UIntPtr PeakWorkingSet, WorkingSet, PeakPaged, Paged, PeakNonPaged, NonPaged,
                             PageFile, PeakPageFile, PrivateUsage;
        }
        [DllImport("kernel32.dll")]
        static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int id);
        [DllImport("kernel32.dll")]
        static extern bool GetProcessTimes(SafeProcessHandle process, out long start, out long exit,
                                           out long kernel, out long user);
        [DllImport("kernel32.dll")]
        static extern bool K32GetProcessMemoryInfo(SafeProcessHandle process, out MemoryCounters counters, uint size);

        bool EditorVisible => Visible && !roomSelected && WindowState != System.Windows.Forms.FormWindowState.Minimized;
        void ReportEditorVisibility(CoreWebView2 editor) {
            try {
                if (editor != null && EditorPage(editor.Source))
                    editor.PostWebMessageAsJson(EditorVisible ? "{\"kind\":\"pugua.visibility\",\"visible\":true}" :
                                                        "{\"kind\":\"pugua.visibility\",\"visible\":false}");
            } catch (InvalidOperationException) { }
              catch (COMException) { }
        }

        void BindResourceMeter(CoreWebView2 editor, int serverId) {
            int trayId;
            using (var tray = Process.GetCurrentProcess()) trayId = tray.Id;
            var clock = Stopwatch.StartNew();
            long last = -1000, lastWallTime = 0;
            var previous = new Dictionary<int, long>();
            editor.WebMessageReceived += (s, e) => {
                if (IsDisposed || Disposing || !EditorPage(e.Source) || !EditorPage(editor.Source) ||
                    ReadString(e) != "pugua.resources") return;
                if (!EditorVisible) { ReportEditorVisibility(editor); return; }
                long now = clock.ElapsedMilliseconds, elapsed = now - last;
                if (elapsed < 1000) return;
                try {
                    var ids = new HashSet<int> { trayId, serverId };
                    long wallTime = DateTime.UtcNow.ToFileTimeUtc();
                    foreach (var process in editor.Environment.GetProcessInfos()) ids.Add(process.ProcessId);
                    var current = new Dictionary<int, long>();
                    long ticks = 0;
                    ulong bytes = 0;
                    foreach (int id in ids) {
                        using (var process = OpenProcess(0x1000, false, id)) { // PROCESS_QUERY_LIMITED_INFORMATION
                            // A renderer can have exited since GetProcessInfos.
                            if (process.IsInvalid ||
                                !GetProcessTimes(process, out long started, out _, out long kernel, out long user) ||
                                !K32GetProcessMemoryInfo(process, out MemoryCounters mem, (uint)Marshal.SizeOf<MemoryCounters>())) continue;
                            bytes += mem.PrivateUsage.ToUInt64();
                            current[id] = kernel + user;
                            if (started >= lastWallTime) ticks += current[id]; // New renderer or a reused PID
                            else if (previous.TryGetValue(id, out long before)) ticks += Math.Max(0, current[id] - before);
                        }
                    }
                    if (!current.ContainsKey(trayId) || !current.ContainsKey(serverId) || current.Count < 3) return;
                    string cpu = previous.Count == 0 || elapsed > 10000 ? "null" :
                        Math.Min(100, 100d * ticks / TimeSpan.TicksPerMillisecond / elapsed / Environment.ProcessorCount)
                            .ToString("0.00", CultureInfo.InvariantCulture);
                    last = now;
                    lastWallTime = wallTime;
                    previous = current;
                    editor.PostWebMessageAsJson("{\"kind\":\"pugua.resources\",\"cpu\":" + cpu + ",\"bytes\":" + bytes + "}");
                } catch (NotImplementedException) { } // Older runtimes show service statistics only.
                  catch (InvalidOperationException) { }
                  catch (COMException) { }
            };
        }
    }
}
