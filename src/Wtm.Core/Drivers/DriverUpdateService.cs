using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Wtm.Core.Drivers;

/// <summary>联网检索到的一条驱动更新。</summary>
public class DriverUpdateInfo
{
    public string Title { get; set; } = "";
    public string Kb { get; set; } = "";
    public bool IsInstalled { get; set; }
}

/// <summary>
/// 联网驱动更新服务：通过 Windows 更新 COM 接口（Microsoft.Update.Session）
/// 从微软 Windows Update 驱动库检索并安装已批准的驱动更新——
/// 这就是系统在设置里"检查更新→可选更新→驱动程序更新"背后走的同一通道。
/// 说明：检索/下载安装仅向微软 Windows Update 提交本机硬件 ID，属该系统机制
/// 固有行为，不采集、不上传其他个人数据。安装需要管理员权限。
/// 兼容性：部分机器（如组策略排除了 WU 驱动分发的 Insider 机器）会拒绝
/// IsDriver 检索条件（0x80240032），此时自动降级为全量待更新检索 +
/// 本地按更新类型（Type=="Driver"）过滤。
/// </summary>
[SupportedOSPlatform("windows")]
public class DriverUpdateService
{
    private const string CritDriver = "IsApproved=1 AND IsDriver=1 AND IsInstalled=0";
    private const string CritPendingAll = "IsInstalled=0";

    /// <summary>最近一次检索的补充说明（如触发降级过滤时给出原因）。</summary>
    public string? LastNote { get; private set; }

    /// <summary>当前进程是否具备管理员权限（P/Invoke 避免额外依赖）。</summary>
    [DllImport("shell32.dll")]
    private static extern bool IsUserAnAdmin();

    public bool IsAdmin
    {
        get { try { return IsUserAnAdmin(); } catch { return false; } }
    }

    /// <summary>本机是否有可用网络（读系统网络状态，不主动外连探测）。</summary>
    public bool IsOnline()
    {
        try { return NetworkInterface.GetIsNetworkAvailable(); }
        catch { return false; }
    }

    private static dynamic CreateCom(string progId)
    {
        var t = Type.GetTypeFromProgID(progId)
            ?? throw new InvalidOperationException($"本机缺少组件 {progId}。");
        return Activator.CreateInstance(t)!;
    }

    // IUpdate.Type 为枚举数值：0=WebBrowser 1=Developer 2=Driver 3=Software ...
    // 实测本机驱动更新返回 2；个别环境可能返回字符串，两种形态都兼容。
    private static bool IsDriverUpdate(dynamic u)
    {
        try
        {
            object? t = u.Type;
            if (t is int i) return i == 2;
            if (t is string s) return s.Equals("Driver", StringComparison.OrdinalIgnoreCase) || s == "2";
            return false;
        }
        catch { return false; }
    }

    /// <summary>
    /// 取得"未安装的驱动更新"集合。优先用驱动专项检索；若被系统策略拒绝
    /// （常见 HResult 0x80240032），降级为全量检索后本地过滤 Type=="Driver"。
    /// </summary>
    private dynamic GetPendingDriverUpdates(dynamic searcher)
    {
        LastNote = null;
        try
        {
            return searcher.Search(CritDriver).Updates;
        }
        catch (COMException)
        {
            LastNote = "本机系统策略不支持驱动专项检索（常见于预览版/组策略排除驱动更新），" +
                       "已改用兼容方式检索全部待更新项并本地筛选驱动类更新。";
            dynamic all = searcher.Search(CritPendingAll).Updates;
            dynamic filtered = CreateCom("Microsoft.Update.UpdateColl");
            int n = (int)all.Count;
            for (int i = 0; i < n; i++)
            {
                dynamic u = all.Item[i];
                if (IsDriverUpdate(u)) filtered.Add(u);
            }
            return filtered;
        }
    }

    /// <summary>联网检索尚未安装的驱动更新列表。耗时可达 1~2 分钟。</summary>
    public List<DriverUpdateInfo> SearchDriverUpdates()
    {
        dynamic session = CreateCom("Microsoft.Update.Session");
        dynamic searcher = session.CreateUpdateSearcher();
        dynamic updates = GetPendingDriverUpdates(searcher);

        var list = new List<DriverUpdateInfo>();
        int count = (int)updates.Count;
        for (int i = 0; i < count; i++)
        {
            dynamic u = updates.Item[i];
            string kb = "";
            try { if ((int)u.KBArticleIDs.Count > 0) kb = (string)u.KBArticleIDs.Item[0]; } catch { }
            list.Add(new DriverUpdateInfo
            {
                Title = (string)u.Title,
                Kb = kb,
                IsInstalled = (bool)u.IsInstalled,
            });
        }
        return list;
    }

    /// <summary>下载并安装全部尚未安装的驱动更新（需管理员）。</summary>
    public DriverOpResult DownloadAndInstallDriverUpdates()
    {
        var res = new DriverOpResult { Command = "Windows Update 驱动检索下载安装" };
        try
        {
            if (!IsAdmin)
            {
                res.Output = "当前不是管理员权限，无法安装驱动更新。请先点击「以管理员重启」。";
                return res;
            }
            if (!IsOnline())
            {
                res.Output = "本机当前不可联网。";
                return res;
            }
            dynamic session = CreateCom("Microsoft.Update.Session");
            dynamic searcher = session.CreateUpdateSearcher();
            dynamic updates = GetPendingDriverUpdates(searcher);
            int count = (int)updates.Count;
            if (count == 0)
            {
                res.Success = true;
                res.Output = "联网检查完成：Windows 更新驱动库中没有发现待安装的驱动更新。";
                if (LastNote != null) res.Output += "\n" + LastNote;
                return res;
            }

            var sb = new StringBuilder();
            sb.AppendLine($"检索到 {count} 条待安装驱动更新，开始下载...");
            dynamic downloader = session.CreateUpdateDownloader();
            downloader.Updates = updates;
            dynamic dResult = downloader.Download();
            int dCode = (int)dResult.ResultCode;
            sb.AppendLine($"下载结束，结果代码 {dCode}（0=成功，5=部分成功）。");

            sb.AppendLine("开始安装...");
            dynamic installer = session.CreateUpdateInstaller();
            installer.Updates = updates;
            dynamic iResult = installer.Install();
            int iCode = (int)iResult.ResultCode;
            sb.AppendLine($"安装结束，结果代码 {iCode}（0=成功，2=需重启，3=失败）。");
            for (int i = 0; i < count; i++)
            {
                dynamic u = updates.Item[i];
                bool installed = false;
                try { installed = (bool)u.IsInstalled; } catch { }
                sb.AppendLine($"  [{(installed ? "已装" : "未装")}] {u.Title}");
            }
            if (LastNote != null) sb.AppendLine(LastNote);
            res.Success = iCode is 0 or 2;
            res.ExitCode = iCode;
            res.Output = sb.ToString().Trim();
            return res;
        }
        catch (COMException cex)
        {
            res.Output = $"Windows 更新接口调用失败：0x{cex.HResult:X8} {cex.Message}";
            return res;
        }
        catch (Exception ex)
        {
            res.Output = "联网更新失败：" + ex.Message;
            return res;
        }
    }

    /// <summary>以管理员权限重新启动本程序（UAC 弹窗由系统处理）。</summary>
    public static bool RestartAsAdmin(string exePath)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Verb = "runas",
            };
            System.Diagnostics.Process.Start(psi);
            return true;
        }
        catch { return false; }
    }
}
