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
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]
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
                            if (IsGameRoot(sub2)) return sub2;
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
                                        && s.IndexOf("Genshin", StringComparison.OrdinalIgnoreCase) < 0) continue;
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
                    if (di.DriveType != DriveType.Fixed || !di.IsReady) continue;
                    string r = di.RootDirectory.FullName;
                    Add(cands, Path.Combine(r, @"miHoYo Launcher\games\Genshin Impact Game"));
                    Add(cands, Path.Combine(r, @"games\Genshin Impact Game"));
                    Add(cands, Path.Combine(r, "Genshin Impact Game"));
                    Add(cands, Path.Combine(r, @"Genshin Impact\Genshin Impact Game"));
                    Add(cands, Path.Combine(r, @"Program Files\Genshin Impact\Genshin Impact Game"));
                }
            }
            catch { }

            foreach (string c in cands) if (IsGameRoot(c)) return c;

            // 兜底：固定盘 3 层目录内找 Genshin Impact Game
            try
            {
                foreach (DriveInfo di in DriveInfo.GetDrives())
                {
                    if (di.DriveType != DriveType.Fixed || !di.IsReady) continue;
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
            if (depth > 4) return null;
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
                    bytes = new FileInfo(path).Length; count = 1; return;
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
                            try { bytes += new FileInfo(f).Length; count++; } catch { }
                        }
                        foreach (string s in Directory.GetDirectories(d)) stack.Push(s);
                    }
                    catch { }
                }
            }
            catch { }
        }

        // 判定“清单外的残留块”。宁可判不出，不许判错：任何一步异常都返回 false，由上层跳过该项。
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
            Regex re = new Regex("\"remoteName\"\\s*:\\s*\"([^\"]+)\"");
            int resFiles = 0, dataFiles = 0;
            foreach (string m in manifests)
            {
                int got = 0;
                string nm = Path.GetFileName(m).ToLowerInvariant();
                bool mustParse = nm.Contains("versions");
                try
                {
                    using (FileStream fs = new FileStream(m, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                    {
                        string line;
                        while ((line = sr.ReadLine()) != null)
                        {
                            Match mm = re.Match(line);
                            if (mm.Success) { known.Add(mm.Groups[1].Value); got++; }
                        }
                    }
                }
                catch
                {
                    if (mustParse) { note = "清单读取失败（" + Path.GetFileName(m) + "），已跳过残留块清理"; return false; }
                    continue;
                }
                if (got == 0)
                {
                    // 非 versions 类清单（catalog / manifest 等）格式不同，解析不出就忽略，不影响判定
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
                    try { bytes += new FileInfo(f).Length; } catch { }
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

            // 1 旧版本残留资源块（先做全清单交叉校验，校验不过就不显示这一项）
            List<string> orphans = new List<string>();
            long ob; int oc; string onote;
            bool orphanSafe = Scanner.GetOrphanBlocks(sa, per, orphans, out ob, out oc, out onote);
            res.SafetyNote = onote;
            if (orphanSafe && ob > 0)
            {
                Item it = new Item();
                it.Key = "orphan"; it.Title = "旧版本残留资源块";
                it.Desc = string.Format("{0} 个 .blk，所有清单都不再引用；删除时先移入隔离区，可回退", oc);
                it.Bytes = ob; it.Count = oc; it.DefaultChecked = true;
                it.Targets.AddRange(orphans);
                res.Items.Add(it);
            }

            // 2 更新下载缓存块
            string persist = Path.Combine(per, "AssetBundles");
            long pb; int pc;
            Measure(persist, out pb, out pc);
            if (pb > 0)
            {
                Item it = new Item();
                it.Key = "persist"; it.Title = "更新下载缓存块";
                it.Desc = "历次更新下载的临时块，删后不影响游玩，下次更新可能重下少量数据";
                it.Bytes = pb; it.Count = pc; it.DefaultChecked = true;
                it.Targets.Add(persist);
                res.Items.Add(it);
            }

            // 3 UGC 编辑器资源
            string beyond = Path.Combine(root, @"BeyondAssets\BeyondAssistEditor");
            long bb; int bc;
            Measure(beyond, out bb, out bc);
            if (bb > 0)
            {
                Item it = new Item();
                it.Key = "beyond"; it.Title = "千星奇域 UGC 编辑器资源";
                it.Desc = "不玩「千星奇域」创作模式可以删，进该模式时可能重新下载";
                it.Bytes = bb; it.Count = bc; it.DefaultChecked = true;
                it.Targets.Add(beyond);
                res.Items.Add(it);
            }

            // 4 旧版网页缓存（保留最新一个）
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
                        List<string> olds = new List<string>();
                        for (int i = 1; i < ordered.Length; i++)
                        {
                            long b; int c;
                            Measure(ordered[i].FullName, out b, out c);
                            sum += b; cnt += c;
                            olds.Add(ordered[i].FullName);
                        }
                        if (sum > 0)
                        {
                            Item it = new Item();
                            it.Key = "webcache"; it.Title = "启动器旧版网页缓存";
                            it.Desc = string.Format("保留当前版本，删除旧版本目录（{0} 个）", olds.Count);
                            it.Bytes = sum; it.Count = cnt; it.DefaultChecked = true;
                            it.Targets.AddRange(olds);
                            res.Items.Add(it);
                        }
                    }
                }
            }
            catch { }

            // 5 VC 运行库安装包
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
                        Item it = new Item();
                        it.Key = "vcredist"; it.Title = "VC++ 运行库安装包";
                        it.Desc = "系统里已装好运行库，这个安装包只是备份文件";
                        it.Bytes = vb; it.Count = 1; it.DefaultChecked = true;
                        it.Targets.Add(vc);
                        res.Items.Add(it);
                    }
                }
            }
            catch { }

            // 6 游戏截图
            string shot = Path.Combine(root, "ScreenShot");
            long sb; int sc;
            Measure(shot, out sb, out sc);
            if (sb > 0)
            {
                Item it = new Item();
                it.Key = "shot"; it.Title = "游戏截图（你自己的文件）";
                it.Desc = string.Format("{0} 张图片，删了不可恢复，建议先自己看一眼", sc);
                it.Bytes = sb; it.Count = sc; it.DefaultChecked = false;
                it.Targets.Add(shot);
                res.Items.Add(it);
            }

            // 7 UGC 语音音效
            string ugc = Path.Combine(sa, @"AudioAssets\BeyondUGC");
            long ub; int uc;
            Measure(ugc, out ub, out uc);
            if (ub > 0)
            {
                Item it = new Item();
                it.Key = "ugcaudio"; it.Title = "千星奇域 UGC 语音音效";
                it.Desc = "不玩 UGC 模式可删，该模式内会没声音或重新下载";
                it.Bytes = ub; it.Count = uc; it.DefaultChecked = false;
                it.Targets.Add(ugc);
                res.Items.Add(it);
            }

            // 8 音游活动音频
            string mg = Path.Combine(sa, @"AudioAssets\MusicGame");
            long mb; int mc;
            Measure(mg, out mb, out mc);
            if (mb > 0)
            {
                Item it = new Item();
                it.Key = "musicgame"; it.Title = "音游活动专用音频";
                it.Desc = "只影响音游小游戏活动，相关活动内会没声音";
                it.Bytes = mb; it.Count = mc; it.DefaultChecked = false;
                it.Targets.Add(mg);
                res.Items.Add(it);
            }

            // 过场 CG 分支
            string vdir = Path.Combine(sa, @"VideoAssets\StandaloneWindows64");
            try
            {
                if (Directory.Exists(vdir))
                {
                    foreach (string f in Directory.GetFiles(vdir, "*.usm"))
                    {
                        string name = Path.GetFileName(f);
                        long len = 0;
                        try { len = new FileInfo(f).Length; } catch { }
                        if (name.EndsWith("Boy.usm", StringComparison.OrdinalIgnoreCase))
                        { res.BoyFiles.Add(f); res.BoyBytes += len; }
                        else if (name.EndsWith("Girl.usm", StringComparison.OrdinalIgnoreCase))
                        { res.GirlFiles.Add(f); res.GirlBytes += len; }
                    }
                }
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
                if (File.Exists(path)) { bytes = new FileInfo(path).Length; return; }
                if (!Directory.Exists(path)) return;
                Stack<string> st = new Stack<string>();
                st.Push(path);
                while (st.Count > 0)
                {
                    string d = st.Pop();
                    try
                    {
                        foreach (string f in Directory.GetFiles(d)) { try { bytes += new FileInfo(f).Length; } catch { } }
                        foreach (string s in Directory.GetDirectories(d)) st.Push(s);
                    }
                    catch { }
                }
            }
            catch { }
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
                    long len = 0; try { len = new FileInfo(f).Length; } catch { }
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
            g.Clear(Theme.Bg);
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
        FlatButton btnDetect, btnBrowse;

        CardPanel listCard;
        Label lblListHeader, lblListHint;
        Panel rowsHost;

        CardPanel cgCard;
        Label lblCgHeader;
        RadioRow radKeep, radDelGirl, radDelBoy;

        SmallCheck chkPreview;
        FlatButton btnClean, btnRescan, btnLog;
        Label lblStatus;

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
            lblPath.Size = new Size(560, 20);
            pathCard.Controls.Add(lblPath);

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
            listCard.Size = new Size(852, 452);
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
            rowsHost.Size = new Size(836, 404);
            rowsHost.AutoScroll = true;
            listCard.Controls.Add(rowsHost);

            // 过场 CG 卡片
            cgCard = new CardPanel();
            cgCard.Location = new Point(M, 590);
            cgCard.Size = new Size(852, 120);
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
                File.WriteAllText(f, "gender=" + gender + "\r\n", new UTF8Encoding(false));
            }
            catch { }
        }

        void SelectOnly(RadioRow which)
        {
            radKeep.Selected = (which == radKeep);
            radDelGirl.Selected = (which == radDelGirl);
            radDelBoy.Selected = (which == radDelBoy);
            radKeep.Invalidate(); radDelGirl.Invalidate(); radDelBoy.Invalidate();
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
            Logger.Write("定位到原神目录: " + p);
            StartScan();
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
            rows.Clear();
            rowsHost.SuspendLayout();
            rowsHost.Controls.Clear();

            int index = 0;
            foreach (Item it in items)
            {
                CheckRow row = new CheckRow();
                row.Title = it.Title;
                row.Desc = it.Desc;
                row.SizeText = Theme.Size(it.Bytes);
                row.Checked = it.DefaultChecked;
                row.Location = new Point(0, index * RowH);
                row.Size = new Size(rowsHost.ClientSize.Width - 2, RowH);
                row.Tag = it;
                row.StateChanged += delegate { UpdateSummary(); };
                rowsHost.Controls.Add(row);
                rows.Add(row);
                index++;
            }
            rowsHost.ResumeLayout();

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
            if (branch == null)
            {
                if (res.GirlBytes == 0 && res.BoyBytes > 0) branch = "Girl";
                else if (res.BoyBytes == 0 && res.GirlBytes > 0) branch = "Boy";
            }
            if (!hasVideo) branch = null;
            if (branch == "Girl") SelectOnly(radDelGirl);
            else if (branch == "Boy") SelectOnly(radDelBoy);
            else SelectOnly(radKeep);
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
                try { Process[] ps = Process.GetProcessesByName(n); if (ps.Length > 0) return true; }
                catch { }
            }
            return false;
        }

        void StartCleanup()
        {
            if (root == null) { MessageBox.Show(this, "还没有定位到原神目录。", "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (GameRunning()) { MessageBox.Show(this, "检测到原神正在运行，请先退出游戏再清理。", "原神瘦身", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            List<Item> chosen = new List<Item>();
            foreach (CheckRow r in rows) if (r.Checked) { Item it = r.Tag as Item; if (it != null) chosen.Add(it); }
            string gender = null;
            if (radDelGirl.Selected) gender = "Girl";
            else if (radDelBoy.Selected) gender = "Boy";

            if (chosen.Count == 0 && gender == null)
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

            if (chkPreview.Checked)
            {
                using (ConfirmDialog d = new ConfirmDialog("试运行预览（不会删除任何文件）",
                    "将要删除的内容如下：\r\n" + sb.ToString() + "\r\n合计 " + Theme.Size(total) + "。", "知道了", false))
                { d.ShowDialog(this); }
                return;
            }

            using (ConfirmDialog d = new ConfirmDialog("确认清理",
                "即将删除以下内容，合计 " + Theme.Size(total) + "：\r\n\r\n" + sb.ToString() + "\r\n删除不进回收站，误删只能靠启动器重新下载。是否继续？",
                "继续清理", true))
            {
                if (d.ShowDialog(this) != DialogResult.OK || !d.Accepted) return;
            }

            btnClean.Enabled = false;
            btnClean.Busy = true;
            Application.DoEvents();
            Logger.Write("开始清理，目录: " + root);

            long freed = 0;
            int fails = 0;
            string quarantineDir = null;

            foreach (Item it in chosen)
            {
                SetStatus("正在清理：" + it.Title);
                Application.DoEvents();
                if (it.Key == "orphan")
                {
                    // 残留块不直删：先移进隔离区，游戏能正常进再清空
                    string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    quarantineDir = Path.Combine(root, @"_原神瘦身隔离区\" + stamp);
                    try { Directory.CreateDirectory(quarantineDir); }
                    catch { quarantineDir = null; }
                    if (quarantineDir != null)
                    {
                        int qf = 0;
                        string blockRoot = Path.Combine(dataDir, @"StreamingAssets\AssetBundles\blocks");
                        long qGot = Cleaner.QuarantineFiles(it.Targets, blockRoot, quarantineDir, out qf);
                        freed += qGot; fails += qf;
                        Logger.Write(string.Format("残留资源块: 移入隔离区 {0}，失败 {1} 个 → {2}", Theme.Size(qGot), qf, quarantineDir));
                        continue;
                    }
                }
                int f = 0;
                long got = Cleaner.DeletePaths(it.Targets, out f, delegate (string n) { });
                freed += got; fails += f;
                Logger.Write(string.Format("{0}: 释放 {1}，失败 {2} 项", it.Title, Theme.Size(got), f));
            }

            if (gender != null)
            {
                SetStatus("正在清理：过场 CG");
                Application.DoEvents();
                List<string> files = new List<string>();
                // 重新从磁盘收集，保证与实际状态一致
                string vdir = dataDir == null ? null : Path.Combine(dataDir, @"StreamingAssets\VideoAssets\StandaloneWindows64");
                try
                {
                    if (vdir != null && Directory.Exists(vdir))
                    {
                        string suffix = (gender == "Girl") ? "Girl.usm" : "Boy.usm";
                        foreach (string vf in Directory.GetFiles(vdir, "*.usm"))
                            if (vf.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) files.Add(vf);
                    }
                }
                catch { }
                int vfails = 0;
                long got = Cleaner.DeletePaths(files, out vfails, delegate (string n) { });
                freed += got; fails += vfails;
                Logger.Write(string.Format("过场CG({0}): 释放 {1}，失败 {2} 个", gender, Theme.Size(got), vfails));
            }

            Logger.Write(string.Format("清理结束，共释放 {0}，失败 {1} 项", Theme.Size(freed), fails));

            btnClean.Busy = false;
            btnClean.Enabled = true;

            StartScan();

            string msg = "清理完成，共释放 " + Theme.Size(freed) + "。";
            if (fails > 0) msg += "\r\n有 " + fails + " 个文件/目录删除失败（可能被占用），可关掉启动器后重试。";
            if (quarantineDir != null) msg += "\r\n\r\n残留块已移入隔离区：\r\n" + quarantineDir;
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
                sb.AppendLine("boy=" + Theme.Size(res.BoyBytes) + " girl=" + Theme.Size(res.GirlBytes));
            }
            string outp = Path.Combine(Path.GetTempPath(), "gs_selftest.txt");
            File.WriteAllText(outp, sb.ToString(), new UTF8Encoding(false));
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
