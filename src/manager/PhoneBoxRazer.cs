using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class Program
{
    internal static readonly string Root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
    internal static readonly string AgentExe = Path.Combine(Root, @"src\agent\PhoneBoxAgent.exe");
    internal static readonly string HubExe = Path.Combine(Root, @"src\hub\PhoneBoxHub.exe");
    internal static readonly string LhmExe = Path.Combine(Root, @"libre\LibreHardwareMonitor.exe");
    internal static readonly string ExtDir = Path.Combine(Root, "extension");
    internal static readonly string ApkFile = Path.Combine(Root, @"apk\PhoneBoxRazer-A21s.apk");
    internal static readonly string DocxFile = Path.Combine(Root, @"docs\Huong_Dan_PhoneBox_Razer.docx");
    internal static readonly string SetupPs1 = Path.Combine(Root, @"src\manager\setup-suite.ps1");
    internal static readonly string UninstallCmd = Path.Combine(Root, "uninstall.cmd");
    internal static readonly string IconFile = Path.Combine(Root, @"src\manager\app.ico");
    internal static readonly string ConfigBackup = Path.Combine(Root, @"config\config.backup.json");
    internal static readonly string ConfigLive = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"PhoneBox\config.json");
    internal static readonly string StartupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
    internal static readonly string DesktopDir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "--verify", StringComparison.OrdinalIgnoreCase))
        {
            var required = new[] { AgentExe, HubExe, LhmExe, ExtDir, ApkFile, DocxFile, SetupPs1, UninstallCmd, IconFile, ConfigBackup };
            var missing = new List<string>();
            foreach (var p in required)
            {
                if (!File.Exists(p) && !Directory.Exists(p)) missing.Add(p);
            }
            var report = missing.Count == 0 ? "VERIFY_OK" : "VERIFY_MISSING:\n" + string.Join("\n", missing);
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "phonebox_razer_verify.txt"), report, Encoding.UTF8); } catch { }
            return missing.Count == 0 ? 0 : 2;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new ControlCenterForm());
        return 0;
    }
}

internal sealed class ControlCenterForm : Form
{
    private static readonly Color BgDark = Color.FromArgb(8, 13, 10);
    private static readonly Color CardBg = Color.FromArgb(14, 23, 17);
    private static readonly Color BorderDim = Color.FromArgb(40, 102, 34);
    private static readonly Color RzGreen = Color.FromArgb(68, 214, 44);
    private static readonly Color RzGreenHi = Color.FromArgb(140, 255, 118);
    private static readonly Color RzCyan = Color.FromArgb(0, 229, 255);
    private static readonly Color RzDanger = Color.FromArgb(255, 77, 90);
    private static readonly Color TextMain = Color.FromArgb(232, 248, 232);
    private static readonly Color TextMuted = Color.FromArgb(140, 175, 145);

    private readonly Label _ledAgent;
    private readonly Label _ledHub;
    private readonly Label _ledLhm;
    private readonly Label _ledUsb;
    private readonly CheckBox _chkStartup;
    private readonly CheckBox _chkNight;
    private readonly Label _lblLog;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
    private bool _suppressChecks;
    private int _polling;
    private bool _lastUsbOk;
    private DateTime _lastUsbCheckUtc = DateTime.MinValue;

    public ControlCenterForm()
    {
        Text = "PhoneBox Razer Control Center v2.1";
        Size = new Size(736, 598);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = BgDark;
        ForeColor = TextMain;
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        if (File.Exists(Program.IconFile))
        {
            try { Icon = new Icon(Program.IconFile); } catch { }
        }

        // Top spectrum accent line
        var topBar = new Panel { Dock = DockStyle.Top, Height = 4, BackColor = RzGreen };
        topBar.Paint += (s, e) =>
        {
            using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(
                topBar.ClientRectangle, RzGreen, RzCyan, 0f))
            {
                e.Graphics.FillRectangle(br, topBar.ClientRectangle);
            }
        };
        Controls.Add(topBar);

        // Header
        var lblTitle = new Label
        {
            Text = "PHONEBOX RAZER CONTROL SUITE",
            Font = new Font("Consolas", 15f, FontStyle.Bold),
            ForeColor = RzGreenHi,
            Location = new Point(20, 16),
            AutoSize = true
        };
        var lblVer = new Label
        {
            Text = "v2.1  ·  Unified Windows Hub",
            Font = new Font("Consolas", 9.5f, FontStyle.Regular),
            ForeColor = TextMuted,
            Location = new Point(22, 43),
            AutoSize = true
        };
        Controls.Add(lblTitle);
        Controls.Add(lblVer);

        // Status strip card
        var statusCard = MakeCard(20, 72, 680, 56);
        _ledAgent = MakeLed("Agent (8765)", 14, 14, 155);
        _ledHub = MakeLed("Media Hub (8769)", 178, 14, 168);
        _ledLhm = MakeLed("LHM (8085)", 356, 14, 145);
        _ledUsb = MakeLed("A21s USB", 512, 14, 152);
        statusCard.Controls.AddRange(new Control[] { _ledAgent, _ledHub, _ledLhm, _ledUsb });
        Controls.Add(statusCard);

        // Panel 1: Services
        var pSvc = MakeSectionCard("ĐIỀU KHIỂN DỊCH VỤ", 20, 142, 680, 86);
        var btnStart = MakeBtn("▶ Khởi động tất cả", 14, 34, 160, 38, RzGreen, Color.FromArgb(6, 16, 8));
        btnStart.Click += (s, e) => RunBg("Đang khởi động dịch vụ...", StartAllServices);
        var btnRestart = MakeBtn("↻ Khởi động lại", 184, 34, 150, 38, CardBg, TextMain, RzGreen);
        btnRestart.Click += (s, e) => RunBg("Đang khởi động lại Agent & Media Hub...", () => { StopSuiteServices(); Thread.Sleep(800); StartCoreServices(); });
        var btnStop = MakeBtn("■ Dừng dịch vụ", 344, 34, 145, 38, CardBg, Color.FromArgb(255, 190, 110), Color.FromArgb(200, 130, 40));
        btnStop.Click += (s, e) => RunBg("Đang dừng dịch vụ...", StopSuiteServices);
        var btnWeb = MakeBtn("🌐 Mở Web PhoneBox", 499, 34, 165, 38, CardBg, RzCyan, RzCyan);
        btnWeb.Click += (s, e) => { OpenShell("http://127.0.0.1:8765"); Log("Đã mở giao diện web http://127.0.0.1:8765"); };
        pSvc.Controls.AddRange(new Control[] { btnStart, btnRestart, btnStop, btnWeb });
        Controls.Add(pSvc);

        // Panel 2: Settings & Tuning
        var pTune = MakeSectionCard("TINH CHỈNH NHANH", 20, 240, 680, 112);
        _chkStartup = new CheckBox
        {
            Text = "Tự khởi động Agent & Media Hub cùng Windows",
            Location = new Point(16, 34),
            AutoSize = true,
            ForeColor = TextMain
        };
        _chkStartup.CheckedChanged += OnStartupChanged;

        _chkNight = new CheckBox
        {
            Text = "Bật lịch Night Mode theo giờ (tắt để luôn hiện thông số khi làm việc)",
            Location = new Point(16, 62),
            AutoSize = true,
            ForeColor = TextMain
        };
        _chkNight.CheckedChanged += OnNightChanged;

        var btnTestLock = MakeBtn("🔒 Test khóa 4s", 488, 28, 176, 32, CardBg, RzGreenHi, BorderDim);
        btnTestLock.Click += (s, e) => RunBg("Đang test màn hình khóa đồng hồ (4 giây)...", TestLockScreen4s);

        var btnBackup = MakeBtn("💾 Sao lưu Config", 488, 66, 86, 32, CardBg, TextMain, BorderDim);
        btnBackup.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
        btnBackup.Text = "Sao lưu";
        btnBackup.Click += (s, e) => BackupConfig();

        var btnRestore = MakeBtn("Khôi phục", 578, 66, 86, 32, CardBg, TextMain, BorderDim);
        btnRestore.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
        btnRestore.Click += (s, e) => RestoreConfig();

        pTune.Controls.AddRange(new Control[] { _chkStartup, _chkNight, btnTestLock, btnBackup, btnRestore });
        Controls.Add(pTune);

        // Panel 3: Install, Modules & Docs
        var pMod = MakeSectionCard("CÀI ĐẶT, MODULE & TÀI LIỆU", 20, 364, 680, 146);
        var btnExt = MakeBtn("🧩 Mở & Copy đường dẫn Extension", 14, 34, 240, 38, CardBg, RzGreenHi, RzGreen);
        btnExt.Click += (s, e) =>
        {
            try { Clipboard.SetText(Program.ExtDir); } catch { }
            OpenShell(Program.ExtDir);
            Log("Đã copy đường dẫn Extension vào Clipboard! Vào edge://extensions → Load unpacked.");
        };

        var btnApk = MakeBtn("📱 Cài / Cập nhật APK lên A21s", 264, 34, 224, 38, CardBg, RzCyan, RzCyan);
        btnApk.Click += (s, e) => RunBg("Đang cài đặt APK lên A21s qua ADB...", InstallApk);

        var btnDocx = MakeBtn("📖 Mở Hướng dẫn (DOCX)", 498, 34, 166, 38, CardBg, TextMain, BorderDim);
        btnDocx.Click += (s, e) => { OpenShell(Program.DocxFile); Log("Đã mở tài liệu hướng dẫn Word (.docx)."); };

        var btnDir = MakeBtn("📂 Mở thư mục app", 14, 86, 152, 38, CardBg, TextMain, BorderDim);
        btnDir.Click += (s, e) => { OpenShell(Program.Root); Log("Đã mở " + Program.Root); };

        var btnDesk = MakeBtn("🖥 Tạo shortcut Desktop", 176, 86, 162, 38, CardBg, TextMain, BorderDim);
        btnDesk.Click += (s, e) => CreateDesktopShortcut();

        var btnRepair = MakeBtn("🔧 Sửa / Cài lại", 348, 86, 140, 38, CardBg, RzGreenHi, BorderDim);
        btnRepair.Click += (s, e) => RunBg("Đang sửa chữa shortcuts & đăng ký Windows...", RunRepairInstall);

        var btnUninst = MakeBtn("🗑 Gỡ cài đặt", 498, 86, 166, 38, Color.FromArgb(46, 14, 18), RzDanger, RzDanger);
        btnUninst.Click += (s, e) => TriggerUninstall();

        pMod.Controls.AddRange(new Control[] { btnExt, btnApk, btnDocx, btnDir, btnDesk, btnRepair, btnUninst });
        Controls.Add(pMod);

        // Status / Log bar
        var logCard = MakeCard(20, 520, 680, 34);
        _lblLog = new Label
        {
            Text = "Sẵn sàng. Thư mục gốc: " + Program.Root,
            Font = new Font("Consolas", 8.8f, FontStyle.Regular),
            ForeColor = TextMuted,
            Location = new Point(10, 8),
            Size = new Size(660, 20),
            AutoEllipsis = true
        };
        logCard.Controls.Add(_lblLog);
        Controls.Add(logCard);

        LoadCheckboxes();
        PollStatusAsync();

        _timer = new System.Windows.Forms.Timer { Interval = 2500 };
        _timer.Tick += (s, e) => PollStatusAsync();
        _timer.Start();
    }

    private Panel MakeCard(int x, int y, int w, int h)
    {
        var p = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = CardBg };
        p.Paint += (s, e) =>
        {
            using (var pen = new Pen(BorderDim, 1))
                e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
        };
        return p;
    }

    private Panel MakeSectionCard(string title, int x, int y, int w, int h)
    {
        var p = MakeCard(x, y, w, h);
        p.Controls.Add(new Label
        {
            Text = title,
            Font = new Font("Consolas", 8.8f, FontStyle.Bold),
            ForeColor = RzGreen,
            Location = new Point(14, 10),
            AutoSize = true
        });
        return p;
    }

    private Label MakeLed(string name, int x, int y, int w)
    {
        return new Label
        {
            Text = "● " + name + ": ...",
            Font = new Font("Consolas", 9f, FontStyle.Bold),
            ForeColor = TextMuted,
            Location = new Point(x, y),
            Size = new Size(w, 26),
            TextAlign = ContentAlignment.MiddleLeft
        };
    }

    private Button MakeBtn(string text, int x, int y, int w, int h, Color bg, Color fg, Color? border = null)
    {
        var b = new Button
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(w, h),
            BackColor = bg,
            ForeColor = fg,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.BorderColor = border ?? bg;
        return b;
    }

    private void Log(string msg)
    {
        if (InvokeRequired) { BeginInvoke((Action)(() => Log(msg))); return; }
        _lblLog.Text = string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, msg);
    }

    private void RunBg(string startMsg, Action work)
    {
        Log(startMsg);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { work(); }
            catch (Exception ex) { Log("Lỗi: " + ex.Message); }
            PollStatusAsync();
        });
    }

    private void LoadCheckboxes()
    {
        _suppressChecks = true;
        try
        {
            _chkStartup.Checked = File.Exists(Path.Combine(Program.StartupDir, "PhoneBoxRazer-Agent.lnk"))
                || File.Exists(Path.Combine(Program.StartupDir, "PhoneBoxRazer-MediaHub.lnk"));
            _chkNight.Checked = ReadNightEnabled();
        }
        catch { }
        _suppressChecks = false;
    }

    private bool ReadNightEnabled()
    {
        if (!File.Exists(Program.ConfigLive)) return false;
        var map = _json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Program.ConfigLive));
        if (map != null && map.ContainsKey("night"))
        {
            var night = map["night"] as Dictionary<string, object>;
            if (night != null && night.ContainsKey("enabled"))
                return Convert.ToBoolean(night["enabled"]);
        }
        return false;
    }

    private void OnStartupChanged(object sender, EventArgs e)
    {
        if (_suppressChecks) return;
        bool on = _chkStartup.Checked;
        RunBg(on ? "Đang bật tự khởi động cùng Windows..." : "Đang tắt tự khởi động...", () =>
        {
            string args = string.Format("-NoProfile -ExecutionPolicy Bypass -File \"{0}\" -Action ToggleStartup{1}",
                Program.SetupPs1, on ? " -StartupOn" : "");
            RunWait("powershell.exe", args, 15000);
            Log(on ? "Đã bật tự khởi động cùng Windows." : "Đã tắt tự khởi động cùng Windows.");
        });
    }

    private void OnNightChanged(object sender, EventArgs e)
    {
        if (_suppressChecks) return;
        bool on = _chkNight.Checked;
        RunBg("Đang cập nhật cài đặt Night Mode...", () =>
        {
            if (!File.Exists(Program.ConfigLive)) { Log("Không tìm thấy config.json"); return; }
            var map = _json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Program.ConfigLive));
            var night = map.ContainsKey("night") ? map["night"] as Dictionary<string, object> : null;
            if (night == null) { night = new Dictionary<string, object>(); map["night"] = night; }
            night["enabled"] = on;
            File.WriteAllText(Program.ConfigLive, _json.Serialize(map), new UTF8Encoding(false));
            RestartAgentOnly();
            Log(on ? "Đã bật Night Mode theo giờ." : "Đã tắt Night Mode theo giờ (luôn hiện thông số).");
        });
    }

    private void TestLockScreen4s()
    {
        HttpPostJson("http://127.0.0.1:8769/lock", "{\"locked\":true}");
        Log("Đang chiếu màn hình khóa đồng hồ trên A21s (4s)...");
        Thread.Sleep(4000);
        HttpPostJson("http://127.0.0.1:8769/lock", "{\"locked\":false}");
        Log("Đã mở khóa trở lại giao diện thông số.");
    }

    private void BackupConfig()
    {
        if (!File.Exists(Program.ConfigLive)) { Log("Không tìm thấy config.json để sao lưu."); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(Program.ConfigBackup));
        File.Copy(Program.ConfigLive, Program.ConfigBackup, true);
        Log("Đã sao lưu config.json vào thư mục config\\config.backup.json.");
    }

    private void RestoreConfig()
    {
        if (!File.Exists(Program.ConfigBackup)) { Log("Chưa có file backup config.backup.json."); return; }
        var dr = MessageBox.Show("Khôi phục config.json từ bản sao lưu và khởi động lại Agent?",
            "Khôi phục cấu hình", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (dr != DialogResult.Yes) return;
        RunBg("Đang khôi phục config.json...", () =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Program.ConfigLive));
            File.Copy(Program.ConfigBackup, Program.ConfigLive, true);
            RestartAgentOnly();
            BeginInvoke((Action)LoadCheckboxes);
            Log("Đã khôi phục config.json và khởi động lại Agent.");
        });
    }

    private void CreateDesktopShortcut()
    {
        try
        {
            string lnk = Path.Combine(Program.DesktopDir, "PhoneBox Razer.lnk");
            string script = string.Format(
                "$s=(New-Object -ComObject WScript.Shell).CreateShortcut('{0}');" +
                "$s.TargetPath='{1}';$s.WorkingDirectory='{2}';$s.IconLocation='{3},0';$s.Save()",
                lnk.Replace("'", "''"),
                Application.ExecutablePath.Replace("'", "''"),
                Program.Root.Replace("'", "''"),
                Program.IconFile.Replace("'", "''"));
            RunWait("powershell.exe", "-NoProfile -Command \"" + script + "\"", 8000);
            Log("Đã tạo shortcut PhoneBox Razer ngoài Desktop.");
        }
        catch (Exception ex) { Log("Lỗi tạo shortcut: " + ex.Message); }
    }

    private void RunRepairInstall()
    {
        string args = string.Format("-NoProfile -ExecutionPolicy Bypass -File \"{0}\" -Action Install", Program.SetupPs1);
        RunWait("powershell.exe", args, 20000);
        BeginInvoke((Action)LoadCheckboxes);
        Log("Đã sửa chữa shortcuts, Startup và đăng ký Installed Apps.");
    }

    private void TriggerUninstall()
    {
        var dr = MessageBox.Show(
            "Mở trình gỡ cài đặt PhoneBox Razer Control Suite?\n(Bạn sẽ có tùy chọn giữ lại config.json và APK trên điện thoại.)",
            "Gỡ cài đặt", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (dr != DialogResult.Yes) return;
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + Program.UninstallCmd + "\"") { UseShellExecute = true });
            Close();
        }
        catch (Exception ex) { Log("Lỗi mở uninstall.cmd: " + ex.Message); }
    }

    private void InstallApk()
    {
        string adb = FindAdb();
        if (adb == null) { Log("Không tìm thấy adb.exe. Hãy cài Android Platform Tools."); return; }
        if (!File.Exists(Program.ApkFile)) { Log("Không tìm thấy file APK: " + Program.ApkFile); return; }
        var psi = new ProcessStartInfo(adb, "install -r \"" + Program.ApkFile + "\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using (var p = Process.Start(psi))
        {
            string outText = p.StandardOutput.ReadToEnd() + " " + p.StandardError.ReadToEnd();
            p.WaitForExit(90000);
            if (p.ExitCode == 0 && outText.IndexOf("Success", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _lastUsbCheckUtc = DateTime.MinValue;
                Log("Cài đặt APK lên điện thoại thành công!");
            }
            else
                Log("Cài APK thất bại: " + outText.Trim().Replace("\r", " ").Replace("\n", " "));
        }
    }

    private void StartAllServices()
    {
        StartCoreServices();
        if (!TcpOpen("127.0.0.1", 8085))
        {
            try
            {
                Process.Start(new ProcessStartInfo(Program.LhmExe)
                {
                    WorkingDirectory = Path.GetDirectoryName(Program.LhmExe),
                    UseShellExecute = true
                });
            }
            catch { }
        }
        Thread.Sleep(1500);
        Log("Đã gửi lệnh khởi động Agent, Media Hub và LHM.");
    }

    private void StartCoreServices()
    {
        if (!TcpOpen("127.0.0.1", 8765) && File.Exists(Program.AgentExe))
        {
            Process.Start(new ProcessStartInfo(Program.AgentExe)
            {
                WorkingDirectory = Path.GetDirectoryName(Program.AgentExe),
                WindowStyle = ProcessWindowStyle.Hidden,
                UseShellExecute = false
            });
        }
        if (!TcpOpen("127.0.0.1", 8769) && File.Exists(Program.HubExe))
        {
            Process.Start(new ProcessStartInfo(Program.HubExe)
            {
                WorkingDirectory = Path.GetDirectoryName(Program.HubExe),
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
    }

    private void RestartAgentOnly()
    {
        foreach (var p in Process.GetProcessesByName("PhoneBoxAgent"))
        {
            try { p.Kill(); p.WaitForExit(3000); } catch { }
        }
        Thread.Sleep(500);
        if (File.Exists(Program.AgentExe))
        {
            Process.Start(new ProcessStartInfo(Program.AgentExe)
            {
                WorkingDirectory = Path.GetDirectoryName(Program.AgentExe),
                WindowStyle = ProcessWindowStyle.Hidden,
                UseShellExecute = false
            });
        }
    }

    private void StopSuiteServices()
    {
        foreach (var name in new[] { "PhoneBoxAgent", "PhoneBoxHub", "lock-watch" })
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                try { p.Kill(); } catch { }
            }
        }
        Log("Đã dừng Agent & PhoneBoxHub.");
    }

    private void PollStatusAsync()
    {
        if (Interlocked.Exchange(ref _polling, 1) == 1) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            bool agent = TcpOpen("127.0.0.1", 8765);
            bool hub = TcpOpen("127.0.0.1", 8769);
            bool lhm = TcpOpen("127.0.0.1", 8085);
            bool usb;
            if ((DateTime.UtcNow - _lastUsbCheckUtc).TotalSeconds >= 15 || _lastUsbCheckUtc == DateTime.MinValue)
            {
                usb = CheckAdbConnected();
                _lastUsbOk = usb;
                _lastUsbCheckUtc = DateTime.UtcNow;
            }
            else
            {
                usb = _lastUsbOk;
            }
            if (!IsDisposed)
            {
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        SetLed(_ledAgent, "Agent (8765)", agent ? "ON" : "OFF", agent);
                        SetLed(_ledHub, "Media Hub (8769)", hub ? "ON" : "OFF", hub);
                        SetLed(_ledLhm, "LHM (8085)", lhm ? "ON" : "OFF", lhm);
                        SetLed(_ledUsb, "A21s USB", usb ? "OK" : "OFF", usb);
                    }));
                }
                catch { }
            }
            Interlocked.Exchange(ref _polling, 0);
        });
    }

    private void SetLed(Label lbl, string name, string val, bool ok)
    {
        lbl.Text = "● " + name + ": " + val;
        lbl.ForeColor = ok ? RzGreenHi : Color.FromArgb(255, 110, 110);
    }

    private static bool TcpOpen(string host, int port)
    {
        try
        {
            using (var c = new TcpClient())
            {
                var ar = c.BeginConnect(host, port, null, null);
                bool ok = ar.AsyncWaitHandle.WaitOne(250);
                if (!ok) return false;
                c.EndConnect(ar);
                return true;
            }
        }
        catch { return false; }
    }

    private static bool CheckAdbConnected()
    {
        string adb = FindAdb();
        if (adb == null) return false;
        try
        {
            var psi = new ProcessStartInfo(adb, "devices")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true
            };
            using (var p = Process.Start(psi))
            {
                string txt = p.StandardOutput.ReadToEnd();
                p.WaitForExit(2000);
                foreach (var line in txt.Split('\n'))
                {
                    var t = line.Trim();
                    if (t.EndsWith("\tdevice", StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
        }
        catch { }
        return false;
    }

    private static string FindAdb()
    {
        string sdkAdb = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Android\Sdk\platform-tools\adb.exe");
        if (File.Exists(sdkAdb)) return sdkAdb;
        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(';'))
        {
            try
            {
                string cand = Path.Combine(dir.Trim(), "adb.exe");
                if (File.Exists(cand)) return cand;
            }
            catch { }
        }
        return null;
    }

    private static void HttpPostJson(string url, string jsonBody)
    {
        try
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Timeout = 2500;
            byte[] data = Encoding.UTF8.GetBytes(jsonBody);
            req.ContentLength = data.Length;
            using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);
            using (var resp = req.GetResponse()) { }
        }
        catch { }
    }

    private static void RunWait(string exe, string args, int timeoutMs)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false };
            using (var p = Process.Start(psi)) p.WaitForExit(timeoutMs);
        }
        catch { }
    }

    private static void OpenShell(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
    }
}
