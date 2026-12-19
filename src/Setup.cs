// 原神瘦身 安装程序（单文件、无需 Inno Setup）
// 编译：csc /target:winexe /codepage:65001 /out:原神瘦身_Setup_v2.1.exe
//        /win32icon:"favicon (1).ico"
//        /resource:"原神瘦身_v2.1.exe",APPBIN /resource:"使用说明.txt",README
//        Setup.cs
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SlimSetup
{
    static class Program
    {
        public const string AppName = "原神瘦身";
        public const string ExeName = "原神瘦身.exe";
        public const string UninstExe = "卸载原神瘦身.exe";
        public const string ReadmeName = "使用说明.txt";
        public static string SelfPath { get { return Application.ExecutablePath; } }

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string self = Path.GetFileName(SelfPath);
            bool uninstallMode = self.Contains("卸载") || (args.Length > 0 && args[0] == "--uninstall");
            if (uninstallMode) { RunUninstall(); return; }

            if (args.Length >= 2 && args[0] == "--selftest") { RunSelfTest(args[1]); return; }

            Application.Run(new SetupForm());
        }

        // ---------------------------------------------------------------- 资源
        public static byte[] Payload()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("APPBIN"))
            {
                if (s == null) throw new Exception("安装包损坏：找不到程序本体");
                byte[] buf = new byte[s.Length];
                int read = 0;
                while (read < buf.Length) { int n = s.Read(buf, read, buf.Length - read); if (n <= 0) break; read += n; }
                return buf;
            }
        }

        public static byte[] Readme()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("README"))
            {
                if (s == null) return new byte[0];
                byte[] buf = new byte[s.Length];
                int read = 0;
                while (read < buf.Length) { int n = s.Read(buf, read, buf.Length - read); if (n <= 0) break; read += n; }
                return buf;
            }
        }

        // ---------------------------------------------------------------- 安装
        public static string DefaultDir()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(Path.Combine(local, "Programs"), AppName);
        }

        public static void CreateShortcut(string lnkPath, string targetPath, string desc)
        {
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            object lnk = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            Type t = lnk.GetType();
            t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { targetPath });
            t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(targetPath) });
            t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { targetPath + ",0" });
            t.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { desc });
            t.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, new object[] { });
        }

        public static string DesktopLnk()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");
        }

        public static string StartMenuDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
        }

        /** 返回 null 表示成功，否则是错误说明 */
        public static string Install(string dir, bool desktop, bool startMenu)
        {
            try
            {
                if (dir == null || dir.Trim().Length == 0) return "请填写安装位置";
                dir = Path.GetFullPath(dir.Trim());
                if (Path.GetPathRoot(dir).TrimEnd('\\').Equals(dir.TrimEnd('\\'))) return "不能直接装到盘符根目录";
                Directory.CreateDirectory(dir);

                string appPath = Path.Combine(dir, ExeName);
                File.WriteAllBytes(appPath, Payload());
                byte[] rd = Readme();
                if (rd.Length > 0) File.WriteAllBytes(Path.Combine(dir, ReadmeName), rd);

                // 卸载程序就是安装包自己
                try
                {
                    string u = Path.Combine(dir, UninstExe);
                    if (!string.Equals(Path.GetFullPath(SelfPath), Path.GetFullPath(u), StringComparison.OrdinalIgnoreCase))
                        File.Copy(SelfPath, u, true);
                }
                catch { }

                if (desktop) CreateShortcut(DesktopLnk(), appPath, "原神瘦身 · 清理原神 PC 端冗余文件");
                string smDir = StartMenuDir();
                if (startMenu)
                {
                    Directory.CreateDirectory(smDir);
                    CreateShortcut(Path.Combine(smDir, AppName + ".lnk"), appPath, "原神瘦身 · 清理原神 PC 端冗余文件");
                }

                Register(dir, appPath);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        static void Register(string dir, string appPath)
        {
            RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppName);
            if (k == null) return;
            k.SetValue("DisplayName", AppName);
            k.SetValue("DisplayVersion", "2.1");
            k.SetValue("Publisher", "个人自制 · 非官方工具");
            k.SetValue("InstallLocation", dir);
            k.SetValue("DisplayIcon", appPath + ",0");
            k.SetValue("UninstallString", "\"" + Path.Combine(dir, UninstExe) + "\"");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.Close();
        }

        public static void RunUninstall()
        {
            string dir = Path.GetDirectoryName(SelfPath);
            if (MessageBox.Show("确定要卸载「" + AppName + "」吗？\r\n只会删除程序文件和快捷方式，不会动原神游戏目录。",
                AppName + " 卸载", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            UninstallFrom(dir);
            MessageBox.Show("已卸载。", AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public static void UninstallFrom(string dir)
        {
            try { File.Delete(DesktopLnk()); } catch { }
            try
            {
                string sm = StartMenuDir();
                if (Directory.Exists(sm)) Directory.Delete(sm, true);
            }
            catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppName, false); } catch { }

            // 延时自删整个目录
            try
            {
                string bat = "ping 127.0.0.1 -n 3 >nul & rd /s /q \"" + dir + "\"";
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c " + bat));
            }
            catch { }
        }

        static void RunSelfTest(string dir)
        {
            StringBuilder sb = new StringBuilder();
            string err = Install(dir, true, true);
            sb.AppendLine("install=" + (err == null ? "OK" : "FAIL " + err));
            sb.AppendLine("app=" + File.Exists(Path.Combine(dir, ExeName)));
            sb.AppendLine("readme=" + File.Exists(Path.Combine(dir, ReadmeName)));
            sb.AppendLine("uninst=" + File.Exists(Path.Combine(dir, UninstExe)));
            sb.AppendLine("desktopLnk=" + File.Exists(DesktopLnk()));
            sb.AppendLine("startMenuLnk=" + File.Exists(Path.Combine(StartMenuDir(), AppName + ".lnk")));
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppName))
            {
                sb.AppendLine("reg=" + (k != null));
                if (k != null) sb.AppendLine("regDir=" + k.GetValue("InstallLocation"));
            }
            UninstallFrom(dir);
            sb.AppendLine("cleanedUp=见下方延迟删除");
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "gs_setup_test.txt"), sb.ToString(), Encoding.UTF8);
        }
    }

    class SetupForm : Form
    {
        static readonly Color Bg = Color.FromArgb(23, 26, 34);
        static readonly Color Card = Color.FromArgb(32, 36, 47);
        static readonly Color TextPri = Color.FromArgb(240, 236, 227);
        static readonly Color TextSec = Color.FromArgb(140, 147, 162);
        static readonly Color Accent = Color.FromArgb(232, 200, 138);

        TextBox txtDir;
        OptBox chkDesktop, chkMenu, chkRun;
        FlatBtn btnInstall, btnCancel, btnBrowse;

        public SetupForm()
        {
            Text = Program.AppName + " 安装程序";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(520, 396);
            BackColor = Bg;
            Font = new Font("Microsoft YaHei UI", 9f);
            DoubleBuffered = true;

            Panel head = new Panel();
            head.Bounds = new Rectangle(0, 0, 520, 74);
            head.Paint += delegate (object s, PaintEventArgs e)
            {
                using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, 520, 74),
                    Color.FromArgb(38, 43, 56), Color.FromArgb(23, 26, 34), LinearGradientMode.Vertical))
                    e.Graphics.FillRectangle(b, 0, 0, 520, 74);
            };
            Controls.Add(head);

            Label t1 = new Label();
            t1.Text = "原神瘦身";
            t1.Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold);
            t1.ForeColor = Accent;
            t1.BackColor = Color.Transparent;
            t1.Bounds = new Rectangle(24, 14, 300, 30);
            head.Controls.Add(t1);

            Label t2 = new Label();
            t2.Text = "清理原神 PC 端冗余文件 · 释放磁盘空间 · 非官方工具";
            t2.ForeColor = TextSec;
            t2.BackColor = Color.Transparent;
            t2.Font = new Font("Microsoft YaHei UI", 8.5f);
            t2.Bounds = new Rectangle(24, 44, 400, 20);
            head.Controls.Add(t2);

            FlatBtn close = new FlatBtn();
            close.Text = "×";
            close.Bounds = new Rectangle(484, 12, 26, 26);
            close.Accent = false;
            close.Click += delegate { Application.Exit(); };
            head.Controls.Add(close);

            Label l1 = new Label();
            l1.Text = "安装位置";
            l1.ForeColor = TextPri;
            l1.Bounds = new Rectangle(24, 92, 200, 22);
            Controls.Add(l1);

            CardPanel pathCard = new CardPanel();
            pathCard.Bounds = new Rectangle(24, 116, 472, 44);
            Controls.Add(pathCard);

            txtDir = new TextBox();
            txtDir.BorderStyle = BorderStyle.None;
            txtDir.BackColor = Card;
            txtDir.ForeColor = TextPri;
            txtDir.Font = new Font("Microsoft YaHei UI", 9.5f);
            txtDir.Text = Program.DefaultDir();
            txtDir.Bounds = new Rectangle(14, 13, 330, 22);
            pathCard.Controls.Add(txtDir);

            btnBrowse = new FlatBtn();
            btnBrowse.Text = "浏览…";
            btnBrowse.Bounds = new Rectangle(376, 8, 84, 28);
            btnBrowse.Accent = false;
            btnBrowse.Click += delegate
            {
                FolderBrowserDialog d = new FolderBrowserDialog();
                d.Description = "选择安装位置（会在这个文件夹里建 原神瘦身 程序）";
                d.SelectedPath = txtDir.Text;
                if (d.ShowDialog(this) == DialogResult.OK) txtDir.Text = d.SelectedPath;
            };
            pathCard.Controls.Add(btnBrowse);

            Label hint = new Label();
            hint.Text = "建议装在非系统盘；安装包约 " + SizeText(Program.Payload().Length) + "，不需要管理员权限。";
            hint.ForeColor = TextSec;
            hint.Font = new Font("Microsoft YaHei UI", 8f);
            hint.Bounds = new Rectangle(26, 166, 470, 20);
            Controls.Add(hint);

            chkDesktop = MakeCheck("创建桌面快捷方式", 194, true);
            chkMenu = MakeCheck("创建开始菜单快捷方式", 224, true);
            chkRun = MakeCheck("安装完成后立即运行", 254, true);

            Label note = new Label();
            note.Text = "安装只写程序文件和快捷方式，卸载时也只删这些；绝不会碰原神游戏目录。";
            note.ForeColor = TextSec;
            note.Font = new Font("Microsoft YaHei UI", 8f);
            note.Bounds = new Rectangle(26, 290, 470, 40);
            Controls.Add(note);

            btnInstall = new FlatBtn();
            btnInstall.Text = "安装";
            btnInstall.Bounds = new Rectangle(300, 340, 90, 38);
            btnInstall.Click += delegate { DoInstall(); };
            Controls.Add(btnInstall);

            btnCancel = new FlatBtn();
            btnCancel.Text = "取消";
            btnCancel.Accent = false;
            btnCancel.Bounds = new Rectangle(406, 340, 90, 38);
            btnCancel.Click += delegate { Application.Exit(); };
            Controls.Add(btnCancel);
        }

        OptBox MakeCheck(string text, int y, bool val)
        {
            OptBox c = new OptBox();
            c.Text = text;
            c.Bounds = new Rectangle(24, y, 460, 24);
            c.Checked = val;
            Controls.Add(c);
            return c;
        }

        static string SizeText(long b)
        {
            if (b >= 1048576) return string.Format("{0:N1} MB", b / 1048576.0);
            if (b >= 1024) return string.Format("{0:N0} KB", b / 1024.0);
            return b + " B";
        }

        void DoInstall()
        {
            string dir = txtDir.Text.Trim();
            if (!dir.EndsWith(Program.AppName) && !dir.EndsWith("\\"))
                dir = Path.Combine(dir, Program.AppName);
            string err = Program.Install(dir, chkDesktop.Checked, chkMenu.Checked);
            if (err != null)
            {
                MessageBox.Show(this, "安装失败：" + err, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            string msg = "安装完成。\r\n\r\n" + Path.Combine(dir, Program.ExeName);
            if (chkDesktop.Checked) msg += "\r\n桌面快捷方式已创建";
            if (chkMenu.Checked) msg += "\r\n开始菜单快捷方式已创建";
            MessageBox.Show(this, msg, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            if (chkRun.Checked)
            {
                try { System.Diagnostics.Process.Start(Path.Combine(dir, Program.ExeName)); } catch { }
            }
            Application.Exit();
        }

        // 无边框窗口可拖动
        Point dragOffset;
        bool dragging;
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { dragging = true; dragOffset = e.Location; }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging) Location = new Point(Location.X + e.X - dragOffset.X, Location.Y + e.Y - dragOffset.Y);
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { dragging = false; base.OnMouseUp(e); }
    }

    class CardPanel : Panel
    {
        public CardPanel()
        {
            BackColor = Color.FromArgb(32, 36, 47);
            DoubleBuffered = true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(Color.FromArgb(50, 56, 70)))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    // 自绘勾选框（系统 CheckBox 的蓝色方块和深色界面不搭）
    class OptBox : Control
    {
        bool chk;
        bool hover;
        public bool Checked { get { return chk; } set { chk = value; Invalidate(); } }

        public OptBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Font = new Font("Microsoft YaHei UI", 9f);
            Cursor = Cursors.Hand;
        }

        protected override void OnClick(EventArgs e) { chk = !chk; Invalidate(); base.OnClick(e); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle box = new Rectangle(2, (Height - 18) / 2, 18, 18);
            if (chk)
            {
                using (GraphicsPath p = Round(box, 5))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(232, 200, 138)))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(38, 32, 20), 2))
                {
                    g.DrawLine(pen, box.X + 4, box.Y + 9, box.X + 8, box.Y + 13);
                    g.DrawLine(pen, box.X + 8, box.Y + 13, box.X + 14, box.Y + 5);
                }
            }
            else
            {
                using (GraphicsPath p = Round(box, 5))
                {
                    using (SolidBrush b = new SolidBrush(hover ? Color.FromArgb(46, 52, 66) : Color.FromArgb(36, 41, 53)))
                        g.FillPath(b, p);
                    using (Pen pen = new Pen(Color.FromArgb(72, 80, 98)))
                        g.DrawPath(pen, p);
                }
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(28, 0, Width - 28, Height),
                Color.FromArgb(240, 236, 227), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        static GraphicsPath Round(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            int d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }


    class SetupFormColor
    {
        public static readonly Color Card = Color.FromArgb(32, 36, 47);
    }

    class FlatBtn : Button
    {
        public bool Accent = true;
        public FlatBtn()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color bg = Accent ? Color.FromArgb(232, 200, 138) : Color.FromArgb(46, 52, 66);
            using (GraphicsPath p = Round(r, 8))
            using (SolidBrush b = new SolidBrush(bg))
                g.FillPath(b, p);
            TextRenderer.DrawText(g, Text, Font, r,
                Accent ? Color.FromArgb(30, 26, 18) : Color.FromArgb(226, 222, 212),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        static GraphicsPath Round(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            int d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
