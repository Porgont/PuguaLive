using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using Microsoft.VisualBasic.FileIO;

namespace PuguaLive {
    // Called only after the confirmed tray action and server shutdown, while
    // the per-installation mutex is still held. Never use a WebView override
    // or the path of an external browser as a reset target.
    internal static class LocalReset {
        static void CheckTree(DirectoryInfo dir) {
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("发现文件夹链接，已停止清除。\n" + dir.FullName);
            foreach (var entry in dir.EnumerateFileSystemInfos()) {
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("发现文件链接，已停止清除。\n" + entry.FullName);
                var nested = entry as DirectoryInfo;
                if (nested != null) CheckTree(nested);
            }
        }

        static void ResetFolder(string parent, string name) {
            var root = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var path = Path.GetFullPath(Path.Combine(root, name));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(path) != name)
                throw new IOException("数据路径异常。");
            if (!Directory.Exists(path)) return;
            if ((File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("数据目录位于文件夹链接下。");
            // WebView2 may keep its profile open briefly after the last form
            // closes. Rename the whole folder before asking Windows to recycle it.
            var retired = path + ".reset-" + Guid.NewGuid().ToString("N");
            for (int i = 0; ; ++i) {
                try {
                    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidOperationException("无法清除链接文件夹。");
                    Directory.Move(path, retired);
                    break;
                } catch (IOException) when (i < 15) { Thread.Sleep(150); }
                  catch (UnauthorizedAccessException) when (i < 15) { Thread.Sleep(150); }
            }
            try {
                CheckTree(new DirectoryInfo(retired));
                FileSystem.DeleteDirectory(retired, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
            } catch {
                if (Directory.Exists(retired) && !Directory.Exists(path)) Directory.Move(retired, path);
                throw;
            }
        }

        internal static int Run() {
            var failures = new List<string>();
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!String.IsNullOrEmpty(local)) {
                var profiles = Path.Combine(local, "PuguaLive");
                if (Directory.Exists(profiles)) {
                    foreach (var folder in new[] { "Rooms", "WebView2" }) {
                        try {
                            if ((File.GetAttributes(profiles) & FileAttributes.ReparsePoint) != 0)
                                throw new IOException("配置目录位于文件夹链接下。");
                            ResetFolder(Path.Combine(profiles, folder), Program.FolderId);
                        } catch (Exception ex) { failures.Add(folder + " · " + ex.Message); }
                    }
                }
            } else failures.Add("无法定位本地浏览器配置。");
            try { ResetFolder(Program.Root, "data"); }
            catch (Exception ex) { failures.Add("data · " + ex.Message); }
            if (failures.Count != 0) {
                Program.Warn("工具已退出，部分数据未能清除。请检查文件占用和目录权限。\n\n" + string.Join("\n", failures));
                return 1;
            }
            Program.Warn("已清除这份直播工具的数据。下次打开时会重新初始化。");
            return 0;
        }
    }
}
