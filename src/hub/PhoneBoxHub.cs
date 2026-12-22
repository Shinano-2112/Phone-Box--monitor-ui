using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class PhoneBoxHubApp
{
    [STAThread]
    private static int Main()
    {
        bool createdNew;
        using (var mutex = new Mutex(true, @"Local\PhoneBoxRazerHubSingleInstance", out createdNew))
        {
            if (!createdNew) return 0;

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var hub = new HubServer();
            hub.Start();

            Application.ApplicationExit += (s, e) => hub.Dispose();
            Application.Run(new ApplicationContext());
            hub.Dispose();
        }
        return 0;
    }
}

internal sealed class HubServer : IDisposable
{
    private const int Port = 8769;
    private const string Host = "127.0.0.1";
    private const string AgentBase = "http://127.0.0.1:8765";

    private const long BrowserStaleMs = 28000;
    private const long CmdTtlMs = 15000;
    private const int MaxCmdPerBrowser = 30;
    private const int MaxTabs = 10;
    private const int MaxPayloadBytes = 48000;
    private const int MaxThumbBytes = 24000;
    private const long ThumbTtlMs = 30 * 60000;
    private const int MaxThumbCache = 40;
    private const long HeartbeatPushMs = 35000;

    private sealed class TabInfo
    {
        public string Id;
        public string BrowserId;
        public string Browser;
        public int TabId;
        public int WindowId;
        public string Title;
        public string Artist;
        public string Site;
        public bool Playing;
        public bool Audible;
        public int PosMs;
        public int DurMs;
        public bool CanSeek;
        public int Volume;
        public bool Muted;
        public bool IsLive;
        public string ArtUrl;
        public long UpdatedAt;
        public long LastActiveAt;
    }

    private sealed class BrowserEntry
    {
        public string BrowserId;
        public string Browser;
        public List<TabInfo> Tabs = new List<TabInfo>();
        public long SeenAt;
    }

    private sealed class CmdEntry
    {
        public long Seq;
        public int? TabId;
        public string Action;
        public object Value;
        public long Ts;
    }

    private sealed class ExpectedPos
    {
        public int PosMs;
        public bool Playing;
        public long At;
    }

    private sealed class ThumbEntry
    {
        public string DataUri;
        public string Hash;
        public long At;
    }

    private readonly object _lock = new object();
    private readonly Dictionary<string, BrowserEntry> _browsers = new Dictionary<string, BrowserEntry>(StringComparer.Ordinal);
    private readonly Dictionary<string, List<CmdEntry>> _cmdQueues = new Dictionary<string, List<CmdEntry>>(StringComparer.Ordinal);
    private readonly Dictionary<string, List<TaskCompletionSource<bool>>> _waiters = new Dictionary<string, List<TaskCompletionSource<bool>>>(StringComparer.Ordinal);
    private readonly Dictionary<string, ThumbEntry> _thumbCache = new Dictionary<string, ThumbEntry>(StringComparer.Ordinal);
    private readonly HashSet<string> _thumbInFlight = new HashSet<string>(StringComparer.Ordinal);

    private readonly HttpClient _http;
    private readonly HttpListener _listener = new HttpListener();
    private readonly CancellationTokenSource _cts = new CancellationTokenSource();
    private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };

    private long _globalCmdSeq;
    private string _lastCmdId = "";
    private long _lastPushAt;
    private string _lastPushSig = "";
    private bool _lastPushedEmpty;
    private Dictionary<string, ExpectedPos> _lastExpectedPos = new Dictionary<string, ExpectedPos>(StringComparer.Ordinal);

    private volatile bool _agentOk;
    private volatile bool _sessionLocked;
    private volatile bool _displayOff;
    private volatile bool _manualLock;
    private volatile bool _pcLocked;
    private bool? _lastPushedLocked;
    private int _pushingLock;
    private int _pushingMedia;
    private int _pushPendingForce;
    private int _pushAgain;
    private int _pushTimerArmed;
    private int _disposed;

    private SessionSwitchEventHandler _switchHandler;
    private PowerModeChangedEventHandler _powerHandler;
    private PowerDisplayWatcher _displayWatcher;

    private sealed class PowerDisplayWatcher : NativeWindow, IDisposable
    {
        private const int WM_POWERBROADCAST = 0x0218;
        private const int PBT_POWERSETTINGCHANGE = 0x8013;
        private const int DEVICE_NOTIFY_WINDOW_HANDLE = 0x00000000;
        private static readonly Guid GUID_CONSOLE_DISPLAY_STATE = new Guid("6FE69556-704A-47A0-8F24-C28D936FDA47");

        [StructLayout(LayoutKind.Sequential)]
        private struct POWERBROADCAST_SETTING_HEADER
        {
            public Guid PowerSetting;
            public uint DataLength;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid PowerSettingGuid, int Flags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterPowerSettingNotification(IntPtr Handle);

        private readonly Action<bool> _onDisplayOffChanged;
        private IntPtr _regHandle;
        private volatile int _lastState = -1;

        public bool IsRegistered { get { return _regHandle != IntPtr.Zero; } }
        public int LastDisplayState { get { return _lastState; } }

        public PowerDisplayWatcher(Action<bool> onDisplayOffChanged)
        {
            _onDisplayOffChanged = onDisplayOffChanged;
            CreateHandle(new CreateParams());
            Guid g = GUID_CONSOLE_DISPLAY_STATE;
            _regHandle = RegisterPowerSettingNotification(Handle, ref g, DEVICE_NOTIFY_WINDOW_HANDLE);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_POWERBROADCAST && m.WParam.ToInt32() == PBT_POWERSETTINGCHANGE && m.LParam != IntPtr.Zero)
            {
                try
                {
                    POWERBROADCAST_SETTING_HEADER hdr = (POWERBROADCAST_SETTING_HEADER)Marshal.PtrToStructure(m.LParam, typeof(POWERBROADCAST_SETTING_HEADER));
                    if (hdr.PowerSetting == GUID_CONSOLE_DISPLAY_STATE && hdr.DataLength >= 4)
                    {
                        int state = Marshal.ReadInt32(m.LParam, 20);
                        _lastState = state;
                        if (state == 0) _onDisplayOffChanged(true);
                        else if (state == 1) _onDisplayOffChanged(false);
                    }
                }
                catch { }
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            try
            {
                if (_regHandle != IntPtr.Zero)
                {
                    UnregisterPowerSettingNotification(_regHandle);
                    _regHandle = IntPtr.Zero;
                }
            }
            catch { }
            try
            {
                if (Handle != IntPtr.Zero) DestroyHandle();
            }
            catch { }
        }
    }

    public HubServer()
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(3) };
    }

    private static long NowMs() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }

    private static bool IsLogonUiRunning()
    {
        try { return Process.GetProcessesByName("LogonUI").Length > 0; }
        catch { return false; }
    }

    public void Start()
    {
        _switchHandler = (s, e) =>
        {
            if (e.Reason == SessionSwitchReason.SessionLock) SetSessionLocked(true);
            else if (e.Reason == SessionSwitchReason.SessionUnlock)
            {
                _sessionLocked = false;
                _displayOff = false;
                UpdateEffectiveLock(false);
            }
        };
        _powerHandler = (s, e) =>
        {
            if (e.Mode == PowerModes.Suspend) SetSessionLocked(true);
            else if (e.Mode == PowerModes.Resume) SetSessionLocked(IsLogonUiRunning());
        };
        SystemEvents.SessionSwitch += _switchHandler;
        SystemEvents.PowerModeChanged += _powerHandler;

        _sessionLocked = IsLogonUiRunning();
        _displayOff = false;
        _manualLock = false;
        _pcLocked = _sessionLocked;

        _displayWatcher = new PowerDisplayWatcher(SetDisplayOff);

        _listener.Prefixes.Add(string.Format("http://{0}:{1}/", Host, Port));
        _listener.Start();

        Task.Run(() => AcceptLoopAsync(_cts.Token));
        Task.Run(() => MaintenanceLoopAsync(_cts.Token));
        Task.Run(() => CommandPollLoopAsync(_cts.Token));
        Task.Run(() => PushPcLockedAsync());
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        try { _cts.Cancel(); } catch { }
        try
        {
            if (_switchHandler != null) SystemEvents.SessionSwitch -= _switchHandler;
            if (_powerHandler != null) SystemEvents.PowerModeChanged -= _powerHandler;
        }
        catch { }
        try
        {
            if (_displayWatcher != null)
            {
                _displayWatcher.Dispose();
                _displayWatcher = null;
            }
        }
        catch { }
        try { _listener.Stop(); _listener.Close(); } catch { }
        try { _http.Dispose(); } catch { }
        try { _cts.Dispose(); } catch { }
    }

    private void SetSessionLocked(bool locked)
    {
        _sessionLocked = locked;
        UpdateEffectiveLock(false);
    }

    private void SetDisplayOff(bool off)
    {
        _displayOff = off;
        UpdateEffectiveLock(false);
    }

    private void UpdateEffectiveLock(bool forcePush)
    {
        bool effective = _sessionLocked || _displayOff || _manualLock;
        _pcLocked = effective;
        bool needPush;
        lock (_lock) needPush = forcePush || !_lastPushedLocked.HasValue || _lastPushedLocked.Value != effective;
        if (needPush) Task.Run(() => PushPcLockedAsync());
    }

    private async Task PushPcLockedAsync()
    {
        if (Interlocked.Exchange(ref _pushingLock, 1) == 1) return;
        bool target = _pcLocked;
        try
        {
            string body = "{\"locked\":" + (target ? "true" : "false") + ",\"at\":" + NowMs() + "}";
            using (var content = new StringContent(body, Encoding.UTF8, "application/json"))
            using (var resp = await _http.PostAsync(AgentBase + "/api/push/pc_locked", content).ConfigureAwait(false))
            {
                if (resp.IsSuccessStatusCode)
                {
                    _agentOk = true;
                    lock (_lock) _lastPushedLocked = target;
                }
                else
                {
                    _agentOk = false;
                }
            }
        }
        catch
        {
            _agentOk = false;
        }
        finally
        {
            Interlocked.Exchange(ref _pushingLock, 0);
            bool needFollowUp;
            lock (_lock) needFollowUp = _agentOk && _disposed == 0 && (!_lastPushedLocked.HasValue || _lastPushedLocked.Value != _pcLocked);
            if (needFollowUp)
            {
                var _ = Task.Run(() => PushPcLockedAsync());
            }
        }
    }

    private static bool IsAllowedOrigin(string origin)
    {
        if (string.IsNullOrEmpty(origin)) return true;
        return origin.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase)
            || origin.StartsWith("moz-extension://", StringComparison.OrdinalIgnoreCase);
    }

    private static void ApplyCors(HttpListenerResponse res, string origin)
    {
        if (!string.IsNullOrEmpty(origin) && IsAllowedOrigin(origin))
        {
            res.Headers["Access-Control-Allow-Origin"] = origin;
            res.Headers["Vary"] = "Origin";
        }
        res.Headers["Access-Control-Allow-Methods"] = "GET, POST, DELETE, OPTIONS";
        res.Headers["Access-Control-Allow-Headers"] = "Content-Type";
        res.Headers["Cache-Control"] = "no-store";
    }

    private void SendJson(HttpListenerResponse res, int status, object obj, string origin)
    {
        try
        {
            ApplyCors(res, origin);
            res.StatusCode = status;
            res.ContentType = "application/json; charset=utf-8";
            byte[] buf = Encoding.UTF8.GetBytes(_json.Serialize(obj));
            res.ContentLength64 = buf.Length;
            res.OutputStream.Write(buf, 0, buf.Length);
            res.OutputStream.Close();
        }
        catch { }
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync().ConfigureAwait(false); }
            catch { if (ct.IsCancellationRequested) break; continue; }
            var _ = Task.Run(() => HandleRequestAsync(ctx));
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext ctx)
    {
        var req = ctx.Request;
        var res = ctx.Response;
        string origin = req.Headers["Origin"] ?? "";

        if (!IsAllowedOrigin(origin))
        {
            SendJson(res, 403, new { ok = false, error = "origin not allowed" }, "");
            return;
        }

        if (req.HttpMethod == "OPTIONS")
        {
            ApplyCors(res, origin);
            res.StatusCode = 204;
            try { res.OutputStream.Close(); } catch { }
            return;
        }

        string path = req.Url != null ? req.Url.AbsolutePath : "/";

        if (req.HttpMethod == "GET" && path == "/health")
        {
            long now = NowMs();
            var list = new List<object>();
            int tabCount = 0;
            lock (_lock)
            {
                foreach (var b in _browsers.Values)
                {
                    if (now - b.SeenAt > BrowserStaleMs) continue;
                    list.Add(new { browserId = b.BrowserId, browser = b.Browser, tabs = b.Tabs.Count, ageMs = now - b.SeenAt });
                    tabCount += b.Tabs.Count;
                }
            }
            SendJson(res, 200, new
            {
                ok = true,
                pid = Process.GetCurrentProcess().Id,
                engine = "native-clr",
                browsers = list,
                tabCount,
                agentOk = _agentOk,
                pcLocked = _pcLocked,
                sessionLocked = _sessionLocked,
                displayOff = _displayOff,
                lockWatchAlive = true,
                displayWatchAlive = (_displayWatcher != null && _displayWatcher.IsRegistered),
                displayState = (_displayWatcher != null ? _displayWatcher.LastDisplayState : -1),
                lastPushAt = _lastPushAt
            }, origin);
            return;
        }

        if (req.HttpMethod == "POST" && path == "/lock")
        {
            if (!string.IsNullOrEmpty(origin))
            {
                SendJson(res, 403, new { ok = false, error = "local only" }, origin);
                return;
            }
            try
            {
                var body = await ReadJsonDictAsync(req, 16 * 1024).ConfigureAwait(false);
                bool locked = body != null && body.ContainsKey("locked") && Convert.ToBoolean(body["locked"]);
                _manualLock = locked;
                _pcLocked = _sessionLocked || _displayOff || _manualLock;
                await PushPcLockedAsync().ConfigureAwait(false);
                bool? pushed;
                lock (_lock) pushed = _lastPushedLocked;
                SendJson(res, 200, new
                {
                    ok = true,
                    pcLocked = _pcLocked,
                    sessionLocked = _sessionLocked,
                    displayOff = _displayOff,
                    lastPushedLocked = pushed
                }, origin);
            }
            catch (Exception ex)
            {
                SendJson(res, 400, new { ok = false, error = ex.Message }, origin);
            }
            return;
        }

        if (req.HttpMethod == "POST" && path == "/report")
        {
            try
            {
                var body = await ReadJsonDictAsync(req, 256 * 1024).ConfigureAwait(false);
                string browserId = GetStr(body, "browserId").Trim();
                if (browserId.Length > 64) browserId = browserId.Substring(0, 64);
                string browser = GetStr(body, "browser").Trim();
                if (string.IsNullOrEmpty(browser)) browser = "Browser";
                if (browser.Length > 32) browser = browser.Substring(0, 32);

                if (string.IsNullOrEmpty(browserId))
                {
                    SendJson(res, 400, new { ok = false, error = "missing browserId" }, origin);
                    return;
                }

                long now = NowMs();
                var tabs = new List<TabInfo>();
                object rawTabsObj;
                if (body != null && body.TryGetValue("tabs", out rawTabsObj))
                {
                    var arr = rawTabsObj as object[];
                    var al = rawTabsObj as System.Collections.ArrayList;
                    if (arr == null && al != null) arr = al.ToArray();
                    if (arr != null)
                    {
                        foreach (var item in arr)
                        {
                            var td = item as Dictionary<string, object>;
                            var norm = NormalizeTab(browserId, browser, td, now);
                            if (norm != null) tabs.Add(norm);
                        }
                    }
                }

                lock (_lock)
                {
                    _browsers[browserId] = new BrowserEntry { BrowserId = browserId, Browser = browser, Tabs = tabs, SeenAt = now };
                }
                SchedulePush(false);
                SendJson(res, 200, new { ok = true, count = tabs.Count }, origin);
            }
            catch (Exception ex)
            {
                SendJson(res, 400, new { ok = false, error = ex.Message }, origin);
            }
            return;
        }

        if (req.HttpMethod == "DELETE" && path.StartsWith("/browser/", StringComparison.Ordinal))
        {
            string browserId = Uri.UnescapeDataString(path.Substring("/browser/".Length)).Trim();
            bool removed = false;
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(browserId))
                {
                    removed = _browsers.Remove(browserId);
                    _cmdQueues.Remove(browserId);
                }
            }
            if (removed) SchedulePush(true);
            SendJson(res, 200, new { ok = true }, origin);
            return;
        }

        if (req.HttpMethod == "GET" && path == "/commands")
        {
            string browserId = (req.QueryString["browserId"] ?? "").Trim();
            if (string.IsNullOrEmpty(browserId))
            {
                SendJson(res, 400, new { ok = false, error = "missing browserId" }, origin);
                return;
            }
            long since = 0;
            long.TryParse(req.QueryString["since"], out since);
            int waitMs = 12000;
            if (!string.IsNullOrEmpty(req.QueryString["wait"]))
            {
                int parsed;
                if (int.TryParse(req.QueryString["wait"], out parsed))
                    waitMs = Math.Max(0, Math.Min(15000, parsed));
            }

            long latest;
            List<CmdEntry> pending = GetPendingCmds(browserId, since, out latest);
            if (pending.Count > 0 || waitMs == 0)
            {
                SendJson(res, 200, new { ok = true, seq = latest, commands = ToCmdWire(pending) }, origin);
                return;
            }

            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_lock)
            {
                List<TaskCompletionSource<bool>> list;
                if (!_waiters.TryGetValue(browserId, out list))
                {
                    list = new List<TaskCompletionSource<bool>>();
                    _waiters[browserId] = list;
                }
                list.Add(tcs);
            }

            try
            {
                using (var delayCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token))
                {
                    var completed = await Task.WhenAny(tcs.Task, Task.Delay(waitMs, delayCts.Token)).ConfigureAwait(false);
                    if (completed == tcs.Task) delayCts.Cancel();
                }
            }
            catch { }
            finally
            {
                lock (_lock)
                {
                    List<TaskCompletionSource<bool>> list;
                    if (_waiters.TryGetValue(browserId, out list))
                    {
                        list.Remove(tcs);
                        if (list.Count == 0) _waiters.Remove(browserId);
                    }
                }
            }

            pending = GetPendingCmds(browserId, since, out latest);
            SendJson(res, 200, new { ok = true, seq = latest, commands = ToCmdWire(pending) }, origin);
            return;
        }

        SendJson(res, 404, new { ok = false, error = "not found" }, origin);
    }

    private static object[] ToCmdWire(List<CmdEntry> cmds)
    {
        return cmds.Select(c => (object)new { seq = c.Seq, tabId = c.TabId, action = c.Action, value = c.Value, ts = c.Ts }).ToArray();
    }

    private List<CmdEntry> GetPendingCmds(string browserId, long since, out long latest)
    {
        long cutoff = NowMs() - CmdTtlMs;
        lock (_lock)
        {
            PruneCmdQueuesLocked(cutoff);
            var outList = new List<CmdEntry>();
            List<CmdEntry> q;
            if (_cmdQueues.TryGetValue(browserId, out q))
            {
                foreach (var c in q)
                    if (c.Seq > since) outList.Add(c);
            }
            latest = outList.Count > 0 ? outList[outList.Count - 1].Seq : Math.Max(since, _globalCmdSeq);
            return outList;
        }
    }

    private void PruneCmdQueuesLocked(long cutoff)
    {
        var empty = new List<string>();
        foreach (var kv in _cmdQueues)
        {
            kv.Value.RemoveAll(c => c.Ts < cutoff);
            if (kv.Value.Count > MaxCmdPerBrowser)
                kv.Value.RemoveRange(0, kv.Value.Count - MaxCmdPerBrowser);
            if (kv.Value.Count == 0) empty.Add(kv.Key);
        }
        foreach (var k in empty) _cmdQueues.Remove(k);
    }

    private void EnqueueCommand(Dictionary<string, object> cmd)
    {
        string browserId = GetStr(cmd, "browserId");
        string action = GetStr(cmd, "action");
        if (string.IsNullOrEmpty(browserId) || string.IsNullOrEmpty(action)) return;

        int? tabId = null;
        if (cmd.ContainsKey("tabId") && cmd["tabId"] != null)
        {
            int ti;
            if (int.TryParse(cmd["tabId"].ToString(), out ti)) tabId = ti;
        }
        object val = cmd.ContainsKey("value") ? cmd["value"] : null;

        List<TaskCompletionSource<bool>> toWake = null;
        lock (_lock)
        {
            var entry = new CmdEntry
            {
                Seq = ++_globalCmdSeq,
                TabId = tabId,
                Action = action,
                Value = val,
                Ts = NowMs()
            };
            List<CmdEntry> q;
            if (!_cmdQueues.TryGetValue(browserId, out q))
            {
                q = new List<CmdEntry>();
                _cmdQueues[browserId] = q;
            }
            q.Add(entry);
            if (q.Count > MaxCmdPerBrowser) q.RemoveRange(0, q.Count - MaxCmdPerBrowser);

            List<TaskCompletionSource<bool>> ws;
            if (_waiters.TryGetValue(browserId, out ws) && ws.Count > 0)
            {
                toWake = new List<TaskCompletionSource<bool>>(ws);
                _waiters.Remove(browserId);
            }
        }
        if (toWake != null)
        {
            foreach (var w in toWake) w.TrySetResult(true);
        }
    }

    private async Task<Dictionary<string, object>> ReadJsonDictAsync(HttpListenerRequest req, int maxBytes)
    {
        using (var ms = new MemoryStream())
        {
            byte[] buf = new byte[8192];
            int total = 0;
            while (true)
            {
                int n = await req.InputStream.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false);
                if (n <= 0) break;
                total += n;
                if (total > maxBytes) throw new InvalidOperationException("Body too large");
                ms.Write(buf, 0, n);
            }
            string raw = Encoding.UTF8.GetString(ms.ToArray()).Trim();
            if (string.IsNullOrEmpty(raw)) return new Dictionary<string, object>();
            return _json.Deserialize<Dictionary<string, object>>(raw);
        }
    }

    private static string GetStr(Dictionary<string, object> d, string key)
    {
        object v;
        if (d == null || !d.TryGetValue(key, out v) || v == null) return "";
        return v.ToString();
    }

    private static int GetInt(Dictionary<string, object> d, string key, int def = 0)
    {
        object v;
        if (d == null || !d.TryGetValue(key, out v) || v == null) return def;
        double dv;
        if (double.TryParse(v.ToString(), out dv) && !double.IsNaN(dv) && !double.IsInfinity(dv))
            return (int)Math.Round(dv);
        return def;
    }

    private static long GetLong(Dictionary<string, object> d, string key, long def = 0)
    {
        object v;
        if (d == null || !d.TryGetValue(key, out v) || v == null) return def;
        double dv;
        if (double.TryParse(v.ToString(), out dv) && !double.IsNaN(dv) && !double.IsInfinity(dv))
            return (long)Math.Round(dv);
        return def;
    }

    private static bool GetBool(Dictionary<string, object> d, string key)
    {
        object v;
        if (d == null || !d.TryGetValue(key, out v) || v == null) return false;
        if (v is bool) return (bool)v;
        return string.Equals(v.ToString(), "true", StringComparison.OrdinalIgnoreCase);
    }

    private static string Trunc(string s, int max) { return string.IsNullOrEmpty(s) ? "" : (s.Length > max ? s.Substring(0, max) : s); }

    private static readonly Regex YtThumbRx = new Regex(@"^/vi(?:_webp)?/([A-Za-z0-9_-]{6,20})/", RegexOptions.Compiled);

    private static string NormalizeThumbUrl(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        Uri u;
        if (!Uri.TryCreate(raw, UriKind.Absolute, out u)) return "";
        if (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp) return "";
        if (u.Host.Equals("i.ytimg.com", StringComparison.OrdinalIgnoreCase) || u.Host.Equals("img.youtube.com", StringComparison.OrdinalIgnoreCase))
        {
            var m = YtThumbRx.Match(u.AbsolutePath);
            if (m.Success) return "https://i.ytimg.com/vi/" + m.Groups[1].Value + "/default.jpg";
        }
        return raw;
    }

    private TabInfo NormalizeTab(string browserId, string browser, Dictionary<string, object> t, long now)
    {
        if (t == null || !t.ContainsKey("tabId")) return null;
        int tabId = GetInt(t, "tabId", -1);
        if (tabId < 0) return null;

        string artUrl = NormalizeThumbUrl(GetStr(t, "artUrl"));
        if (!string.IsNullOrEmpty(artUrl)) EnsureThumbFetch(artUrl);

        int durMs = Math.Max(0, GetInt(t, "durMs", 0));
        int posMs = Math.Max(0, GetInt(t, "posMs", 0));
        int vol = Math.Max(0, Math.Min(100, GetInt(t, "volume", 100)));
        long updatedAt = GetLong(t, "updatedAt", now);
        long lastActiveAt = GetLong(t, "lastActiveAt", updatedAt);
        string site = Trunc(GetStr(t, "site"), 40);
        string artist = Trunc(GetStr(t, "artist"), 100);
        if (string.IsNullOrEmpty(artist)) artist = !string.IsNullOrEmpty(site) ? site : browser;

        return new TabInfo
        {
            Id = browserId + ":" + tabId,
            BrowserId = browserId,
            Browser = browser,
            TabId = tabId,
            WindowId = GetInt(t, "windowId", 0),
            Title = Trunc(GetStr(t, "title"), 180),
            Artist = artist,
            Site = site,
            Playing = GetBool(t, "playing"),
            Audible = GetBool(t, "audible"),
            PosMs = posMs,
            DurMs = durMs,
            CanSeek = GetBool(t, "canSeek") && durMs > 0,
            Volume = vol,
            Muted = GetBool(t, "muted"),
            IsLive = GetBool(t, "isLive"),
            ArtUrl = artUrl,
            UpdatedAt = updatedAt,
            LastActiveAt = lastActiveAt
        };
    }

    private void EnsureThumbFetch(string url)
    {
        long now = NowMs();
        lock (_lock)
        {
            ThumbEntry cached;
            if (_thumbCache.TryGetValue(url, out cached) && now - cached.At < ThumbTtlMs) return;
            if (!_thumbInFlight.Add(url)) return;
        }
        Task.Run(async () =>
        {
            try
            {
                using (var cts = new CancellationTokenSource(2500))
                using (var resp = await _http.GetAsync(url, cts.Token).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode) return;
                    string ct = resp.Content.Headers.ContentType != null ? (resp.Content.Headers.ContentType.MediaType ?? "").ToLowerInvariant() : "";
                    if (!ct.StartsWith("image/")) return;
                    if (resp.Content.Headers.ContentLength.HasValue && resp.Content.Headers.ContentLength.Value > MaxThumbBytes) return;
                    byte[] bytes = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if (bytes.Length == 0 || bytes.Length > MaxThumbBytes) return;
                    string dataUri = "data:" + (string.IsNullOrEmpty(ct) ? "image/jpeg" : ct) + ";base64," + Convert.ToBase64String(bytes);
                    string hash;
                    using (var sha = SHA1.Create())
                        hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant().Substring(0, 8);

                    lock (_lock)
                    {
                        _thumbCache[url] = new ThumbEntry { DataUri = dataUri, Hash = hash, At = NowMs() };
                        PruneThumbsLocked();
                    }
                    SchedulePush(true);
                }
            }
            catch { }
            finally
            {
                lock (_lock) _thumbInFlight.Remove(url);
            }
        });
    }

    private void PruneThumbsLocked()
    {
        long now = NowMs();
        var stale = _thumbCache.Where(kv => now - kv.Value.At > ThumbTtlMs).Select(kv => kv.Key).ToList();
        foreach (var k in stale) _thumbCache.Remove(k);
        while (_thumbCache.Count > MaxThumbCache)
        {
            var oldest = _thumbCache.OrderBy(kv => kv.Value.At).First().Key;
            _thumbCache.Remove(oldest);
        }
    }

    private void SchedulePush(bool force)
    {
        if (force) Interlocked.Exchange(ref _pushPendingForce, 1);
        if (Interlocked.Exchange(ref _pushTimerArmed, 1) == 1) return;
        Task.Run(async () =>
        {
            await Task.Delay(120).ConfigureAwait(false);
            Interlocked.Exchange(ref _pushTimerArmed, 0);
            bool f = Interlocked.Exchange(ref _pushPendingForce, 0) == 1;
            await DoPushAsync(f).ConfigureAwait(false);
        });
    }

    private int CurrentTabCount()
    {
        long now = NowMs();
        lock (_lock)
        {
            int count = 0;
            foreach (var b in _browsers.Values)
                if (now - b.SeenAt <= BrowserStaleMs) count += b.Tabs.Count;
            return count;
        }
    }

    private async Task DoPushAsync(bool force)
    {
        if (Interlocked.Exchange(ref _pushingMedia, 1) == 1)
        {
            Interlocked.Exchange(ref _pushAgain, 1);
            if (force) Interlocked.Exchange(ref _pushPendingForce, 1);
            return;
        }
        try
        {
            long now = NowMs();
            var activeBrowsers = new HashSet<string>(StringComparer.Ordinal);
            var allTabs = new List<TabInfo>();
            var thumbLookup = new Dictionary<string, ThumbEntry>(StringComparer.Ordinal);

            lock (_lock)
            {
                var stale = _browsers.Where(kv => now - kv.Value.SeenAt > BrowserStaleMs).Select(kv => kv.Key).ToList();
                foreach (var k in stale) _browsers.Remove(k);

                foreach (var b in _browsers.Values)
                {
                    if (!string.IsNullOrEmpty(b.Browser)) activeBrowsers.Add(b.Browser);
                    allTabs.AddRange(b.Tabs);
                }
                foreach (var kv in _thumbCache)
                    if (now - kv.Value.At < ThumbTtlMs) thumbLookup[kv.Key] = kv.Value;
            }

            allTabs.Sort((a, b) =>
            {
                if (a.Playing != b.Playing) return a.Playing ? -1 : 1;
                if (a.Audible != b.Audible) return a.Audible ? -1 : 1;
                if (a.LastActiveAt != b.LastActiveAt) return b.LastActiveAt.CompareTo(a.LastActiveAt);
                return a.TabId.CompareTo(b.TabId);
            });

            var picked = allTabs.Take(MaxTabs).ToList();
            var wireTabs = picked.Select(t => new Dictionary<string, object>
            {
                { "id", t.Id },
                { "browserId", t.BrowserId },
                { "browser", t.Browser },
                { "tabId", t.TabId },
                { "windowId", t.WindowId },
                { "title", t.Title },
                { "artist", t.Artist },
                { "site", t.Site },
                { "playing", t.Playing },
                { "posMs", t.PosMs },
                { "durMs", t.DurMs },
                { "canSeek", t.CanSeek },
                { "volume", t.Volume },
                { "muted", t.Muted },
                { "isLive", t.IsLive },
                { "artData", "" },
                { "artHash", "" },
                { "updatedAt", t.UpdatedAt }
            }).ToList();

            var browserList = activeBrowsers.ToArray();
            var payloadObj = new Dictionary<string, object>
            {
                { "hub", true },
                { "ts", now },
                { "activeBrowsers", browserList },
                { "tabs", wireTabs }
            };

            // Attach cached thumbnails while keeping UTF-8 JSON strictly <= MaxPayloadBytes
            int bytes = Encoding.UTF8.GetByteCount(_json.Serialize(payloadObj));
            for (int i = 0; i < picked.Count; i++)
            {
                string url = picked[i].ArtUrl;
                ThumbEntry te;
                if (string.IsNullOrEmpty(url) || !thumbLookup.TryGetValue(url, out te)) continue;
                int extra = te.DataUri.Length + te.Hash.Length + 12;
                if (bytes + extra > MaxPayloadBytes) continue;
                wireTabs[i]["artData"] = te.DataUri;
                wireTabs[i]["artHash"] = te.Hash;
                bytes += extra;
            }

            string bodyJson = _json.Serialize(payloadObj);
            string sig = _json.Serialize(new
            {
                activeBrowsers = browserList,
                tabs = wireTabs.Select(w => new object[] {
                    w["id"], w["title"], w["artist"], w["playing"], w["durMs"], w["volume"], w["muted"], w["isLive"], w["artHash"]
                }).ToArray()
            });

            bool posJump = false;
            bool isEmpty = picked.Count == 0;
            bool shouldPush;
            lock (_lock)
            {
                foreach (var t in picked)
                {
                    ExpectedPos prev;
                    if (!_lastExpectedPos.TryGetValue(t.Id, out prev)) { posJump = true; continue; }
                    long dt = prev.Playing ? Math.Max(0, now - prev.At) : 0;
                    if (Math.Abs(t.PosMs - (prev.PosMs + dt)) > 1500) { posJump = true; break; }
                }
                bool changed = sig != _lastPushSig || posJump;
                // Zero-churn idle mode: when empty and already pushed (or locked), skip heartbeat writes!
                bool needHeartbeat = !isEmpty && !_pcLocked && (now - _lastPushAt >= HeartbeatPushMs);
                shouldPush = force || changed || needHeartbeat || (isEmpty && !_lastPushedEmpty);
            }
            if (!shouldPush) return;

            using (var content = new StringContent(bodyJson, Encoding.UTF8, "application/json"))
            using (var resp = await _http.PostAsync(AgentBase + "/api/push/browser_media?ttl=60", content).ConfigureAwait(false))
            {
                if (resp.IsSuccessStatusCode)
                {
                    _agentOk = true;
                    var nextPos = new Dictionary<string, ExpectedPos>(StringComparer.Ordinal);
                    foreach (var t in picked)
                        nextPos[t.Id] = new ExpectedPos { PosMs = t.PosMs, Playing = t.Playing, At = t.UpdatedAt > 0 ? t.UpdatedAt : now };
                    lock (_lock)
                    {
                        _lastPushAt = now;
                        _lastPushSig = sig;
                        _lastPushedEmpty = isEmpty;
                        _lastExpectedPos = nextPos;
                    }
                }
                else
                {
                    _agentOk = false;
                }
            }
        }
        catch
        {
            _agentOk = false;
        }
        finally
        {
            Interlocked.Exchange(ref _pushingMedia, 0);
            if (Interlocked.Exchange(ref _pushAgain, 0) == 1)
            {
                bool f = Interlocked.Exchange(ref _pushPendingForce, 0) == 1;
                var _ = Task.Run(async () => { await Task.Delay(80).ConfigureAwait(false); await DoPushAsync(f).ConfigureAwait(false); });
            }
        }
    }

    private async Task MaintenanceLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(2000, ct).ConfigureAwait(false); }
            catch { break; }

            long now = NowMs();
            bool changed = false;
            bool needLockRetry;
            bool targetLock = _pcLocked;
            int tabCount;
            lock (_lock)
            {
                var stale = _browsers.Where(kv => now - kv.Value.SeenAt > BrowserStaleMs).Select(kv => kv.Key).ToList();
                if (stale.Count > 0)
                {
                    foreach (var k in stale) _browsers.Remove(k);
                    changed = true;
                }
                PruneCmdQueuesLocked(now - CmdTtlMs);
                needLockRetry = !_lastPushedLocked.HasValue || _lastPushedLocked.Value != targetLock;
                tabCount = _browsers.Values.Sum(b => b.Tabs.Count);
            }

            if (needLockRetry) await PushPcLockedAsync().ConfigureAwait(false);
            if (changed || (tabCount > 0 && !_pcLocked && now - _lastPushAt >= HeartbeatPushMs))
                await DoPushAsync(changed).ConfigureAwait(false);
        }
    }

    private async Task CommandPollLoopAsync(CancellationToken ct)
    {
        // Seed lastCmdId once so stale commands are never replayed on hub start
        try
        {
            using (var resp = await _http.GetAsync(AgentBase + "/api/push/browser_media_cmd", ct).ConfigureAwait(false))
            {
                if (resp.IsSuccessStatusCode)
                {
                    _agentOk = true;
                    string txt = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var item = _json.Deserialize<Dictionary<string, object>>(txt);
                    var cmd = ExtractCmd(item);
                    if (cmd != null)
                    {
                        string id = GetStr(cmd, "id");
                        if (!string.IsNullOrEmpty(id)) _lastCmdId = id;
                    }
                }
            }
        }
        catch { }

        while (!ct.IsCancellationRequested)
        {
            int tabs = CurrentTabCount();
            int delayMs = _pcLocked ? 2000 : (tabs == 0 ? 2500 : 250);
            try { await Task.Delay(delayMs, ct).ConfigureAwait(false); }
            catch { break; }

            if (_pcLocked) continue;

            try
            {
                using (var resp = await _http.GetAsync(AgentBase + "/api/push/browser_media_cmd", ct).ConfigureAwait(false))
                {
                    if (resp.StatusCode == HttpStatusCode.NotFound) { _agentOk = true; continue; }
                    if (!resp.IsSuccessStatusCode) { _agentOk = false; continue; }
                    _agentOk = true;
                    string txt = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var item = _json.Deserialize<Dictionary<string, object>>(txt);
                    if (item == null) continue;
                    long at = GetLong(item, "at", 0);
                    if (NowMs() - at > 10000) continue;
                    var cmd = ExtractCmd(item);
                    if (cmd == null) continue;
                    string id = GetStr(cmd, "id");
                    if (string.IsNullOrEmpty(id) || id == _lastCmdId) continue;
                    _lastCmdId = id;
                    EnqueueCommand(cmd);
                }
            }
            catch
            {
                _agentOk = false;
            }
        }
    }

    private Dictionary<string, object> ExtractCmd(Dictionary<string, object> item)
    {
        object raw;
        if (item == null || !item.TryGetValue("data", out raw) || raw == null) return null;
        var dict = raw as Dictionary<string, object>;
        if (dict != null) return dict;
        var s = raw as string;
        if (s != null)
        {
            try { return _json.Deserialize<Dictionary<string, object>>(s); }
            catch { return null; }
        }
        return null;
    }
}
