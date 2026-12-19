using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("原神瘦身")]
[assembly: System.Reflection.AssemblyDescription("清理原神 PC 客户端冗余文件（非官方工具）")]
[assembly: System.Reflection.AssemblyProduct("原神瘦身")]
[assembly: System.Reflection.AssemblyFileVersion("2.1.0.0")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace GenshinSlim
{
    // ============================================================== 主题
    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(23, 26, 34);
        public static readonly Color Card = Color.FromArgb(32, 36, 47);
        public static readonly Color CardBorder = Color.FromArgb(50, 56, 70);
        public static readonly Color RowHover = Color.FromArgb(41, 46, 60);
        public static readonly Color TextPri = Color.FromArgb(240, 236, 227);
        public static readonly Color TextSec = Color.FromArgb(140, 147, 162);
        public static readonly Color TextDim = Color.FromArgb(103, 110, 124);
        public static readonly Color Accent = Color.FromArgb(216, 191, 141);
        public static readonly Color AccentHover = Color.FromArgb(233, 211, 168);
        public static readonly Color OnAccent = Color.FromArgb(23, 26, 34);
        public static readonly Color Ring = Color.FromArgb(90, 97, 114);
        public static readonly Color Danger = Color.FromArgb(226, 138, 126);

        public static readonly Font FTitle = new Font("Microsoft YaHei UI", 17f, FontStyle.Bold);
        public static readonly Font FSub = new Font("Microsoft YaHei UI", 8.5f);
        public static readonly Font FHeader = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
        public static readonly Font FRowTitle = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
        public static readonly Font FRowDesc = new Font("Microsoft YaHei UI", 8.25f);
        public static readonly Font FSize = new Font("Microsoft YaHei UI", 9.75f, FontStyle.Bold);
        public static readonly Font FBody = new Font("Microsoft YaHei UI", 9f);
        public static readonly Font FSmall = new Font("Microsoft YaHei UI", 8.25f);
        public static readonly Font FBtn = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
        public static readonly Font FPath = new Font("Microsoft YaHei UI", 9.5f);
        public static readonly Font FBig = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);

        public static string Size(long bytes)
        {
            if (bytes >= 1073741824L) return string.Format("{0:N2} GB", bytes / 1073741824.0);
            if (bytes >= 1048576L) return string.Format("{0:N1} MB", bytes / 1048576.0);
            if (bytes >= 1024L) return string.Format("{0:N0} KB", bytes / 1024.0);
            return bytes + " B";
        }
    }

    static class Gfx
    {
        public static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            if (radius <= 0 || r.Width <= 2 || r.Height <= 2) { p.AddRectangle(r); return p; }
            int d = radius * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // ============================================================== 数据模型
    class Item
    {
        public string Key;
        public string Title;
        public string Desc;
        public long Bytes;
        public int Count;
        public bool DefaultChecked;
        public List<string> Targets = new List<string>();
    }

    class ScanResult
    {
        public string Root;
        public string DataDir;
        public string ClientName = "";
        public string SafetyNote = "";
        public List<Item> Items = new List<Item>();
        public List<string> BoyFiles = new List<string>();
        public List<string> GirlFiles = new List<string>();
        public long BoyBytes;
        public long GirlBytes;
        public List<string> CommonFiles = new List<string>();
        public long CommonBytes;
        public int PlaceholderCount;
        public long PlaceholderBytes;
    }

    // ============================================================== 程序数据目录
    static class AppEnv
    {
        // 优先 exe 同目录（绿色版），写不进去（装在 Program Files）就退到 LocalAppData
        public static string DataDir()
        {
            try
            {
                string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
                string t = Path.Combine(exeDir, ".wt");
                File.WriteAllBytes(t, new byte[0]);
                File.Delete(t);
                return exeDir;
            }
            catch { }
            string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "原神瘦身");
            try { Directory.CreateDirectory(p); } catch { }
            return p;
        }
    }

    // ============================================================== 防重下占位
    // 为被删掉的过场动画(.usm) / 语音包(.pck) 建 NTFS 稀疏占位文件：
    // 名字、逻辑大小都和资源清单一致，实际占 0 字节，让游戏启动/更新校验时认为文件还在。
    static class Placeholders
    {
        public const int FSCTL_SET_SPARSE = 0x000900C4;
        const uint GENERIC_WRITE = 0x40000000;
        const uint CREATE_ALWAYS = 2;
        const uint FILE_ATTRIBUTE_NORMAL = 0x80;
        const uint FILE_BEGIN = 0;
        static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFileW(string lpFileName, uint dwDesiredAccess, uint dwShareMode,
            IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(IntPtr hDevice, uint dwIoControlCode, IntPtr lpInBuffer, uint nInBufferSize,
            IntPtr lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFilePointerEx(IntPtr hFile, long liDistanceToMove, out long lpNewFilePointer, uint dwMoveMethod);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetEndOfFile(IntPtr hFile);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr hObject);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern uint GetCompressedFileSizeW(string lpFileName, out uint lpFileSizeHigh);

        public class MakeResult
        {
            public int Created;
            public int Failed;
            public int Skipped;
            public long LogicalBytes;
        }
        public class RemoveResult
        {
            public int Removed;
            public int Skipped;
            public int Failed;
        }

        public static bool IsSparse(string path)
        {
            try { return (File.GetAttributes(path) & (FileAttributes)0x200) != 0; }
            catch { return false; }
        }

        // 真实占盘大小：稀疏文件用 GetCompressedFileSize 取实际分配，普通文件就是文件大小
        public static long RealSize(string path)
        {
            try
            {
                if ((File.GetAttributes(path) & (FileAttributes)0x200) != 0)
                {
                    uint hi;
                    uint lo = GetCompressedFileSizeW(path, out hi);
                    if (lo != 0xFFFFFFFF || Marshal.GetLastWin32Error() == 0)
                        return ((long)hi << 32) | lo;
                }
                return new FileInfo(path).Length;
            }
            catch { }
            try { return new FileInfo(path).Length; } catch { return 0; }
        }

        public static void MakeSparse(string path, long size)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            IntPtr h = CreateFileW(path, GENERIC_WRITE, 0, IntPtr.Zero, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);
            if (h == INVALID_HANDLE_VALUE || h == IntPtr.Zero)
                throw new IOException("CreateFileW failed: " + Marshal.GetLastWin32Error());
            try
            {
                uint ret;
                if (!DeviceIoControl(h, FSCTL_SET_SPARSE, IntPtr.Zero, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero))
                    throw new IOException("FSCTL_SET_SPARSE failed: " + Marshal.GetLastWin32Error());
                long np;
                if (!SetFilePointerEx(h, size, out np, FILE_BEGIN))
                    throw new IOException("SetFilePointerEx failed: " + Marshal.GetLastWin32Error());
                if (!SetEndOfFile(h))
                    throw new IOException("SetEndOfFile failed: " + Marshal.GetLastWin32Error());
            }
            finally { CloseHandle(h); }
        }

        static string TargetPath(string assetRoot, string remoteName)
        {
            if (string.IsNullOrEmpty(remoteName)) return null;
            string rn = remoteName.Replace('\\', '/');
            if (rn.IndexOf("..", StringComparison.Ordinal) >= 0) return null;
            string ext = Path.GetExtension(rn).ToLowerInvariant();
            if (ext == ".usm" && rn.StartsWith("StandaloneWindows64/", StringComparison.OrdinalIgnoreCase))
                return Path.Combine(assetRoot, "VideoAssets", rn.Replace('/', '\\'));
            if (ext == ".pck")
                return Path.Combine(assetRoot, "AudioAssets", rn.Replace('/', '\\'));
            return null;
        }

        static void AddManifestMap(Dictionary<string, long> map, string assetRoot, string manifest)
        {
            if (map == null || string.IsNullOrEmpty(assetRoot) || string.IsNullOrEmpty(manifest)) return;
            if (!File.Exists(manifest)) return;
            Regex reName = new Regex("\"remoteName\"\\s*:\\s*\"([^\"]+)\"");
            Regex reSize = new Regex("\"fileSize\"\\s*:\\s*(\\d+)");
            try
            {
                using (FileStream fs = new FileStream(manifest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        Match mn = reName.Match(line);
                        if (!mn.Success) continue;
                        Match ms = reSize.Match(line);
                        if (!ms.Success) continue;
                        long size;
                        if (!long.TryParse(ms.Groups[1].Value, out size)) continue;
                        string p = TargetPath(assetRoot, mn.Groups[1].Value);
                        if (p != null) map[p] = size;
                    }
                }
            }
            catch { }
        }

        // 读两份清单：res_versions_streaming → StreamingAssets；res_versions_persist → Persistent
        // 只收能映射到 .usm / .pck 的条目 → (本地完整路径, 清单大小)
        public static Dictionary<string, long> LoadManifestMap(string dataDir)
        {
            Dictionary<string, long> map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(dataDir)) return map;
            string sa = Path.Combine(dataDir, "StreamingAssets");
            string per = Path.Combine(dataDir, "Persistent");
            AddManifestMap(map, sa, Path.Combine(sa, "res_versions_streaming"));
            AddManifestMap(map, per, Path.Combine(per, "res_versions_persist"));
            return map;
        }

        static string RecordPath()
        {
            return Path.Combine(AppEnv.DataDir(), "占位记录.json");
        }

        public static Dictionary<string, long> LoadRecord()
        {
            Dictionary<string, long> rec = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string f = RecordPath();
                if (!File.Exists(f)) return rec;
                string txt = File.ReadAllText(f, Encoding.UTF8);
                foreach (Match m in Regex.Matches(txt, "\"((?:\\\\.|[^\"\\\\])*)\"\\s*:\\s*(\\d+)"))
                {
                    long sz;
                    if (!long.TryParse(m.Groups[2].Value, out sz)) continue;
                    try { rec[Regex.Unescape(m.Groups[1].Value)] = sz; } catch { }
                }
            }
            catch { }
            return rec;
        }

        public static void SaveRecord(Dictionary<string, long> rec)
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("{\n");
                int i = 0;
                foreach (KeyValuePair<string, long> kv in rec)
                {
                    sb.Append("  \"").Append(kv.Key.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append("\": ").Append(kv.Value);
                    if (++i < rec.Count) sb.Append(",");
                    sb.Append("\n");
                }
                sb.Append("}\n");
                File.WriteAllText(RecordPath(), sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        // 清理后调用：只为「确实已被删除 + 在清单里」的文件建占位
        public static MakeResult CreateForDeleted(string dataDir, List<string> deletedFiles)
        {
            MakeResult r = new MakeResult();
            if (string.IsNullOrEmpty(dataDir) || deletedFiles == null || deletedFiles.Count == 0) return r;
            Dictionary<string, long> map = LoadManifestMap(dataDir);
            if (map.Count == 0) return r;
            Dictionary<string, long> rec = LoadRecord();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in deletedFiles)
            {
                string full;
                try { full = Path.GetFullPath(f); } catch { continue; }
                if (!seen.Add(full)) continue;
                long size;
                if (!map.TryGetValue(full, out size)) { r.Skipped++; continue; }
                if (File.Exists(full)) continue;
                try
                {
                    MakeSparse(full, size);
                    rec[full] = size;
                    r.Created++;
                    r.LogicalBytes += size;
                }
                catch { r.Failed++; }
            }
            if (r.Created > 0) SaveRecord(rec);
            return r;
        }

        // 当前生效的占位数：存在 + 稀疏 + 大小和清单/记录一致
        public static int Scan(string dataDir, out long logicalBytes)
        {
            logicalBytes = 0;
            HashSet<string> hit = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, long> map = LoadManifestMap(dataDir);
            Dictionary<string, long> rec = LoadRecord();
            foreach (KeyValuePair<string, long> kv in map)
            {
                if (hit.Contains(kv.Key) || !File.Exists(kv.Key) || !IsSparse(kv.Key)) continue;
                long len;
                try { len = new FileInfo(kv.Key).Length; } catch { continue; }
                if (len != kv.Value) continue;
                hit.Add(kv.Key); logicalBytes += len;
            }
            foreach (KeyValuePair<string, long> kv in rec)
            {
                if (hit.Contains(kv.Key) || !File.Exists(kv.Key) || !IsSparse(kv.Key)) continue;
                long len;
                try { len = new FileInfo(kv.Key).Length; } catch { continue; }
                if (len != kv.Value) continue;
                hit.Add(kv.Key); logicalBytes += len;
            }
            return hit.Count;
        }

        // 清除占位（回滚）：只删「仍是稀疏且大小匹配」的空壳，绝不动真实文件
        public static RemoveResult RemoveAll(string dataDir)
        {
            RemoveResult r = new RemoveResult();
            Dictionary<string, long> map = LoadManifestMap(dataDir);
            Dictionary<string, long> rec = LoadRecord();
            HashSet<string> handled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, long> kv in rec)
            {
                string p = kv.Key;
                handled.Add(p);
                if (!File.Exists(p)) continue;
                if (!IsSparse(p)) { r.Skipped++; continue; }
                long len = 0;
                try { len = new FileInfo(p).Length; } catch { }
                if (len != kv.Value) { r.Skipped++; continue; }
                try { File.SetAttributes(p, FileAttributes.Normal); File.Delete(p); r.Removed++; }
                catch { r.Failed++; }
            }
            foreach (KeyValuePair<string, long> kv in map)
            {
                string p = kv.Key;
                if (handled.Contains(p)) continue;
                if (!File.Exists(p) || !IsSparse(p)) continue;
                long len = 0;
                try { len = new FileInfo(p).Length; } catch { continue; }
                if (len != kv.Value) continue;
                try { File.SetAttributes(p, FileAttributes.Normal); File.Delete(p); r.Removed++; handled.Add(p); }
                catch { r.Failed++; handled.Add(p); }
            }
            Dictionary<string, long> keep = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, long> kv in rec)
                if (File.Exists(kv.Key)) keep[kv.Key] = kv.Value;
            if (rec.Count > 0) SaveRecord(keep);
            return r;
        }
    }

    static class Logger
    {
        static string _path;
        public static void Init(string dir)
        {
            try { _path = System.IO.Path.Combine(dir, "清理日志_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt"); }
            catch { _path = null; }
        }
        public static string Path { get { return _path; } }
        public static void Write(string text)
        {
            if (_path == null) return;
            try
            {
                string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + text + "\r\n";
                File.AppendAllText(_path, line, new UTF8Encoding(false));
            }
            catch { }
        }
    }

    // ============================================================== 扫描 / 定位
    static class Scanner
    {
        // 游戏根目录的识别不依赖具体 exe 名：认「*_Data\StreamingAssets\AssetBundles\blocks」这个签名
        public static string FindDataDir(string root)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return null;
            string[] names = new string[] { "YuanShen_Data", "GenshinImpact_Data", "Genshin_Impact_Data" };
            foreach (string n in names)
            {
                string p = Path.Combine(root, n);
                if (Directory.Exists(Path.Combine(p, @"StreamingAssets\AssetBundles\blocks"))) return p;
            }
            try
            {
                foreach (string d in Directory.GetDirectories(root, "*_Data"))
                {
                    if (Directory.Exists(Path.Combine(d, @"StreamingAssets\AssetBundles\blocks"))) return d;
                }
            }
            catch { }
            return null;
        }

        // 剧情视频可能落在两个位置：基础安装层 StreamingAssets + 补下载/修复层 Persistent
        public static string[] VideoDirs(string dataDir)
        {
            if (string.IsNullOrEmpty(dataDir)) return new string[0];
            return new string[] {
                Path.Combine(dataDir, @"StreamingAssets\VideoAssets\StandaloneWindows64"),
                Path.Combine(dataDir, @"Persistent\VideoAssets\StandaloneWindows64")
            };
        }

        public static string ClientName(string root, string dataDir)
        {
            try
            {
                if (File.Exists(Path.Combine(root, "GenshinImpact.exe"))) return "国际服";
                if (dataDir != null && Path.GetFileName(dataDir).StartsWith("Genshin", StringComparison.OrdinalIgnoreCase)) return "国际服";
                if (File.Exists(Path.Combine(root, "YuanShen.exe"))) return "国服";
            }
            catch { }
            return "未知客户端";
        }

        public static bool IsGameRoot(string p)
        {
            if (string.IsNullOrEmpty(p)) return false;
            try
            {
                if (FindDataDir(p) == null) return false;
                return File.Exists(Path.Combine(p, "YuanShen.exe"))
                    || File.Exists(Path.Combine(p, "GenshinImpact.exe"))
                    || File.Exists(Path.Combine(p, "Genshin Impact.exe"));
            }
            catch { return false; }
        }

        // 用户手选目录时容错：选成启动器根目录 / games 也能自动往下找到游戏本体
        public static string ResolveRoot(string p)
        {
            if (IsGameRoot(p)) return p;
            try
            {
                foreach (string sub in Directory.GetDirectories(p))
                {
                    if (IsGameRoot(sub)) return sub;
                    try
                    {
                        foreach (string sub2 in Directory.GetDirectories(sub))
                        {
                            if (IsGameRoot(sub2)) return sub2;
                            try
                            {
                                foreach (string sub3 in Directory.GetDirectories(sub2))
                                    if (IsGameRoot(sub3)) return sub3;
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        static void Add(List<string> list, string p)
        {
            if (!string.IsNullOrEmpty(p) && !list.Contains(p)) list.Add(p);
        }

        public static string FindGameRoot()
        {
            List<string> cands = new List<string>();

            try
            {
                RegistryKey[] roots = new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser };
                string[] subs = new string[] {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                    @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" };
                foreach (RegistryKey rk in roots)
                {
                    foreach (string sub in subs)
                    {
                        using (RegistryKey k = rk.OpenSubKey(sub))
                        {
                            if (k == null) continue;
                            foreach (string name in k.GetSubKeyNames())
                            {
                                using (RegistryKey sk = k.OpenSubKey(name))
                                {
                                    if (sk == null) continue;
                                    object dn = sk.GetValue("DisplayName");
                                    if (dn == null) continue;
                                    string s = dn.ToString();
                                    if (s.IndexOf("原神", StringComparison.Ordinal) < 0
                                        && s.IndexOf("Genshin", StringComparison.OrdinalIgnoreCase) < 0
                                        && s.IndexOf("米哈游", StringComparison.Ordinal) < 0
                                        && s.IndexOf("miHoYo", StringComparison.OrdinalIgnoreCase) < 0
                                        && s.IndexOf("HoYoPlay", StringComparison.OrdinalIgnoreCase) < 0) continue;
                                    object loc = sk.GetValue("InstallLocation");
                                    if (loc == null) continue;
                                    string l = loc.ToString();
                                    if (l.Length == 0) continue;
                                    Add(cands, l);
                                    Add(cands, Path.Combine(l, @"games\Genshin Impact Game"));
                                    Add(cands, Path.Combine(l, "Genshin Impact Game"));
                                    Add(cands, Path.Combine(l, @"games\Genshin Impact"));
                                    Add(cands, Path.Combine(l, "Genshin Impact"));
                                    Add(cands, Path.Combine(l, @"Genshin Impact\Genshin Impact Game"));
                                    Add(cands, Path.Combine(l, @"HoYoPlay\games\Genshin Impact Game"));
                                    Add(cands, Path.Combine(l, @"miHoYo Launcher\games\Genshin Impact Game"));
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            Add(cands, Path.Combine(pf, @"Genshin Impact\Genshin Impact Game"));
            string pfx = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
            if (!string.IsNullOrEmpty(pfx)) Add(cands, Path.Combine(pfx, @"Genshin Impact\Genshin Impact Game"));

            try
            {
                foreach (DriveInfo di in DriveInfo.GetDrives())
                {
                    if (!di.IsReady) continue;
                    if (di.DriveType != DriveType.Fixed && di.DriveType != DriveType.Removable) continue;
                    string r = di.RootDirectory.FullName;
                    Add(cands, Path.Combine(r, @"miHoYo Launcher\games\Genshin Impact Game"));
                    Add(cands, Path.Combine(r, @"HoYoPlay\games\Genshin Impact Game"));
                    Add(cands, Path.Combine(r, @"games\Genshin Impact Game"));
                    Add(cands, Path.Combine(r, "Genshin Impact Game"));
                    Add(cands, Path.Combine(r, @"Genshin Impact\Genshin Impact Game"));
                    Add(cands, Path.Combine(r, @"Program Files\Genshin Impact\Genshin Impact Game"));
                }
            }
            catch { }

            foreach (string c in cands) if (IsGameRoot(c)) return c;

            // 兜底：盘里 5 层目录内按「游戏本体签名」找（不看文件夹名，装在哪都认）
            try
            {
                foreach (DriveInfo di in DriveInfo.GetDrives())
                {
                    if (!di.IsReady) continue;
                    if (di.DriveType != DriveType.Fixed && di.DriveType != DriveType.Removable) continue;
                    string hit = DeepFind(di.RootDirectory.FullName, 0);
                    if (hit != null) return hit;
                }
            }
            catch { }

            return null;
        }

        static bool SkipDir(string name)
        {
            string[] skip = new string[] { "windows", "programdata", "$recycle.bin", "system volume information",
                "appdata", "node_modules", "windows.old", "perflogs", "recovery" };
            string lower = name.ToLowerInvariant();
            foreach (string s in skip) if (lower == s) return true;
            return false;
        }

        static string DeepFind(string dir, int depth)
        {
            if (depth > 5) return null;
            try
            {
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    string name = Path.GetFileName(sub);
                    if (SkipDir(name)) continue;
                    // 不看文件夹名字，只认「游戏本体签名」，避免装在其他命名目录时漏掉
                    if (IsGameRoot(sub)) return sub;
                    string hit = DeepFind(sub, depth + 1);
                    if (hit != null) return hit;
                }
            }
            catch { }
            return null;
        }

        static void Measure(string path, out long bytes, out int count)
        {
            bytes = 0; count = 0;
            try
            {
                if (File.Exists(path))
                {
                    bytes = Placeholders.RealSize(path); count = 1; return;
                }
                if (!Directory.Exists(path)) return;
                Stack<string> stack = new Stack<string>();
                stack.Push(path);
                while (stack.Count > 0)
                {
                    string d = stack.Pop();
                    try
                    {
                        foreach (string f in Directory.GetFiles(d))
                        {
                            try { bytes += Placeholders.RealSize(f); count++; } catch { }
                        }
                        foreach (string s in Directory.GetDirectories(d)) stack.Push(s);
                    }
                    catch { }
                }
            }
            catch { }
        }

        // 判定“清单外的残留块”。宁可判不出，不许判错：任何一步异常都返回 false，由上层跳过该项。
        // 清单解析：老版本是 JSON（"remoteName":"..."），修复后新出现的 cache_versions_* 是纯文本路径表
        // （一行一个 AssetBundles/blocks/xx/xxxx.blk）。两种都认，返回解析到的条目数。
        static int LoadManifestNames(string file, HashSet<string> into)
        {
            int got = 0;
            Regex reJson = new Regex("\"remoteName\"\\s*:\\s*\"([^\"]+)\"");
            Regex rePath = new Regex(@"AssetBundles/(blocks/[0-9a-zA-Z_\-/]+\.blk)");
            using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    Match mj = reJson.Match(line);
                    if (mj.Success) { got++; into.Add(mj.Groups[1].Value); continue; }
                    Match mp = rePath.Match(line);
                    if (mp.Success) { got++; into.Add(mp.Groups[1].Value); }
                }
            }
            return got;
        }

        static bool GetOrphanBlocks(string sa, string per, List<string> files, out long bytes, out int count, out string note)
        {
            files.Clear(); bytes = 0; count = 0; note = "";
            string blockRoot = Path.Combine(sa, @"AssetBundles\blocks");
            if (!Directory.Exists(blockRoot)) { note = "找不到资源块目录，已跳过残留块清理"; return false; }

            // 清单不写死文件名：sa / per 下凡是名字像清单、且内容能解析的都并进来
            List<string> manifests = new List<string>();
            string[] scanDirs = new string[] { sa, per };
            foreach (string d in scanDirs)
            {
                try
                {
                    foreach (string f in Directory.GetFiles(d))
                    {
                        string n = Path.GetFileName(f).ToLowerInvariant();
                        if (n.EndsWith(".dat") || n.EndsWith(".db") || n.EndsWith(".ini") || n.EndsWith(".log")) continue;
                        if (n.Contains("versions") || n.Contains("catalog") || n.Contains("manifest")) manifests.Add(f);
                    }
                }
                catch { note = "清单目录读取失败，已跳过残留块清理"; return false; }
            }
            if (manifests.Count < 2) { note = "只找到 " + manifests.Count + " 个清单，数量不足，已跳过残留块清理"; return false; }

            HashSet<string> known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int resFiles = 0, dataFiles = 0;
            foreach (string m in manifests)
            {
                string nm = Path.GetFileName(m).ToLowerInvariant();
                // 只有 data / res / silence 这三类清单是不可缺的，其余（cache_versions、*_remote 等）解析不出来就忽略
                bool mustParse = nm.Contains("versions") && (nm.Contains("data") || nm.Contains("res") || nm.Contains("silence"));
                int got = 0;
                try { got = Scanner.LoadManifestNames(m, known); }
                catch
                {
                    if (mustParse) { note = "清单读取失败（" + Path.GetFileName(m) + "），已跳过残留块清理"; return false; }
                    continue;
                }
                if (got == 0)
                {
                    if (mustParse) { note = "清单无法解析（" + Path.GetFileName(m) + "），已跳过残留块清理"; return false; }
                    continue;
                }
                if (nm.Contains("data")) dataFiles++;
                if (nm.Contains("res")) resFiles++;
            }
            // data 清单是关键：只读 res 清单就会把仍在用的数据块当垃圾，上次白屏就是这么来的
            if (dataFiles == 0) { note = "缺少 data_versions 数据清单，已跳过残留块清理"; return false; }
            if (resFiles == 0) { note = "缺少 res_versions 资源清单，已跳过残留块清理"; return false; }

            // 覆盖度校验：清单点名的块有多少真在盘上。比例过低说明清单与本地版本不匹配，绝不能删
            int knownBlocks = 0, knownPresent = 0;
            foreach (string k in known)
            {
                if (!k.StartsWith("blocks/", StringComparison.OrdinalIgnoreCase)) continue;
                knownBlocks++;
                string rel = k.Substring(7).Replace('/', '\\');
                if (File.Exists(Path.Combine(blockRoot, rel))) knownPresent++;
            }
            if (knownBlocks == 0) { note = "清单里没有资源块记录，已跳过残留块清理"; return false; }
            double cover = (double)knownPresent / (double)knownBlocks;
            if (cover < 0.90) { note = string.Format("清单与本地不匹配（清单块仅 {0:P0} 存在于磁盘），已跳过残留块清理", cover); return false; }

            string[] all;
            try { all = Directory.GetFiles(blockRoot, "*", SearchOption.AllDirectories); }
            catch { note = "资源块目录不可读，已跳过残留块清理"; return false; }

            foreach (string f in all)
            {
                string rel = f.Substring(blockRoot.Length).TrimStart('\\', '/').Replace('\\', '/');
                if (!known.Contains("blocks/" + rel))
                {
                    files.Add(f);
                    try { bytes += Placeholders.RealSize(f); } catch { }
                    count++;
                }
            }

            // 比例守卫：正常装机不会出现“清单外的块比清单内的还多”，出现即判定清单不全
            double orphanRatio = all.Length == 0 ? 0 : (double)count / (double)all.Length;
            if (orphanRatio > 0.5)
            {
                note = string.Format("清单外块占比过高（{0:P0}），疑似清单不全，已跳过残留块清理", orphanRatio);
                files.Clear(); bytes = 0; count = 0;
                return false;
            }

            note = string.Format("清单 {0} 个，块覆盖率 {1:P1}，清单外块 {2} 个", manifests.Count, cover, count);
            return true;
        }

        // 持久化缓存目录（Persistent\AssetBundles）里可以安全清掉的块：
        // 只挑「清单已不再引用」且「StreamingAssets 主目录还有同名备份」的 blocks/*.blk。
        // 这个目录存的是热更新与按需下载资源（卡池、活动、当期立绘等），整目录删会让界面加载失败。
        public static bool GetStalePersistFiles(string sa, string per, List<string> files, out long bytes, out int count, out string note)
        {
            files.Clear(); bytes = 0; count = 0; note = "";
            string persistDir = Path.Combine(per, "AssetBundles");
            if (!Directory.Exists(persistDir)) { note = "没有持久化缓存目录，已跳过"; return false; }

            HashSet<string> keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int parsed = 0;
            try
            {
                foreach (string m in Directory.GetFiles(per))
                {
                    string nm = Path.GetFileName(m).ToLowerInvariant();
                    if (!nm.Contains("versions")) continue;
                    int got = Scanner.LoadManifestNames(m, keep);
                    if (got > 0) parsed++;
                }
            }
            catch { note = "持久化清单读取失败，已跳过"; return false; }
            if (parsed < 2 || keep.Count == 0) { note = "持久化清单不完整，已跳过"; return false; }

            string blockRoot = Path.Combine(persistDir, "blocks");
            string fallbackRoot = Path.Combine(sa, @"AssetBundles\blocks");
            string[] all;
            try { all = Directory.GetFiles(blockRoot, "*", SearchOption.AllDirectories); }
            catch { note = "缓存块目录不可读，已跳过"; return false; }
            foreach (string f in all)
            {
                string rel = f.Substring(persistDir.Length).TrimStart('\\', '/').Replace('\\', '/');
                if (!rel.StartsWith("blocks/", StringComparison.OrdinalIgnoreCase)) continue;
                if (keep.Contains(rel)) continue;                                              // 清单仍在引用 → 保留
                if (!File.Exists(Path.Combine(fallbackRoot, rel.Substring(7)))) continue;       // 主目录没有同名备份 → 保留
                files.Add(f);
                try { bytes += Placeholders.RealSize(f); } catch { }
                count++;
            }
            if (count == 0) { note = "缓存里没有可清理的旧块"; return false; }
            note = string.Format("缓存块 {0} 个，其中清单已不再引用且主目录有备份 {1} 个", all.Length, count);
            return true;
        }

        // 自检：资源清单（res）点名、但主目录与持久化缓存里都找不到的块数量
        public static int CountMissingResBlocks(string sa, string per, out int total)
        {
            total = 0;
            HashSet<string> refs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Regex re = new Regex("\"remoteName\"\\s*:\\s*\"([^\"]+)\"");
            string[] lists = new string[] { Path.Combine(sa, "res_versions_streaming"), Path.Combine(per, "res_versions_persist") };
            foreach (string m in lists)
            {
                if (!File.Exists(m)) continue;
                try
                {
                    using (FileStream fs = new FileStream(m, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                    {
                        string line;
                        while ((line = sr.ReadLine()) != null)
                        {
                            Match mm = re.Match(line);
                            if (mm.Success && mm.Groups[1].Value.StartsWith("blocks/", StringComparison.OrdinalIgnoreCase))
                                refs.Add(mm.Groups[1].Value);
                        }
                    }
                }
                catch { }
            }
            string mainRoot = Path.Combine(sa, @"AssetBundles\blocks");
            string cacheRoot = Path.Combine(per, @"AssetBundles\blocks");
            int miss = 0;
            foreach (string r in refs)
            {
                total++;
                string tail = r.Substring(7);
                if (File.Exists(Path.Combine(mainRoot, tail)) || File.Exists(Path.Combine(cacheRoot, tail))) continue;
                miss++;
            }
            return miss;
        }

        public static ScanResult Scan(string root)
        {
            ScanResult res = new ScanResult();
            res.Root = root;

            string data = Scanner.FindDataDir(root);
            if (data == null)
            {
                res.SafetyNote = "这个目录里没有找到游戏数据目录，已停止扫描。";
                return res;
            }
            res.DataDir = data;
            res.ClientName = Scanner.ClientName(root, data);
            string sa = Path.Combine(data, "StreamingAssets");
            string per = Path.Combine(data, "Persistent");

            // 1 「其他」：所有一定能删、删了不影响游戏的零碎，默认全勾
            long otB = 0; int otC = 0;
            List<string> otTargets = new List<string>();
            List<string> otParts = new List<string>();

            // 1.1 旧版本残留资源块（先做全清单交叉校验，校验不过就一个都不动）
            List<string> orphans = new List<string>();
            long ob; int oc; string onote;
            bool orphanSafe = Scanner.GetOrphanBlocks(sa, per, orphans, out ob, out oc, out onote);
            res.SafetyNote = onote;
            if (orphanSafe && orphans.Count > 0)
            {
                otTargets.AddRange(orphans); otB += ob; otC += oc;
                otParts.Add(string.Format("残留块 {0} 个", oc));
            }

            // 1.2 更新缓存里的旧块（只清清单不再引用、且主目录有同名备份的）
            List<string> staleCache = new List<string>();
            long pb; int pc; string pnote;
            bool persistSafe = Scanner.GetStalePersistFiles(sa, per, staleCache, out pb, out pc, out pnote);
            if (persistSafe && staleCache.Count > 0)
            {
                otTargets.AddRange(staleCache); otB += pb; otC += pc;
                otParts.Add(string.Format("缓存旧块 {0} 个", pc));
            }

            // 1.3 启动器旧版网页缓存（保留最新一个）
            string wc = Path.Combine(data, "webCaches");
            try
            {
                if (Directory.Exists(wc))
                {
                    DirectoryInfo[] dirs = new DirectoryInfo(wc).GetDirectories();
                    if (dirs.Length > 1)
                    {
                        DirectoryInfo[] ordered = dirs.OrderByDescending(d => d.LastWriteTime).ToArray();
                        long sum = 0; int cnt = 0;
                        for (int i = 1; i < ordered.Length; i++)
                        {
                            long b; int c;
                            Measure(ordered[i].FullName, out b, out c);
                            sum += b; cnt += c;
                            otTargets.Add(ordered[i].FullName);
                        }
                        if (cnt > 0)
                        {
                            otB += sum; otC += cnt;
                            otParts.Add(string.Format("旧网页缓存 {0} 个", ordered.Length - 1));
                        }
                    }
                }
            }
            catch { }

            // 1.4 VC 运行库安装包（系统里已装，这个只是备份）
            try
            {
                string launcherRoot = Path.GetDirectoryName(root);
                if (launcherRoot != null && Path.GetFileName(launcherRoot).Equals("games", StringComparison.OrdinalIgnoreCase))
                    launcherRoot = Path.GetDirectoryName(launcherRoot);
                if (launcherRoot != null)
                {
                    string vc = Path.Combine(launcherRoot, "vc_redist.x64.exe");
                    long vb; int vc2;
                    Measure(vc, out vb, out vc2);
                    if (vb > 0)
                    {
                        otTargets.Add(vc); otB += vb; otC++;
                        otParts.Add("运行库安装包");
                    }
                }
            }
            catch { }

            // 1.5 下载分块残留 chunk
            try
            {
                string chunk = Path.Combine(root, "chunk");
                if (Directory.Exists(chunk))
                {
                    long b; int c;
                    Measure(chunk, out b, out c);
                    otTargets.Add(chunk); otB += b; otC += c;
                    if (c > 0) otParts.Add("下载残留");
                }
            }
            catch { }

            // 1.6 无用日志
            int lgCount = 0;
            foreach (string lg in new string[] { Path.Combine(root, "upload_err.log"), Path.Combine(root, "ReShade.log") })
            {
                try
                {
                    if (!File.Exists(lg)) continue;
                    otTargets.Add(lg); otB += new FileInfo(lg).Length; otC++;
                    lgCount++;
                }
                catch { }
            }
            if (lgCount > 0) otParts.Add(lgCount + " 个日志");

            {
                Item it = new Item();
                it.Key = "other"; it.Title = "其他（一定能删）";
                it.Desc = otC > 0
                    ? ("无害零碎：" + string.Join("、", otParts.ToArray()))
                    : "残留块/旧缓存/下载残留/日志，目前都是 0";
                it.Bytes = otB; it.Count = otC; it.DefaultChecked = true;
                it.Targets.AddRange(otTargets);
                res.Items.Add(it);
            }

            // 2 千星奇域：能单独切出来的东西全部收齐（BeyondAssets + BeyondUGC 语音 + Beyond CG + 版本标记）
            long bb = 0; int bc = 0;
            List<string> beyondPaths = new List<string>();
            string beyondDir = Path.Combine(root, "BeyondAssets");
            if (Directory.Exists(beyondDir))
            {
                long b0; int c0;
                Measure(beyondDir, out b0, out c0);
                bb += b0; bc += c0;
                beyondPaths.Add(beyondDir);
            }
            foreach (string d in new string[] { Path.Combine(sa, @"AudioAssets\BeyondUGC"), Path.Combine(per, @"AudioAssets\BeyondUGC") })
            {
                if (!Directory.Exists(d)) continue;
                long b1; int c1;
                Measure(d, out b1, out c1);
                if (c1 == 0) continue;
                bb += b1; bc += c1;
                beyondPaths.Add(d);
            }
            try
            {
                foreach (string vd in Scanner.VideoDirs(data))
                {
                    if (!Directory.Exists(vd)) continue;
                    foreach (string f in Directory.GetFiles(vd, "Cs_Beyond*.usm"))
                    {
                        long l = 0; try { l = Placeholders.RealSize(f); } catch { }
                        bb += l; bc++;
                        beyondPaths.Add(f);
                    }
                }
            }
            catch { }
            string pkgVer = Path.Combine(root, "beyond_pkg_version");
            if (File.Exists(pkgVer))
            {
                long l = 0; try { l = new FileInfo(pkgVer).Length; } catch { }
                bb += l; bc++;
                beyondPaths.Add(pkgVer);
            }
            {
                Item it = new Item();
                it.Key = "beyond"; it.Title = "千星奇域 全部资源";
                it.Desc = bb > 0
                    ? "UGC 语音 + 千星域 CG + 版本标记，不玩该模式可整块删"
                    : "当前没有可切出的千星奇域文件";
                it.Bytes = bb; it.Count = bc; it.DefaultChecked = bb > 0;
                it.Targets.AddRange(beyondPaths);
                res.Items.Add(it);
            }

            // 3 非当前语言的语音包（当前语种整目录保留）
            string audioRoot = Path.Combine(sa, "AudioAssets");
            string curLang = "chinese";
            try
            {
                string langFile = Path.Combine(per, "audio_lang_14");
                if (File.Exists(langFile))
                {
                    string t = File.ReadAllText(langFile).Trim().ToLowerInvariant();
                    if (t.Length > 0) curLang = t.Split('\n')[0].Trim();
                }
            }
            catch { }
            long lpBytes = 0; int lpCount = 0;
            List<string> langDirs = new List<string>();
            try
            {
                foreach (string ar in new string[] { audioRoot, Path.Combine(per, "AudioAssets") })
                {
                    if (!Directory.Exists(ar)) continue;
                    foreach (string d in Directory.GetDirectories(ar))
                    {
                        string dn = Path.GetFileName(d).ToLowerInvariant();
                        if (dn == "chinese" || dn == curLang) continue;
                        if (dn.StartsWith("music") || dn == "beyondugc") continue;
                        int pck = 0;
                        try { pck = Directory.GetFiles(d, "*.pck", SearchOption.AllDirectories).Length; } catch { }
                        if (pck == 0) continue;
                        long b; int c;
                        Measure(d, out b, out c);
                        lpBytes += b; lpCount += c;
                        langDirs.Add(d);
                    }
                }
            }
            catch { }
            {
                Item it = new Item();
                it.Key = "langpack"; it.Title = "非当前语言的语音包";
                it.Desc = "英/日/韩等语种配音（StreamingAssets + Persistent 两层），删了对应语种没声音；切语种时启动器会重新下载";
                it.Bytes = lpBytes; it.Count = lpCount; it.DefaultChecked = false;
                it.Targets.AddRange(langDirs);
                res.Items.Add(it);
            }

            // 4 音游活动音频（StreamingAssets + Persistent 两层）
            long mb = 0; int mc = 0;
            List<string> mgDirs = new List<string>();
            foreach (string mg in new string[] { Path.Combine(sa, @"AudioAssets\MusicGame"), Path.Combine(per, @"AudioAssets\MusicGame") })
            {
                long b; int c;
                Measure(mg, out b, out c);
                if (c > 0) { mb += b; mc += c; mgDirs.Add(mg); }
            }
            {
                Item it = new Item();
                it.Key = "musicgame"; it.Title = "音游活动专用音频";
                it.Desc = "只影响音游小游戏活动，相关活动内会没声音（两层一起统计）";
                it.Bytes = mb; it.Count = mc; it.DefaultChecked = false;
                it.Targets.AddRange(mgDirs);
                res.Items.Add(it);
            }

            // 5 游戏截图
            string shot = Path.Combine(root, "ScreenShot");
            long sb; int sc;
            Measure(shot, out sb, out sc);
            {
                Item it = new Item();
                it.Key = "shot"; it.Title = "游戏截图（你自己的文件）";
                it.Desc = string.Format("{0} 张图片，删了不可恢复，建议先自己看一眼", sc);
                it.Bytes = sb; it.Count = sc; it.DefaultChecked = false;
                if (sb > 0) it.Targets.Add(shot);
                res.Items.Add(it);
            }

            // 6 公共剧情动画（男女主共用，文件名没有 Gender 后缀）→ 收进下面 CG 卡片的勾选项
            try
            {
                foreach (string vdirC in Scanner.VideoDirs(data))
                {
                    if (!Directory.Exists(vdirC)) continue;
                    foreach (string f in Directory.GetFiles(vdirC, "Cs_*.usm"))
                    {
                        string fn = Path.GetFileName(f);
                        if (fn.EndsWith("_Boy.usm", StringComparison.OrdinalIgnoreCase)) continue;
                        if (fn.EndsWith("_Girl.usm", StringComparison.OrdinalIgnoreCase)) continue;
                        long l = 0; try { l = Placeholders.RealSize(f); } catch { }
                        res.CommonBytes += l;
                        res.CommonFiles.Add(f);
                    }
                }
            }
            catch { }

            // 过场 CG 分支
            try
            {
                foreach (string vdir in Scanner.VideoDirs(data))
                {
                    if (!Directory.Exists(vdir)) continue;
                    foreach (string f in Directory.GetFiles(vdir, "*.usm"))
                    {
                        string name = Path.GetFileName(f);
                        long len = 0;
                        try { len = Placeholders.RealSize(f); } catch { }
                        if (name.EndsWith("Boy.usm", StringComparison.OrdinalIgnoreCase))
                        { res.BoyFiles.Add(f); res.BoyBytes += len; }
                        else if (name.EndsWith("Girl.usm", StringComparison.OrdinalIgnoreCase))
                        { res.GirlFiles.Add(f); res.GirlBytes += len; }
                    }
                }
            }
            catch { }

            try
            {
                long phb;
                res.PlaceholderCount = Placeholders.Scan(data, out phb);
                res.PlaceholderBytes = phb;
            }
            catch { }
            return res;
        }
    }

    // ============================================================== 删除
    static class Cleaner
    {
        static void ForceDelete(string path)
        {
            if (Directory.Exists(path))
            {
                try
                {
                    foreach (string f in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
                    { try { File.SetAttributes(f, FileAttributes.Normal); } catch { } }
                }
                catch { }
                Directory.Delete(path, true);
            }
            else if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
        }

        static void Measure(string path, out long bytes)
        {
            bytes = 0;
            try
            {
                if (File.Exists(path)) { bytes = Placeholders.RealSize(path); return; }
                if (!Directory.Exists(path)) return;
                Stack<string> st = new Stack<string>();
                st.Push(path);
                while (st.Count > 0)
                {
                    string d = st.Pop();
                    try
                    {
                        foreach (string f in Directory.GetFiles(d)) { try { bytes += Placeholders.RealSize(f); } catch { } }
                        foreach (string s in Directory.GetDirectories(d)) st.Push(s);
                    }
                    catch { }
                }
            }
            catch { }
        }

        // 删除前收集路径下的所有文件，删除后用来判断哪些真的没了（好补占位）
        public static List<string> CollectFiles(List<string> paths)
        {
            List<string> list = new List<string>();
            foreach (string p in paths)
            {
                try
                {
                    if (File.Exists(p)) list.Add(p);
                    else if (Directory.Exists(p))
                    {
                        foreach (string f in Directory.GetFiles(p, "*", SearchOption.AllDirectories)) list.Add(f);
                    }
                }
                catch { }
            }
            return list;
        }

        // 移入隔离区而不是直接删除：万一判定有误，还能原样搬回来
        public static long QuarantineFiles(List<string> files, string blockRoot, string quarantineDir, out int fails)
        {
            fails = 0; long moved = 0;
            foreach (string f in files)
            {
                try
                {
                    string rel = Path.GetFileName(f);
                    if (blockRoot != null && f.StartsWith(blockRoot, StringComparison.OrdinalIgnoreCase))
                        rel = f.Substring(blockRoot.Length).TrimStart('\\', '/');
                    string dest = Path.Combine(quarantineDir, rel);
                    string destDir = Path.GetDirectoryName(dest);
                    if (!string.IsNullOrEmpty(destDir) && !Directory.Exists(destDir)) Directory.CreateDirectory(destDir);
                    long len = 0; try { len = Placeholders.RealSize(f); } catch { }
                    File.Move(f, dest);
                    moved += len;
                }
                catch { fails++; }
            }
            return moved;
        }

        public static long PurgeDir(string dir, out int fails)
        {
            fails = 0;
            long bytes = 0;
            Measure(dir, out bytes);
            if (Directory.Exists(dir))
            {
                try { ForceDelete(dir); }
                catch { fails++; }
            }
            return bytes;
        }

        public static long DeletePaths(List<string> paths, out int fails, Action<string> progress)
        {
            long before = 0, after = 0;
            foreach (string p in paths) { long b; Measure(p, out b); before += b; }

            fails = 0;
            foreach (string p in paths)
            {
                if (progress != null) progress(Path.GetFileName(p));
                try { ForceDelete(p); }
                catch { fails++; }
            }

            foreach (string p in paths) { long b; Measure(p, out b); after += b; }

            long freed = before - after;
            if (freed < 0) freed = 0;
            return freed;
        }
    }

    // ============================================================== 基础控件
    class CardPanel : Panel
    {
        public int Radius = 14;
        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Bg);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Gfx.Round(r, Radius))
            using (SolidBrush b = new SolidBrush(Theme.Card))
            {
                g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.CardBorder, 1f)) g.DrawPath(pen, p);
            }
        }
    }

    class FlatButton : Control
    {
        public int Radius = 12;
        public bool Primary = false;
        bool hover, down;
        public bool Busy = false;

        public FlatButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color parent = Color.Transparent;
            try { parent = Parent.BackColor; } catch { }
            g.Clear(parent);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);

            Color fill, text;
            if (!Enabled)
            {
                fill = Color.FromArgb(36, 40, 52);
                text = Color.FromArgb(96, 102, 116);
            }
            else if (Primary)
            {
                fill = Busy ? Color.FromArgb(150, 158, 174) : (down ? Color.FromArgb(198, 172, 120) : (hover ? Theme.AccentHover : Theme.Accent));
                text = Theme.OnAccent;
            }
            else
            {
                fill = down ? Color.FromArgb(52, 58, 73) : (hover ? Color.FromArgb(48, 53, 67) : Color.FromArgb(38, 42, 55));
                text = hover ? Theme.TextPri : Color.FromArgb(205, 210, 222);
            }
            using (GraphicsPath p = Gfx.Round(r, Radius))
            using (SolidBrush b = new SolidBrush(fill))
            {
                g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(58, 64, 80), 1f)) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, Text, Theme.FBtn, new Rectangle(0, 0, Width, Height), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    class CaptionButton : Control
    {
        public bool IsClose = false;
        bool hover;
        public CaptionButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.Bg;
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Bg);
            if (hover)
            {
                using (GraphicsPath p = Gfx.Round(new Rectangle(0, 1, Width - 1, Height - 2), 8))
                using (SolidBrush b = new SolidBrush(IsClose ? Color.FromArgb(196, 62, 58) : Color.FromArgb(46, 51, 65)))
                    g.FillPath(b, p);
            }
            Color fg = hover ? Color.White : Theme.TextSec;
            using (Pen pen = new Pen(fg, 1.6f))
            {
                float cx = Width / 2f, cy = Height / 2f;
                if (IsClose)
                {
                    g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy + 5);
                    g.DrawLine(pen, cx + 5, cy - 5, cx - 5, cy + 5);
                }
                else
                {
                    g.DrawLine(pen, cx - 6, cy + 0.5f, cx + 6, cy + 0.5f);
                }
            }
        }
    }

    class CheckRow : Panel
    {
        public string Title = "";
        public string Desc = "";
        public string SizeText = "";
        public bool Checked = true;
        public bool Hovered = false;
        public event EventHandler StateChanged;

        public CheckRow()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { Hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            Invalidate();
            if (StateChanged != null) StateChanged(this, EventArgs.Empty);
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Card);

            if (Hovered)
            {
                using (GraphicsPath p = Gfx.Round(new Rectangle(0, 0, Width - 1, Height - 4), 10))
                using (SolidBrush b = new SolidBrush(Theme.RowHover)) g.FillPath(b, p);
            }

            int d = 20;
            Rectangle circle = new Rectangle(16, (Height - 4 - d) / 2, d, d);
            GraphicsPath cp = Gfx.Round(circle, 10);
            if (Checked)
            {
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillPath(b, cp);
                using (Pen pen = new Pen(Theme.OnAccent, 2f))
                {
                    g.DrawLine(pen, circle.X + 5, circle.Y + 10, circle.X + 9, circle.Y + 14);
                    g.DrawLine(pen, circle.X + 9, circle.Y + 14, circle.X + 15, circle.Y + 6);
                }
            }
            else
            {
                using (Pen pen = new Pen(Theme.Ring, 1.4f)) g.DrawPath(pen, cp);
            }
            cp.Dispose();

            int rightW = 118;
            TextRenderer.DrawText(g, Title, Theme.FRowTitle, new Rectangle(48, 4, Width - 48 - rightW, 22), Theme.TextPri,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, Desc, Theme.FRowDesc, new Rectangle(48, 24, Width - 48 - rightW, 20), Theme.TextSec,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, SizeText, Theme.FSize, new Rectangle(Width - rightW - 4, 0, rightW, Height - 4), Theme.Accent,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
    }

    class RadioRow : Panel
    {
        public string Title = "";
        public string SizeText = "";
        public bool Selected = false;
        public bool Hovered = false;
        public event EventHandler StateChanged;

        public RadioRow()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { Hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e)
        {
            if (!Selected)
            {
                Selected = true;
                Invalidate();
                if (StateChanged != null) StateChanged(this, EventArgs.Empty);
            }
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Card);
            if (Hovered)
            {
                using (GraphicsPath p = Gfx.Round(new Rectangle(0, 0, Width - 1, Height - 2), 8))
                using (SolidBrush b = new SolidBrush(Theme.RowHover)) g.FillPath(b, p);
            }
            int d = 16;
            Rectangle circle = new Rectangle(16, (Height - 2 - d) / 2, d, d);
            GraphicsPath cp = Gfx.Round(circle, 8);
            if (Selected)
            {
                using (Pen pen = new Pen(Theme.Accent, 1.6f)) g.DrawPath(pen, cp);
                using (SolidBrush b = new SolidBrush(Theme.Accent))
                    g.FillEllipse(b, circle.X + 5, circle.Y + 5, d - 10, d - 10);
            }
            else
            {
                using (Pen pen = new Pen(Theme.Ring, 1.4f)) g.DrawPath(pen, cp);
            }
            cp.Dispose();

            TextRenderer.DrawText(g, Title, Theme.FBody, new Rectangle(42, 0, Width - 42 - 130, Height - 2),
                Selected ? Theme.TextPri : Color.FromArgb(196, 201, 213),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (SizeText.Length > 0)
                TextRenderer.DrawText(g, SizeText, Theme.FSmall, new Rectangle(Width - 126, 0, 122, Height - 2),
                    Theme.TextDim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
    }

    class SmallCheck : Control
    {
        public bool Checked = false;
        bool hover;
        public event EventHandler StateChanged;
        public SmallCheck()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            Invalidate();
            if (StateChanged != null) StateChanged(this, EventArgs.Empty);
            base.OnClick(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            Rectangle box = new Rectangle(0, (Height - 18) / 2, 18, 18);
            GraphicsPath bp = Gfx.Round(box, 5);
            if (Checked)
            {
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillPath(b, bp);
                using (Pen pen = new Pen(Theme.OnAccent, 1.8f))
                {
                    g.DrawLine(pen, box.X + 4, box.Y + 9, box.X + 7.5f, box.Y + 12.5f);
                    g.DrawLine(pen, box.X + 7.5f, box.Y + 12.5f, box.X + 14, box.Y + 5);
                }
            }
            else
            {
                using (Pen pen = new Pen(hover ? Color.FromArgb(130, 137, 152) : Theme.Ring, 1.3f)) g.DrawPath(pen, bp);
            }
            bp.Dispose();
            TextRenderer.DrawText(g, Text, Theme.FSmall, new Rectangle(26, 0, Width - 26, Height),
                hover ? Theme.TextPri : Theme.TextSec, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }

    // ============================================================== 对话框
    class ConfirmDialog : Form
    {
        public bool Accepted = false;
        Label lblTitle;
        Label lblBody;
        FlatButton btnOk;
        FlatButton btnCancel;

        public ConfirmDialog(string title, string body, string okText, bool canCancel)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Card;
            AutoScaleMode = AutoScaleMode.None;
            Font = Theme.FBody;

            int lines = body.Split('\n').Length;
            if (lines > 13) lines = 13;
            int bodyH = lines * 20 + 8;
            ClientSize = new Size(560, 108 + bodyH + 62);
            KeyPreview = true;

            lblTitle = new Label();
            lblTitle.Text = title;
            lblTitle.Font = Theme.FBig;
            lblTitle.ForeColor = Theme.TextPri;
            lblTitle.BackColor = Color.Transparent;
            lblTitle.Location = new Point(24, 22);
            lblTitle.Size = new Size(512, 24);
            Controls.Add(lblTitle);

            Label line = new Label();
            line.BackColor = Color.FromArgb(58, 64, 80);
            line.Location = new Point(24, 54);
            line.Size = new Size(512, 1);
            Controls.Add(line);

            lblBody = new Label();
            lblBody.Text = body;
            lblBody.Font = Theme.FBody;
            lblBody.ForeColor = Theme.TextSec;
            lblBody.BackColor = Color.Transparent;
            lblBody.Location = new Point(24, 72);
            lblBody.Size = new Size(512, bodyH);
            Controls.Add(lblBody);

            btnOk = new FlatButton();
            btnOk.Text = okText;
            btnOk.Primary = true;
            btnOk.Radius = 12;
            btnOk.Size = new Size(132, 42);
            btnOk.Location = new Point(ClientSize.Width - 24 - 132, ClientSize.Height - 58);
            btnOk.Click += delegate { Accepted = true; DialogResult = DialogResult.OK; Close(); };
            Controls.Add(btnOk);

            if (canCancel)
            {
                btnCancel = new FlatButton();
                btnCancel.Text = "取消";
                btnCancel.Size = new Size(96, 42);
                btnCancel.Location = new Point(ClientSize.Width - 24 - 132 - 12 - 96, ClientSize.Height - 58);
                btnCancel.Click += delegate { Accepted = false; DialogResult = DialogResult.Cancel; Close(); };
                Controls.Add(btnCancel);
            }

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape && canCancel) { Accepted = false; Close(); }
                if (e.KeyCode == Keys.Enter) { Accepted = true; Close(); }
            };

            Load += delegate { ApplyRegion(); };
        }

        void ApplyRegion()
        {
            Region old = Region;
            using (GraphicsPath p = Gfx.Round(new Rectangle(0, 0, Width, Height), 14))
                Region = new Region(p);
            if (old != null) old.Dispose();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Gfx.Round(new Rectangle(0, 0, Width - 1, Height - 1), 14))
            using (Pen pen = new Pen(Theme.CardBorder, 1f))
                e.Graphics.DrawPath(pen, p);
        }
    }

    // ============================================================== 主窗口
    class MainForm : Form
    {
        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        const int M = 24;
        const int RowH = 50;

        string root;
        string dataDir;
        bool scanning;

        List<Item> items = new List<Item>();
        List<CheckRow> rows = new List<CheckRow>();

        Panel titleBar;
        Label lblTitle, lblSub;
        CaptionButton btnClose, btnMin;

        CardPanel pathCard;
        Label lblPathCap, lblPath;
        FlatButton btnDetect, btnBrowse, btnLaunch;

        CardPanel listCard;
        Label lblListHeader, lblListHint;
        Panel rowsHost;
        int scrollY;

        CardPanel cgCard;
        Label lblCgHeader;
        RadioRow radKeep, radDelGirl, radDelBoy;
        SmallCheck chkCommon;
        long lastCommonBytes;

        SmallCheck chkPreview;
        FlatButton btnClean, btnRescan, btnLog;
        Label lblStatus;

        CardPanel phCard;
        SmallCheck chkPlaceholder;
        FlatButton btnRemovePlaceholders;
        Label lblPhStatus;

        // 列表滚动：不用系统滚动条（那两条白条会破坏深色界面），改成滚轮 + 右侧半透明细条
        void ApplyScroll()
        {
            int content = items == null ? 0 : items.Count * RowH;
            int view = rowsHost.ClientSize.Height;
            int max = Math.Max(0, content - view);
            if (scrollY > max) scrollY = max;
            if (scrollY < 0) scrollY = 0;
            for (int i = 0; i < rows.Count; i++)
                rows[i].Location = new Point(0, i * RowH - scrollY);
            rowsHost.Invalidate();
        }

        void ScrollRows(int dy)
        {
            scrollY += dy;
            ApplyScroll();
        }

        void PaintRowsScroll(object sender, PaintEventArgs e)
        {
            if (items == null || items.Count == 0) return;
            int content = items.Count * RowH;
            int view = rowsHost.ClientSize.Height;
            if (content <= view) return;
            int h = Math.Max(40, (int)((view - 6) * (double)view / content));
            int max = content - view;
            int y = 3 + (int)((view - 6 - h) * (max <= 0 ? 0.0 : (double)scrollY / max));
            Rectangle r = new Rectangle(rowsHost.ClientSize.Width - 8, y, 5, h);
            using (GraphicsPath p = Gfx.Round(r, 2))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(22, 240, 236, 227)))
                e.Graphics.FillPath(b, p);
        }

        class RowsWheel : IMessageFilter
        {
            MainForm f;
            public RowsWheel(MainForm f) { this.f = f; }
            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != 0x20A) return false;
                if (f.rowsHost == null || !f.rowsHost.IsHandleCreated) return false;
                if (!f.rowsHost.RectangleToScreen(f.rowsHost.ClientRectangle).Contains(Cursor.Position)) return false;
                int delta = (short)((long)m.WParam >> 16);
                f.ScrollRows(-delta / 2);
                return true;
            }
        }

        public MainForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(900, 800);
            BackColor = Theme.Bg;
            AutoScaleMode = AutoScaleMode.None;
            Font = Theme.FBody;
            Text = "原神瘦身";
            KeyPreview = true;
            DoubleBuffered = true;

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildUi();
            chkPlaceholder.Checked = LoadPlaceholderPref();
            chkPlaceholder.Invalidate();
            Load += delegate { ApplyRegion(); StartAutoDetect(); };
            Resize += delegate { ApplyRegion(); };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
        }

        void ApplyRegion()
        {
            Region old = Region;
            using (GraphicsPath p = Gfx.Round(new Rectangle(0, 0, Width, Height), 16))
                Region = new Region(p);
            if (old != null) old.Dispose();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Gfx.Round(new Rectangle(0, 0, Width - 1, Height - 1), 16))
            using (Pen pen = new Pen(Color.FromArgb(42, 47, 60), 1f))
                e.Graphics.DrawPath(pen, p);
        }

        void EnableDrag(Control c)
        {
            c.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                ReleaseCapture();
                SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
            };
        }

        void BuildUi()
        {
            // 标题栏
            titleBar = new Panel();
            titleBar.Location = new Point(0, 0);
            titleBar.Size = new Size(900, 52);
            titleBar.BackColor = Theme.Bg;
            Controls.Add(titleBar);

            lblTitle = new Label();
            lblTitle.Text = "原神瘦身";
            lblTitle.Font = Theme.FTitle;
            lblTitle.ForeColor = Theme.Accent;
            lblTitle.BackColor = Theme.Bg;
            lblTitle.AutoSize = false;
            lblTitle.Location = new Point(M, 6);
            lblTitle.Size = new Size(300, 30);
            titleBar.Controls.Add(lblTitle);

            lblSub = new Label();
            lblSub.Text = "清理冗余资源 · 释放磁盘空间 · 非官方工具";
            lblSub.Font = Theme.FSub;
            lblSub.ForeColor = Theme.TextDim;
            lblSub.BackColor = Theme.Bg;
            lblSub.AutoSize = false;
            lblSub.Location = new Point(M + 1, 33);
            lblSub.Size = new Size(460, 16);
            titleBar.Controls.Add(lblSub);

            btnClose = new CaptionButton();
            btnClose.IsClose = true;
            btnClose.Size = new Size(36, 30);
            btnClose.Location = new Point(900 - 16 - 36, 11);
            btnClose.Click += delegate { Close(); };
            titleBar.Controls.Add(btnClose);

            btnMin = new CaptionButton();
            btnMin.Size = new Size(36, 30);
            btnMin.Location = new Point(900 - 16 - 36 - 6 - 36, 11);
            btnMin.Click += delegate { WindowState = FormWindowState.Minimized; };
            titleBar.Controls.Add(btnMin);

            EnableDrag(titleBar);
            EnableDrag(lblTitle);
            EnableDrag(lblSub);

            // 路径卡片
            pathCard = new CardPanel();
            pathCard.Location = new Point(M, 62);
            pathCard.Size = new Size(852, 56);
            Controls.Add(pathCard);

            lblPathCap = new Label();
            lblPathCap.Text = "原神游戏目录";
            lblPathCap.Font = Theme.FSmall;
            lblPathCap.ForeColor = Theme.TextDim;
            lblPathCap.BackColor = Theme.Card;
            lblPathCap.AutoSize = false;
            lblPathCap.Location = new Point(18, 6);
            lblPathCap.Size = new Size(200, 16);
            pathCard.Controls.Add(lblPathCap);

            lblPath = new Label();
            lblPath.Text = "正在定位…";
            lblPath.Font = Theme.FPath;
            lblPath.ForeColor = Theme.TextPri;
            lblPath.BackColor = Theme.Card;
            lblPath.AutoSize = false;
            lblPath.AutoEllipsis = true;
            lblPath.Location = new Point(18, 25);
            lblPath.Size = new Size(508, 20);
            pathCard.Controls.Add(lblPath);

            btnLaunch = new FlatButton();
            btnLaunch.Text = "启动原神";
            btnLaunch.Primary = true;
            btnLaunch.Size = new Size(104, 32);
            btnLaunch.Radius = 10;
            btnLaunch.Location = new Point(852 - 18 - 78 - 8 - 94 - 8 - 104, 12);
            btnLaunch.Enabled = false;
            btnLaunch.Click += delegate { LaunchGame(); };
            pathCard.Controls.Add(btnLaunch);

            btnBrowse = new FlatButton();
            btnBrowse.Text = "浏览…";
            btnBrowse.Size = new Size(78, 32);
            btnBrowse.Radius = 10;
            btnBrowse.Location = new Point(852 - 18 - 78, 12);
            btnBrowse.Click += delegate { Browse(); };
            pathCard.Controls.Add(btnBrowse);

            btnDetect = new FlatButton();
            btnDetect.Text = "自动定位";
            btnDetect.Size = new Size(94, 32);
            btnDetect.Radius = 10;
            btnDetect.Location = new Point(852 - 18 - 78 - 8 - 94, 12);
            btnDetect.Click += delegate { StartAutoDetect(); };
            pathCard.Controls.Add(btnDetect);

            // 列表卡片
            listCard = new CardPanel();
            listCard.Location = new Point(M, 128);
            listCard.Size = new Size(852, 340);
            Controls.Add(listCard);

            lblListHeader = new Label();
            lblListHeader.Text = "可清理项目";
            lblListHeader.Font = Theme.FHeader;
            lblListHeader.ForeColor = Theme.TextPri;
            lblListHeader.BackColor = Theme.Card;
            lblListHeader.AutoSize = false;
            lblListHeader.Location = new Point(24, 12);
            lblListHeader.Size = new Size(200, 20);
            listCard.Controls.Add(lblListHeader);

            lblListHint = new Label();
            lblListHint.Text = "带勾的可删除；默认勾选的是零风险项，截图/UGC/音游按需勾选";
            lblListHint.Font = Theme.FSmall;
            lblListHint.ForeColor = Theme.TextDim;
            lblListHint.BackColor = Theme.Card;
            lblListHint.AutoSize = false;
            lblListHint.TextAlign = ContentAlignment.MiddleRight;
            lblListHint.Location = new Point(852 - 24 - 460, 12);
            lblListHint.Size = new Size(460, 20);
            listCard.Controls.Add(lblListHint);

            rowsHost = new Panel();
            rowsHost.BackColor = Theme.Card;
            rowsHost.Location = new Point(8, 34);
            rowsHost.Size = new Size(836, 302);
            rowsHost.AutoScroll = false;
            rowsHost.Paint += PaintRowsScroll;
            rowsHost.Resize += delegate { ApplyScroll(); };
            listCard.Controls.Add(rowsHost);
            Application.AddMessageFilter(new RowsWheel(this));

            // 过场 CG 卡片
            cgCard = new CardPanel();
            cgCard.Location = new Point(M, 478);
            cgCard.Size = new Size(852, 154);
            Controls.Add(cgCard);

            lblCgHeader = new Label();
            lblCgHeader.Text = "过场 CG 分支（可选，收益最大）";
            lblCgHeader.Font = Theme.FHeader;
            lblCgHeader.ForeColor = Theme.TextPri;
            lblCgHeader.BackColor = Theme.Card;
            lblCgHeader.AutoSize = false;
            lblCgHeader.Location = new Point(16, 8);
            lblCgHeader.Size = new Size(400, 20);
            cgCard.Controls.Add(lblCgHeader);

            radKeep = new RadioRow();
            radKeep.Title = "不删，保留「空」和「荧」两套过场动画（默认）";
            radKeep.Selected = true;
            radKeep.Location = new Point(6, 32);
            radKeep.Size = new Size(840, 28);
            radKeep.StateChanged += delegate { SelectOnly(radKeep); };
            cgCard.Controls.Add(radKeep);

            radDelGirl = new RadioRow();
            radDelGirl.Title = "我的主角是「空」（男）→ 删除「荧」分支过场动画";
            radDelGirl.Location = new Point(6, 60);
            radDelGirl.Size = new Size(840, 28);
            radDelGirl.StateChanged += delegate { SelectOnly(radDelGirl); };
            cgCard.Controls.Add(radDelGirl);

            radDelBoy = new RadioRow();
            radDelBoy.Title = "我的主角是「荧」（女）→ 删除「空」分支过场动画";
            radDelBoy.Location = new Point(6, 88);
            radDelBoy.Size = new Size(840, 28);
            radDelBoy.StateChanged += delegate { SelectOnly(radDelBoy); };
            cgCard.Controls.Add(radDelBoy);

            chkCommon = new SmallCheck();
            chkCommon.Text = "同时删除公共剧情动画（男/女主共用）";
            chkCommon.Location = new Point(6, 116);
            chkCommon.Size = new Size(840, 30);
            chkCommon.BackColor = Theme.Card;
            chkCommon.StateChanged += delegate { UpdateSummary(); };
            cgCard.Controls.Add(chkCommon);

            // 防重下占位卡片
            phCard = new CardPanel();
            phCard.Location = new Point(M, 642);
            phCard.Size = new Size(852, 56);
            Controls.Add(phCard);

            chkPlaceholder = new SmallCheck();
            chkPlaceholder.Text = "删除后自动建占位文件（防止启动/更新时重新下载，推荐）";
            chkPlaceholder.Checked = true;
            chkPlaceholder.BackColor = Theme.Card;
            chkPlaceholder.Location = new Point(10, 4);
            chkPlaceholder.Size = new Size(560, 28);
            chkPlaceholder.StateChanged += delegate { SavePrefs(); };
            phCard.Controls.Add(chkPlaceholder);

            lblPhStatus = new Label();
            lblPhStatus.Text = "当前没有占位文件";
            lblPhStatus.Font = Theme.FSmall;
            lblPhStatus.ForeColor = Theme.TextDim;
            lblPhStatus.BackColor = Theme.Card;
            lblPhStatus.AutoSize = false;
            lblPhStatus.AutoEllipsis = true;
            lblPhStatus.Location = new Point(28, 31);
            lblPhStatus.Size = new Size(610, 18);
            phCard.Controls.Add(lblPhStatus);

            btnRemovePlaceholders = new FlatButton();
            btnRemovePlaceholders.Text = "清除占位（回滚）";
            btnRemovePlaceholders.Size = new Size(146, 32);
            btnRemovePlaceholders.Radius = 10;
            btnRemovePlaceholders.Location = new Point(852 - 18 - 146, 12);
            btnRemovePlaceholders.Enabled = false;
            btnRemovePlaceholders.Click += delegate { RemovePlaceholders(); };
            phCard.Controls.Add(btnRemovePlaceholders);

            // 底部
            chkPreview = new SmallCheck();
            chkPreview.Text = "仅扫描预览，不实际删除（试运行）";
            chkPreview.Location = new Point(M, 722);
            chkPreview.Size = new Size(330, 40);
            Controls.Add(chkPreview);

            btnClean = new FlatButton();
            btnClean.Text = "开始清理";
            btnClean.Primary = true;
            btnClean.Radius = 14;
            btnClean.Size = new Size(176, 46);
            btnClean.Location = new Point(900 - M - 176, 720);
            btnClean.Click += delegate { StartCleanup(); };
            Controls.Add(btnClean);

            btnLog = new FlatButton();
            btnLog.Text = "打开日志";
            btnLog.Size = new Size(104, 42);
            btnLog.Location = new Point(900 - M - 176 - 12 - 104, 722);
            btnLog.Click += delegate { OpenLog(); };
            Controls.Add(btnLog);

            btnRescan = new FlatButton();
            btnRescan.Text = "重新扫描";
            btnRescan.Size = new Size(112, 42);
            btnRescan.Location = new Point(900 - M - 176 - 12 - 104 - 12 - 112, 722);
            btnRescan.Click += delegate { if (root != null) StartScan(); };
            Controls.Add(btnRescan);

            lblStatus = new Label();
            lblStatus.Font = Theme.FSmall;
            lblStatus.ForeColor = Theme.TextSec;
            lblStatus.BackColor = Theme.Bg;
            lblStatus.AutoSize = false;
            lblStatus.Location = new Point(M, 772);
            lblStatus.Size = new Size(852, 18);
            Controls.Add(lblStatus);
        }

        // 日志和配置的落脚点：优先 exe 同目录（绿色版），写不进去（装在 Program Files）就退到 LocalAppData
        static string AppDataDir()
        {
            return AppEnv.DataDir();
        }

        // 记住上次删的是哪一支；没记录时按现有文件推断（某支已经没了就继续删那支）
        string LoadChoice()
        {
            try
            {
                string f = Path.Combine(AppDataDir(), "原神瘦身.ini");
                if (!File.Exists(f)) return null;
                foreach (string line in File.ReadAllLines(f))
                {
                    string t = line.Trim();
                    if (t.StartsWith("gender=", StringComparison.OrdinalIgnoreCase))
                    {
                        string v = t.Substring(7).Trim();
                        if (v == "Girl" || v == "Boy") return v;
                    }
                }
            }
            catch { }
            return null;
        }

        void SaveChoice(string gender)
        {
            try
            {
                string f = Path.Combine(AppDataDir(), "原神瘦身.ini");
                File.WriteAllText(f, "gender=" + gender + "\r\nplaceholder=" + (chkPlaceholder.Checked ? "1" : "0") + "\r\n", new UTF8Encoding(false));
            }
            catch { }
        }

        bool LoadPlaceholderPref()
        {
            try
            {
                string f = Path.Combine(AppDataDir(), "原神瘦身.ini");
                if (!File.Exists(f)) return true;
                foreach (string line in File.ReadAllLines(f))
                {
                    string t = line.Trim();
                    if (t.StartsWith("placeholder=", StringComparison.OrdinalIgnoreCase))
                    {
                        string v = t.Substring(12).Trim();
                        if (v == "0") return false;
                        if (v == "1") return true;
                    }
                }
            }
            catch { }
            return true;
        }

        void SavePrefs()
        {
            string gender = "";
            if (radDelGirl.Selected) gender = "Girl";
            else if (radDelBoy.Selected) gender = "Boy";
            SaveChoice(gender);
        }

        void SelectOnly(RadioRow which)
        {
            radKeep.Selected = (which == radKeep);
            radDelGirl.Selected = (which == radDelGirl);
            radDelBoy.Selected = (which == radDelBoy);
            radKeep.Invalidate(); radDelGirl.Invalidate(); radDelBoy.Invalidate();
            SavePrefs();
            UpdateSummary();
        }

        void SetStatus(string s)
        {
            lblStatus.Text = s;
        }

        // ------------------------------------------------------ 定位 / 扫描
        void StartAutoDetect()
        {
            if (scanning) return;
            lblPath.Text = "正在定位原神目录…";
            Application.DoEvents();
            string f = Scanner.FindGameRoot();
            if (f != null) SetRoot(f);
            else
            {
                lblPath.Text = "未找到原神目录，请点「浏览…」选择";
                SetStatus("没有自动找到原神安装目录。");
            }
        }

        void Browse()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "请选择原神的 Genshin Impact Game 游戏目录";
                try { if (root != null) dlg.SelectedPath = root; } catch { }
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    string hit = Scanner.ResolveRoot(dlg.SelectedPath);
                    if (hit != null) SetRoot(hit);
                    else MessageBox.Show(this, "这个目录里没有找到原神游戏本体，请选择 Genshin Impact Game 文件夹（或它的上一级）。",
                        "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        void SetRoot(string p)
        {
            root = p;
            lblPath.Text = p;
            btnLaunch.Enabled = (p != null);
            Logger.Write("定位到原神目录: " + p);
            StartScan();
        }

        // 快捷启动：直接拉游戏本体 exe（不走启动器），配合防重下占位用
        void LaunchGame()
        {
            if (root == null)
            {
                MessageBox.Show(this, "还没有定位到原神目录。", "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (GameRunning())
            {
                MessageBox.Show(this, "检测到原神已经在运行了。", "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string exe = null;
            foreach (string n in new string[] { "YuanShen.exe", "GenshinImpact.exe", "Genshin Impact.exe" })
            {
                try
                {
                    string p = Path.Combine(root, n);
                    if (File.Exists(p)) { exe = p; break; }
                }
                catch { }
            }
            if (exe == null)
            {
                MessageBox.Show(this, "游戏目录里没有找到启动程序（YuanShen.exe / GenshinImpact.exe）。", "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exe;
                psi.WorkingDirectory = root;
                psi.UseShellExecute = true;
                Process.Start(psi);
                Logger.Write("快捷启动游戏: " + exe);
                SetStatus("已启动原神（直连 exe，不经过启动器），等待游戏启动…");
            }
            catch (Exception ex)
            {
                Logger.Write("快捷启动失败: " + ex.Message);
                MessageBox.Show(this, "启动失败：" + ex.Message + "\r\n可尝试关掉启动器或右键「以管理员身份运行」本程序。", "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void StartScan()
        {
            if (root == null || scanning) return;
            scanning = true;
            btnRescan.Enabled = false;
            SetStatus("正在扫描原神目录，请稍候…");
            rowsHost.Controls.Clear();
            rows.Clear();
            string r = root;
            Thread t = new Thread(delegate ()
            {
                ScanResult res = null;
                try { res = Scanner.Scan(r); } catch { }
                try { BeginInvoke(new Action(delegate () { ApplyScan(res); })); }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void ApplyScan(ScanResult res)
        {
            scanning = false;
            btnRescan.Enabled = true;

            if (res == null)
            {
                SetStatus("扫描失败，请尝试以管理员身份运行或重新选择目录。");
                return;
            }

            items = res.Items;
            dataDir = res.DataDir;
            lastBoyBytes = res.BoyBytes;
            lastGirlBytes = res.GirlBytes;
            lastCommonBytes = res.CommonBytes;
            chkCommon.Text = res.CommonBytes > 0
                ? ("同时删除公共剧情动画（男/女主共用，" + res.CommonFiles.Count + " 个，可省 " + Theme.Size(res.CommonBytes) + "）")
                : "同时删除公共剧情动画（男/女主共用，当前没有）";
            chkCommon.Enabled = res.CommonBytes > 0;
            chkCommon.Invalidate();
            scrollY = 0;
            rows.Clear();
            rowsHost.SuspendLayout();
            rowsHost.Controls.Clear();

            int index = 0;
            foreach (Item it in items)
            {
                CheckRow row = new CheckRow();
                row.Title = it.Title;
                row.Desc = it.Bytes > 0 ? it.Desc : it.Desc + "（无内容，计 0）";
                row.SizeText = Theme.Size(it.Bytes);
                row.Checked = it.DefaultChecked;
                row.Location = new Point(0, index * RowH);
                row.Size = new Size(rowsHost.ClientSize.Width - 10, RowH);
                row.Tag = it;
                row.StateChanged += delegate { UpdateSummary(); };
                rowsHost.Controls.Add(row);
                rows.Add(row);
                index++;
            }
            rowsHost.ResumeLayout();
            ApplyScroll();

            radDelGirl.Title = "我的主角是「空」（男）→ 删除「荧」分支过场动画";
            radDelGirl.SizeText = "可省 " + Theme.Size(res.GirlBytes);
            radDelBoy.Title = "我的主角是「荧」（女）→ 删除「空」分支过场动画";
            radDelBoy.SizeText = "可省 " + Theme.Size(res.BoyBytes);
            bool hasVideo = res.BoyBytes > 0 || res.GirlBytes > 0;
            radDelGirl.Enabled = hasVideo;
            radDelBoy.Enabled = hasVideo;
            radDelGirl.Invalidate();
            radDelBoy.Invalidate();

            string branch = LoadChoice();
            if (!hasVideo) branch = null;
            // 选的那一侧已经没东西了（比如刚删过），就别继续勾着，回到「不删」
            if (branch == "Girl" && res.GirlBytes == 0) branch = null;
            if (branch == "Boy" && res.BoyBytes == 0) branch = null;
            if (branch == "Girl") SelectOnly(radDelGirl);
            else if (branch == "Boy") SelectOnly(radDelBoy);
            else SelectOnly(radKeep);

            bool hasPh = res.PlaceholderCount > 0;
            lblPhStatus.Text = hasPh
                ? string.Format("当前占位 {0} 个 · 逻辑 {1} · 实际占 0 字节（只是空壳，不会恢复已删视频）", res.PlaceholderCount, Theme.Size(res.PlaceholderBytes))
                : "当前没有占位文件";
            btnRemovePlaceholders.Enabled = hasPh;
            UpdateSummary();
            string st = string.Format("扫描完成：{0} · 共 {1} 个可清理项。", res.ClientName, items.Count);
            if (!string.IsNullOrEmpty(res.SafetyNote)) st += "  安全检查：" + res.SafetyNote;
            SetStatus(st);
            Logger.Write("扫描结果：" + st);
        }

        void UpdateSummary()
        {
            if (items == null) return;
            int count = 0;
            long total = 0;
            foreach (CheckRow r in rows)
            {
                if (r.Checked)
                {
                    Item it = r.Tag as Item;
                    if (it != null) { total += it.Bytes; count++; }
                }
            }
            if (radDelGirl.Selected) { total += lastGirlBytes; count++; }
            else if (radDelBoy.Selected) { total += lastBoyBytes; count++; }
            if (chkCommon.Checked && lastCommonBytes > 0) { total += lastCommonBytes; count++; }
            string left = string.Format("已选 {0} 项 · 预计释放 {1}", count, Theme.Size(total));
            SetStatus(left);
        }

        long lastBoyBytes = 0;
        long lastGirlBytes = 0;

        // ------------------------------------------------------ 清理
        bool GameRunning()
        {
            string[] names = new string[] { "YuanShen", "GenshinImpact", "GenshinImpact_Data" };
            foreach (string n in names)
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(n))
                    {
                        try
                        {
                            // 只认有主窗口的进程：游戏退出后偶尔会残留无窗口的僵尸进程，不能因此拦住清理
                            if (p.MainWindowHandle != IntPtr.Zero) return true;
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return false;
        }

        void StartCleanup()
        {
            if (root == null) { MessageBox.Show(this, "还没有定位到原神目录。", "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (GameRunning()) { MessageBox.Show(this, "检测到原神正在运行，请先退出游戏再清理。", "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            List<Item> chosen = new List<Item>();
            foreach (CheckRow r in rows) if (r.Checked) { Item it = r.Tag as Item; if (it != null && it.Targets.Count > 0) chosen.Add(it); }
            string gender = null;
            if (radDelGirl.Selected) gender = "Girl";
            else if (radDelBoy.Selected) gender = "Boy";
            bool delCommon = chkCommon.Checked && lastCommonBytes > 0;

            if (chosen.Count == 0 && gender == null && !delCommon)
            {
                MessageBox.Show(this, "没有勾选任何清理项。", "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            long total = 0;
            StringBuilder sb = new StringBuilder();
            foreach (Item it in chosen)
            {
                total += it.Bytes;
                sb.AppendLine("· " + it.Title + "  " + Theme.Size(it.Bytes));
            }
            if (gender == "Girl") { total += lastGirlBytes; sb.AppendLine("· 删除「荧」分支过场 CG  " + Theme.Size(lastGirlBytes)); }
            else if (gender == "Boy") { total += lastBoyBytes; sb.AppendLine("· 删除「空」分支过场 CG  " + Theme.Size(lastBoyBytes)); }
            if (delCommon) { total += lastCommonBytes; sb.AppendLine("· 删除公共剧情动画  " + Theme.Size(lastCommonBytes)); }

            if (chkPreview.Checked)
            {
                using (ConfirmDialog d = new ConfirmDialog("试运行预览（不会删除任何文件）",
                    "将要删除的内容如下：\r\n" + sb.ToString() + "\r\n合计 " + Theme.Size(total) + "。", "知道了", false))
                { d.ShowDialog(this); }
                return;
            }

            using (ConfirmDialog d = new ConfirmDialog("确认清理",
                "即将清理以下内容，合计 " + Theme.Size(total) + "：\r\n\r\n" + sb.ToString() +
                "\r\n资源块类项目会先移入「_原神瘦身隔离区」，可以原样搬回；\r\n其余项目直接删除、不进回收站，误删只能靠启动器「修复游戏」重新下载。\r\n是否继续？",
                "继续清理", true))
            {
                if (d.ShowDialog(this) != DialogResult.OK || !d.Accepted) return;
            }

            btnClean.Enabled = false;
            btnClean.Busy = true;
            Application.DoEvents();
            SavePrefs();
            Logger.Write("开始清理，目录: " + root);

            long freed = 0;
            int fails = 0;
            string quarantineDir = null;
            List<string> deletedFiles = new List<string>();

            foreach (Item it in chosen)
            {
                SetStatus("正在清理：" + it.Title);
                Application.DoEvents();
                // 按目标路径判断：资源块一律先移进隔离区（可回退），其余才直删
                string mainBlocks = Path.Combine(dataDir, @"StreamingAssets\AssetBundles\blocks");
                string persistBlocks = Path.Combine(dataDir, @"Persistent\AssetBundles");
                List<string> qMain = new List<string>(), qPersist = new List<string>(), direct = new List<string>();
                foreach (string t in it.Targets)
                {
                    string full = t;
                    try { full = Path.GetFullPath(t); } catch { }
                    if (full.StartsWith(mainBlocks, StringComparison.OrdinalIgnoreCase)) qMain.Add(t);
                    else if (full.StartsWith(persistBlocks, StringComparison.OrdinalIgnoreCase)) qPersist.Add(t);
                    else direct.Add(t);
                }
                if (qMain.Count > 0 || qPersist.Count > 0)
                {
                    if (quarantineDir == null)
                    {
                        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                        quarantineDir = Path.Combine(root, @"_原神瘦身隔离区\" + stamp);
                        try { Directory.CreateDirectory(quarantineDir); }
                        catch { quarantineDir = null; }
                    }
                    if (quarantineDir != null)
                    {
                        int qf = 0;
                        long qGot = 0;
                        if (qMain.Count > 0) qGot += Cleaner.QuarantineFiles(qMain, mainBlocks, quarantineDir, out qf);
                        int qf2 = 0;
                        if (qPersist.Count > 0) qGot += Cleaner.QuarantineFiles(qPersist, persistBlocks, quarantineDir, out qf2);
                        freed += qGot; fails += qf + qf2;
                        Logger.Write(string.Format("{0}: 移入隔离区 {1}，失败 {2} 个 → {3}", it.Title, Theme.Size(qGot), qf + qf2, quarantineDir));
                    }
                }
                if (direct.Count > 0)
                {
                    List<string> before = Cleaner.CollectFiles(direct);
                    int f = 0;
                    long got = Cleaner.DeletePaths(direct, out f, delegate (string n) { });
                    foreach (string df in before)
                    {
                        try { if (!File.Exists(df)) deletedFiles.Add(df); } catch { }
                    }
                    freed += got; fails += f;
                    Logger.Write(string.Format("{0}: 释放 {1}，失败 {2} 项", it.Title, Theme.Size(got), f));
                }
            }

            if (gender != null)
            {
                SetStatus("正在清理：过场 CG");
                Application.DoEvents();
                List<string> files = new List<string>();
                // 重新从磁盘收集，保证与实际状态一致（StreamingAssets + Persistent 两层）
                foreach (string vdir in Scanner.VideoDirs(dataDir))
                {
                    try
                    {
                        if (!Directory.Exists(vdir)) continue;
                        string suffix = (gender == "Girl") ? "Girl.usm" : "Boy.usm";
                        foreach (string vf in Directory.GetFiles(vdir, "*.usm"))
                            if (vf.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) files.Add(vf);
                    }
                    catch { }
                }
                int vfails = 0;
                long got = Cleaner.DeletePaths(files, out vfails, delegate (string n) { });
                foreach (string df in files) { try { if (!File.Exists(df)) deletedFiles.Add(df); } catch { } }
                freed += got; fails += vfails;
                Logger.Write(string.Format("过场CG({0}): 释放 {1}，失败 {2} 个", gender, Theme.Size(got), vfails));
            }

            if (delCommon)
            {
                SetStatus("正在清理：公共剧情动画");
                Application.DoEvents();
                List<string> files = new List<string>();
                foreach (string vdir in Scanner.VideoDirs(dataDir))
                {
                    try
                    {
                        if (!Directory.Exists(vdir)) continue;
                        foreach (string vf in Directory.GetFiles(vdir, "Cs_*.usm"))
                        {
                            string fn = Path.GetFileName(vf);
                            if (fn.EndsWith("_Boy.usm", StringComparison.OrdinalIgnoreCase)) continue;
                            if (fn.EndsWith("_Girl.usm", StringComparison.OrdinalIgnoreCase)) continue;
                            files.Add(vf);
                        }
                    }
                    catch { }
                }
                int vfails = 0;
                long got = Cleaner.DeletePaths(files, out vfails, delegate (string n) { });
                foreach (string df in files) { try { if (!File.Exists(df)) deletedFiles.Add(df); } catch { } }
                freed += got; fails += vfails;
                Logger.Write(string.Format("公共剧情动画: 释放 {0}，失败 {1} 个", Theme.Size(got), vfails));
            }

            Placeholders.MakeResult phr = null;
            if (chkPlaceholder.Checked && deletedFiles.Count > 0)
            {
                SetStatus("正在创建防重下占位…");
                Application.DoEvents();
                phr = Placeholders.CreateForDeleted(dataDir, deletedFiles);
                Logger.Write(string.Format("防重下占位: 新建 {0} 个，逻辑 {1}，实际 0 字节，失败 {2}，不在清单内跳过 {3}",
                    phr.Created, Theme.Size(phr.LogicalBytes), phr.Failed, phr.Skipped));
            }

            Logger.Write(string.Format("清理结束，共释放 {0}，失败 {1} 项", Theme.Size(freed), fails));

            btnClean.Busy = false;
            btnClean.Enabled = true;

            StartScan();

            string msg = "清理完成，共释放 " + Theme.Size(freed) + "。";
            if (phr != null && phr.Created > 0)
                msg += "\r\n\r\n已为 " + phr.Created + " 个被删文件创建防重下占位（逻辑 " + Theme.Size(phr.LogicalBytes) + "，实际占 0 字节）。\r\n游戏启动 / 更新校验时会认为这些文件还在，不会再重新下载。";
            if (phr != null && phr.Failed > 0) msg += "\r\n有 " + phr.Failed + " 个占位创建失败（可在日志中查看）。";
            if (phr != null && phr.Created > 0)
                msg += "\r\n想退回“纯删除”状态，点主界面的「清除占位（回滚）」即可（不会恢复已删视频）。";
            if (fails > 0) msg += "\r\n有 " + fails + " 个文件/目录删除失败（可能被占用），可关掉启动器后重试。";
            if (quarantineDir != null) msg += "\r\n\r\n残留/缓存块已移入隔离区：\r\n" + quarantineDir;
            int missRes = 0, totalRes = 0;
            if (dataDir != null)
            {
                missRes = Scanner.CountMissingResBlocks(Path.Combine(dataDir, "StreamingAssets"), Path.Combine(dataDir, "Persistent"), out totalRes);
                Logger.Write(string.Format("资源自检：清单资源块 {0} 个，本地缺失 {1} 个", totalRes, missRes));
            }
            if (missRes > 0)
                msg += "\r\n\r\n资源自检：清单点名的 " + totalRes + " 个资源块里，本地缺 " + missRes + " 个。\r\n若游戏内出现界面「加载失败」，请用启动器「修复游戏」补回。";
            msg += "\r\n\r\n日志：" + (Logger.Path == null ? "未生成" : Logger.Path);
            using (ConfirmDialog d = new ConfirmDialog("清理结果", msg, "知道了", false)) { d.ShowDialog(this); }

            if (quarantineDir != null && Directory.Exists(quarantineDir))
            {
                DialogResult q = MessageBox.Show(this,
                    "残留块已移到隔离区，没有真正删除。\r\n建议先启动一次游戏确认能正常进入，再清空隔离区。\r\n\r\n现在就清空吗？（选“否”可以先留着）",
                    "隔离区", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (q == DialogResult.Yes)
                {
                    int pf = 0;
                    long purged = Cleaner.PurgeDir(quarantineDir, out pf);
                    Logger.Write(string.Format("清空隔离区 {0}，失败 {1} 项", Theme.Size(purged), pf));
                    MessageBox.Show(this, "隔离区已清空。", "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        void OpenLog()
        {
            if (Logger.Path != null && File.Exists(Logger.Path))
            {
                try { Process.Start("notepad.exe", "\"" + Logger.Path + "\""); }
                catch { }
            }
            else
            {
                MessageBox.Show(this, "本次还没有产生日志（还没执行过清理）。", "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        void RemovePlaceholders()
        {
            if (root == null || dataDir == null) return;
            if (GameRunning()) { MessageBox.Show(this, "检测到原神正在运行，请先退出游戏再操作。", "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            long logical = 0;
            int cnt = 0;
            try { cnt = Placeholders.Scan(dataDir, out logical); } catch { }
            if (cnt == 0)
            {
                MessageBox.Show(this, "当前没有发现占位文件。", "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (ConfirmDialog d = new ConfirmDialog("清除占位文件（回滚）",
                "将删除 " + cnt + " 个占位文件（逻辑 " + Theme.Size(logical) + "，实际占 0 字节）。\r\n\r\n" +
                "注意：这只删除“空壳”，不会恢复已删的视频/语音；\r\n清除后下次启动游戏或更新时会重新下载缺失文件。\r\n是否继续？",
                "清除占位", true))
            {
                if (d.ShowDialog(this) != DialogResult.OK || !d.Accepted) return;
            }
            btnRemovePlaceholders.Enabled = false;
            Application.DoEvents();
            Placeholders.RemoveResult rr = Placeholders.RemoveAll(dataDir);
            Logger.Write(string.Format("清除占位: 删除 {0} 个，跳过非占位 {1} 个，失败 {2} 个", rr.Removed, rr.Skipped, rr.Failed));
            StartScan();
            string msg = "已清除占位文件 " + rr.Removed + " 个。";
            if (rr.Skipped > 0) msg += "\r\n跳过 " + rr.Skipped + " 个非占位文件（真实文件，未动）。";
            if (rr.Failed > 0) msg += "\r\n有 " + rr.Failed + " 个删除失败，可退出游戏/启动器后重试。";
            using (ConfirmDialog d = new ConfirmDialog("清除结果", msg, "知道了", false)) { d.ShowDialog(this); }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Logger.Init(AppDataDir());
        }
    }

    static class Program
    {
        static void SelfTest(string rootOverride)
        {
            string r = rootOverride;
            if (string.IsNullOrEmpty(r)) r = Scanner.FindGameRoot();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("root=" + (r == null ? "(未定位到)" : r));
            if (r != null)
            {
                ScanResult res = Scanner.Scan(r);
                sb.AppendLine("client=" + res.ClientName);
                sb.AppendLine("dataDir=" + res.DataDir);
                sb.AppendLine("safety=" + res.SafetyNote);
                sb.AppendLine("items=" + res.Items.Count);
                foreach (Item it in res.Items)
                    sb.AppendLine(string.Format("  {0} | {1} | {2} | {3} 个", it.Key, it.Title, Theme.Size(it.Bytes), it.Count));
                sb.AppendLine("boy=" + Theme.Size(res.BoyBytes) + " girl=" + Theme.Size(res.GirlBytes)
                    + " common=" + Theme.Size(res.CommonBytes) + "/" + res.CommonFiles.Count + " 个");
                sb.AppendLine("placeholders=" + res.PlaceholderCount + " 个 / 逻辑 " + Theme.Size(res.PlaceholderBytes));
                if (!string.IsNullOrEmpty(res.DataDir))
                {
                    string sa = Path.Combine(res.DataDir, "StreamingAssets");
                    string per = Path.Combine(res.DataDir, "Persistent");
                    int tot = 0;
                    int miss = Scanner.CountMissingResBlocks(sa, per, out tot);
                    sb.AppendLine(string.Format("resBlocks={0} missing={1}", tot, miss));
                    long qb; int qc; string qn;
                    List<string> q = new List<string>();
                    bool qok = Scanner.GetStalePersistFiles(sa, per, q, out qb, out qc, out qn);
                    sb.AppendLine("staleCache=" + (qok ? (qc + " 个 / " + Theme.Size(qb) + " | " + qn) : qn));
                }
            }
            string outp = Path.Combine(Path.GetTempPath(), "gs_selftest.txt");
            File.WriteAllText(outp, sb.ToString(), new UTF8Encoding(false));
        }

        static void PhTest()
        {
            StringBuilder sb = new StringBuilder();
            string tmp = Path.Combine(Path.GetTempPath(), "gs_phtest_" + DateTime.Now.Ticks);
            try
            {
                string dataDir = Path.Combine(tmp, "data");
                string sa = Path.Combine(dataDir, "StreamingAssets");
                string per = Path.Combine(dataDir, "Persistent");
                Directory.CreateDirectory(sa);
                Directory.CreateDirectory(per);
                File.WriteAllText(Path.Combine(sa, "res_versions_streaming"),
                    "{\"remoteName\":\"StandaloneWindows64/test_a.usm\",\"md5\":\"x\",\"fileSize\":123456789}\n" +
                    "{\"remoteName\":\"BeyondUGC/test_b.pck\",\"md5\":\"x\",\"fileSize\":4567890}\n", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(per, "res_versions_persist"),
                    "{\"remoteName\":\"StandaloneWindows64/test_p.usm\",\"md5\":\"x\",\"fileSize\":22222222}\n" +
                    "{\"remoteName\":\"BeyondUGC/test_p.pck\",\"md5\":\"x\",\"fileSize\":3333333}\n", new UTF8Encoding(false));
                string usm = Path.Combine(sa, @"VideoAssets\StandaloneWindows64\test_a.usm");
                string pck = Path.Combine(sa, @"AudioAssets\BeyondUGC\test_b.pck");
                string pUsm = Path.Combine(per, @"VideoAssets\StandaloneWindows64\test_p.usm");
                string pPck = Path.Combine(per, @"AudioAssets\BeyondUGC\test_p.pck");
                Placeholders.MakeResult mr = Placeholders.CreateForDeleted(dataDir, new List<string> { usm, pck, pUsm, pPck, Path.Combine(tmp, "not_in_manifest.txt") });
                sb.AppendLine(string.Format("created={0} failed={1} skipped={2} logical={3}", mr.Created, mr.Failed, mr.Skipped, mr.LogicalBytes));
                long lb; int sc = Placeholders.Scan(dataDir, out lb);
                sb.AppendLine(string.Format("scan={0} logical={1}", sc, lb));
                sb.AppendLine(string.Format("usmSparse={0} usmLen={1} usmReal={2}", Placeholders.IsSparse(usm), new FileInfo(usm).Length, Placeholders.RealSize(usm)));
                sb.AppendLine(string.Format("pckSparse={0} pckLen={1} pckReal={2}", Placeholders.IsSparse(pck), new FileInfo(pck).Length, Placeholders.RealSize(pck)));
                sb.AppendLine(string.Format("pUsmSparse={0} pUsmLen={1} pUsmReal={2}", Placeholders.IsSparse(pUsm), new FileInfo(pUsm).Length, Placeholders.RealSize(pUsm)));
                sb.AppendLine(string.Format("pPckSparse={0} pPckLen={1} pPckReal={2}", Placeholders.IsSparse(pPck), new FileInfo(pPck).Length, Placeholders.RealSize(pPck)));
                string real = Path.Combine(sa, @"VideoAssets\StandaloneWindows64\real.usm");
                File.WriteAllBytes(real, new byte[10]);
                Placeholders.RemoveResult rr = Placeholders.RemoveAll(dataDir);
                sb.AppendLine(string.Format("removed={0} skipped={1} failed={2}", rr.Removed, rr.Skipped, rr.Failed));
                sb.AppendLine(string.Format("usmExistsAfter={0} pckExistsAfter={1} pUsmExistsAfter={2} pPckExistsAfter={3} realStillExists={4}", File.Exists(usm), File.Exists(pck), File.Exists(pUsm), File.Exists(pPck), File.Exists(real)));
            }
            catch (Exception ex) { sb.AppendLine("ERR " + ex); }
            finally { try { Directory.Delete(tmp, true); } catch { } }
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "gs_phtest.txt"), sb.ToString(), new UTF8Encoding(false));
        }

        [STAThread]
        static void Main()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (args.Length > 1 && args[1] == "--selftest")
            {
                SelfTest(args.Length > 2 ? args[2] : null);
                return;
            }
            if (args.Length > 1 && args[1] == "--phtest")
            {
                PhTest();
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                MessageBox.Show("程序出错：\r\n" + ex.Message, "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
