using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using F = System.Windows.Forms;

partial class Bloom
{
    const string repo = "39mikuqwq-rgb/PodBloom";
    const string updateSettings = @"Software\PodBloom";
    static readonly Version localVersion = Assembly.GetExecutingAssembly().GetName().Version;
    const int maxSize = 32 * 1024 * 1024;
    class ReleaseInfo
    {
        public string tag_name { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public Asset[] assets { get; set; }
    }
    class Asset
    {
        public string name { get; set; }
        public string digest { get; set; }
        public int size { get; set; }
        public string browser_download_url { get; set; }
        public Version version;
    }
    static Asset ParseRelease(string json, Version current)
    {
        var info = new JavaScriptSerializer().Deserialize<ReleaseInfo>(json);
        Version v;
        if (info == null || info.draft || info.prerelease ||
            !Regex.IsMatch(info.tag_name ?? "", @"\Av?[0-9]+\.[0-9]+\.[0-9]+\z") ||
            !Version.TryParse(info.tag_name.TrimStart('v') + ".0", out v))
            throw new InvalidDataException("无法识别正式版标签。");
        if (v <= current)
            return null;
        string url = "https://github.com/" + repo + "/releases/download/" + info.tag_name + "/PodBloom.exe";
        foreach (var item in info.assets ?? new Asset[0])
        {
            if (item.name == "PodBloom.exe" && item.browser_download_url == url && item.size > 0 &&
                item.size <= maxSize && Regex.IsMatch(item.digest ?? "", @"\Asha256:[0-9a-fA-F]{64}\z"))
            {
                item.version = v;
                return item;
            }
        }
        throw new InvalidDataException("新版尚未提供可校验的 PodBloom.exe，请稍后重试。");
    }
    static async Task<byte[]> Fetch(string url, int limit)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        using (var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }))
        {
            client.Timeout = TimeSpan.FromSeconds(limit > 1048576 ? 100 : 20);
            client.MaxResponseContentBufferSize = limit;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("PodBloom/" + localVersion.ToString(3));
            var uri = new Uri(url);
            for (int i = 0; i < 4; i++)
            {
                using (var response = await client.GetAsync(uri).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.OK)
                        return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if ((int)response.StatusCode < 300 || (int)response.StatusCode >= 400 ||
                        response.Headers.Location == null)
                        throw new IOException("GitHub 返回 HTTP " + (int)response.StatusCode + "，请稍后重试。");
                    uri = new Uri(uri, response.Headers.Location);
                    if (uri.Scheme != "https" || !uri.IsDefaultPort ||
                        (uri.Host != "github.com" && uri.Host != "release-assets.githubusercontent.com" &&
                         uri.Host != "objects.githubusercontent.com"))
                        throw new InvalidDataException("下载地址校验失败。");
                }
            }
            throw new IOException("下载重定向次数过多。");
        }
    }
    static async Task<Asset> Latest(Version current)
    {
        var data =
            await Fetch("https://api.github.com/repos/" + repo + "/releases/latest", 1048576).ConfigureAwait(false);
        return ParseRelease(System.Text.Encoding.UTF8.GetString(data), current);
    }
    static void Verify(byte[] data, Asset asset)
    {
        using (var sha = SHA256.Create())
        {
            string digest = "sha256:" + BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
            if (data.Length != asset.size || !digest.Equals(asset.digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("安装包大小或 SHA-256 校验失败，已取消更新。");
        }
    }
    static void Install(byte[] data, Asset asset)
    {
        Verify(data, asset);
        string ticket = Guid.NewGuid().ToString("N");
        string backup = exe + "." + ticket + ".old", stage = exe + "." + ticket + ".tmp";
        using (var ready = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\PodBloom.Ready." + ticket))
        {
            try
            {
                using (var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(data, 0, data.Length);
                    stream.Flush(true);
                }
                var id = AssemblyName.GetAssemblyName(stage);
                if (id.Name != Assembly.GetExecutingAssembly().GetName().Name || id.Version != asset.version)
                    throw new InvalidDataException("程序名称或版本与发布信息不符。");
                File.Move(exe, backup);
                bool moved = false;
                try
                {
                    File.Move(stage, exe);
                    moved = true;
                    using (var child = Process.Start(
                               new ProcessStartInfo(exe, "/updated " + ticket) { UseShellExecute = false }))
                    {
                        for (int i = 0; i < 200; i++)
                        {
                            if (ready.WaitOne(100))
                                return;
                            if (child.HasExited)
                                break;
                        }
                        if (!child.HasExited)
                            child.Kill();
                        throw new IOException("新版未能启动，已取消更新。");
                    }
                }
                catch
                {
                    if (moved)
                        File.Move(exe, stage);
                    File.Move(backup, exe);
                    throw;
                }
            }
            finally
            {
                try
                {
                    File.Delete(stage);
                }
                catch (IOException)
                {
                }
            }
        }
    }
    static bool FinishUpdate(string ticket)
    {
        Guid key;
        if (!Guid.TryParseExact(ticket, "N", out key))
            return false;
        using (var ready = EventWaitHandle.OpenExisting(@"Local\PodBloom.Ready." + ticket)) ready.Set();
        string backup = exe + "." + ticket + ".old";
        for (int i = 0; i < 300; i++)
        {
            try
            {
                File.Delete(backup);
                return true;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            Thread.Sleep(100);
        }
        return true;
    }

    F.ToolStripMenuItem checkItem, installItem, autoItem;
    bool checking, installing;
    Asset available;
    DateTime checkedAt;
    readonly DispatcherTimer updateTimer = new DispatcherTimer();
    static object Preference(string name, object fallback)
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\" + updateSettings, name, fallback) ?? fallback;
        }
        catch
        {
            return fallback;
        }
    }
    static void SavePreference(string name, object value)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(updateSettings)) key.SetValue(name, value);
    }
    void SetupUpdates(F.ContextMenuStrip menu)
    {
        menu.Items.Add(new F.ToolStripSeparator());
        installItem = new F.ToolStripMenuItem { Visible = false };
        installItem.Click += (s, e) => Upgrade();
        tray.BalloonTipClicked += (s, e) => { if (available != null && !checking) Upgrade(); };
        menu.Items.Add(installItem);
        checkItem = new F.ToolStripMenuItem("检查更新…   v" + localVersion.ToString(3));
        checkItem.Click += (s, e) => Check(true);
        menu.Items.Add(checkItem);
        autoItem = new F.ToolStripMenuItem("自动检查更新") { Checked = Preference("AutoCheck", 1).ToString() != "0" };
        autoItem.Click += (s, e) =>
        {
            try
            {
                SavePreference("AutoCheck", autoItem.Checked ? 0 : 1);
                autoItem.Checked = !autoItem.Checked;
                if (autoItem.Checked)
                    Check(false);
            }
            catch
            {
                MessageBox.Show("无法保存设置。", "PodBloom");
            }
        };
        menu.Items.Add(autoItem);
        menu.Items.Add(new F.ToolStripSeparator());
        updateTimer.Interval = TimeSpan.FromSeconds(15);
        updateTimer.Tick += (s, e) =>
        {
            updateTimer.Interval = TimeSpan.FromHours(1);
            long ticks;
            if (!autoItem.Checked)
                return;
            if (DateTime.UtcNow >= checkedAt && DateTime.UtcNow - checkedAt < TimeSpan.FromDays(1))
                return;
            long ago = DateTime.UtcNow.Ticks;
            if (long.TryParse(Preference("LastCheck", "0").ToString(), out ticks) && ticks >= 0)
                ago -= ticks;
            if (ago >= 0 && ago < TimeSpan.TicksPerDay)
                return;
            Check(false);
        };
        updateTimer.Start();
        if (updated)
            tray.ShowBalloonTip(5000, "PodBloom 已更新", "当前版本 v" + localVersion.ToString(3), F.ToolTipIcon.Info);
    }
    async void Check(bool manual)
    {
        if (checking || installing || quit)
            return;
        checking = true;
        checkItem.Enabled = installItem.Enabled = false;
        checkItem.Text = "正在检查更新…";
        try
        {
            var result = await Task.Run(() => Latest(localVersion));
            if (quit || (!manual && !autoItem.Checked))
                return;
            available = result;
            installItem.Visible = result != null;
            try
            {
                checkedAt = DateTime.UtcNow;
                SavePreference("LastCheck", result == null ? checkedAt.Ticks.ToString() : "0");
            }
            catch
            {
            }
            if (result != null)
            {
                string tag = "v" + result.version.ToString(3);
                installItem.Text = "立即更新至 " + tag;
                if (manual)
                {
                    if (MessageBox.Show("发现 PodBloom " + tag + "。现在下载并重启程序吗？", "PodBloom 更新",
                                        MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                        Upgrade();
                }
                else
                    tray.ShowBalloonTip(8000, "PodBloom " + tag + " 可用", "点击此通知即可下载更新并重启 PodBloom。",
                                        F.ToolTipIcon.Info);
            }
            else if (manual)
                MessageBox.Show("当前已是最新版本 v" + localVersion.ToString(3) + "。", "PodBloom");
        }
        catch (Exception ex)
        {
            if (manual && !quit)
                MessageBox.Show("检查失败，请确认可以访问 GitHub。\n" + ex.Message, "PodBloom");
        }
        finally
        {
            checking = false;
            checkItem.Text = "检查更新…   v" + localVersion.ToString(3);
            checkItem.Enabled = installItem.Enabled = !installing;
        }
    }
    async void Upgrade()
    {
        if (installing || quit || available == null)
            return;
        var asset = available;
        installing = true;
        installItem.Enabled = checkItem.Enabled = false;
        installItem.Text = "正在下载并校验…";
        try
        {
            await Task.Run(async () =>
                           {
                               var data = await Fetch(asset.browser_download_url, asset.size);
                               Install(data, asset);
                           });
        }
        catch (Exception ex)
        {
            installing = false;
            installItem.Enabled = checkItem.Enabled = true;
            installItem.Text = "重试更新至 v" + asset.version.ToString(3);
            MessageBox.Show("更新未完成。请确认网络正常，且程序所在文件夹可写。\n" + ex.Message, "PodBloom");
            return;
        }
        ExitApp();
    }
    static bool updated;
    void ExitApp()
    {
        quit = true;
        updateTimer.Stop();
        try
        {
            if (scan != null)
                scan.Stop();
        }
        catch
        {
        }
        tray.Dispose();
        Application.Current.Shutdown();
    }
}
