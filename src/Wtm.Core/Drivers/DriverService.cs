using System.Diagnostics;
using System.Text;
using Wtm.Core.Models;
using Wtm.Core.Wmi;

namespace Wtm.Core.Drivers;

/// <summary>驱动操作结果。</summary>
public class DriverOpResult
{
    public bool Success { get; set; }
    public int ExitCode { get; set; }
    public string Output { get; set; } = "";
    public string Command { get; set; } = "";
}

/// <summary>
/// 驱动管理服务：
/// - 枚举已安装驱动（Win32_PnPSignedDriver）
/// - 离线驱动仓库硬件 ID 匹配（解析 INF 的 [Models] 段）
/// - 通过 pnputil 完成枚举/添加/安装/删除
/// 所有对外部命令的调用都用参数化 ArgumentList，不做字符串拼接注入。
/// </summary>
public class DriverService
{
    private readonly WmiQueryService _wmi = new();

    public List<DriverRecord> ListInstalledDrivers()
    {
        // 注意：DriverProviderName 在部分 Win11 版本上普遍为空，不能用作过滤条件。
        // 另外字段名 Class 是 WQL 保留字，写进 SELECT 列表会让查询解析失败被静默吞掉，
        // 因此这里用 SELECT *，由映射器按属性名取值，规避保留字与空值过滤两个坑。
        return _wmi.Query<DriverRecord>("SELECT * FROM Win32_PnPSignedDriver");
    }

    /// <summary>
    /// 列出驱动仓库中的第三方（oem*）驱动包。
    /// 优先用 WMI 读取 InfName（语言无关、不受 pnputil 中文输出编码影响），
    /// 比解析 pnputil /enum-drivers 文本更稳定。
    /// </summary>
    public List<string> EnumerateDriverStore()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in _wmi.Query<DriverRecord>(
            "SELECT InfName FROM Win32_PnPSignedDriver WHERE InfName LIKE 'oem%'"))
        {
            if (!string.IsNullOrWhiteSpace(d.InfName)) set.Add(d.InfName);
        }
        return set.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// 从已获取的驱动列表内存过滤第三方 oem* 包，避免再扫一遍 Win32_PnPSignedDriver（该查询本身约 14 秒）。
    /// </summary>
    public List<string> EnumerateDriverStore(IEnumerable<DriverRecord> drivers)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in drivers)
        {
            if (!string.IsNullOrWhiteSpace(d.InfName)
                && d.InfName.StartsWith("oem", StringComparison.OrdinalIgnoreCase))
            {
                set.Add(d.InfName);
            }
        }
        return set.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>把 INF 加入驱动仓库并对匹配设备安装。</summary>
    public DriverOpResult AddDriver(string infPath, bool installNow = true, bool force = false)
    {
        if (!File.Exists(infPath))
        {
            return new DriverOpResult { Success = false, ExitCode = -1, Output = "INF 文件不存在: " + infPath };
        }
        var args = new List<string> { "/add-driver", infPath };
        if (installNow) args.Add("/install");
        if (force) args.Add("/force");
        return RunPnputil(args);
    }

    /// <summary>删除指定 OEM INF。</summary>
    public DriverOpResult DeleteDriver(string oemInf, bool removeDevices = false)
    {
        var args = new List<string> { "/delete-driver", oemInf };
        if (removeDevices) args.Add("/uninstall");
        else args.Add("/force");
        return RunPnputil(args);
    }

    /// <summary>扫描目录内所有 INF，返回 (INF, 覆盖的硬件ID集合)，用于离线匹配。</summary>
    public List<(string InfPath, HashSet<string> HardwareIds)> ScanInfRepo(string dir)
    {
        var result = new List<(string, HashSet<string>)>();
        if (!Directory.Exists(dir)) return result;
        foreach (var inf in Directory.EnumerateFiles(dir, "*.inf", SearchOption.AllDirectories))
        {
            var ids = ParseInfHardwareIds(inf);
            if (ids.Count > 0) result.Add((inf, ids));
        }
        return result;
    }

    /// <summary>
    /// 给定设备的硬件 ID 列表，从驱动仓库中匹配最具体的 INF。
    /// 匹配规则：INF 的硬件 ID 与设备 ID 相等，或设备 ID 前缀匹配（去掉 REV 段）。
    /// </summary>
    public string? MatchDriver(List<(string InfPath, HashSet<string> HardwareIds)> repo, IEnumerable<string> deviceIds)
    {
        foreach (var devId in deviceIds)
        {
            var normalized = NormalizeHwId(devId);
            foreach (var (inf, ids) in repo)
            {
                foreach (var infId in ids)
                {
                    if (NormalizeHwId(infId).Equals(normalized, StringComparison.OrdinalIgnoreCase))
                        return inf;
                }
            }
        }
        return null;
    }

    /// <summary>去掉硬件 ID 末尾的 &REV_xx 便于宽松匹配。</summary>
    public static string NormalizeHwId(string hwId)
    {
        int idx = hwId.IndexOf("&REV_", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) idx = hwId.IndexOf("_REV_", StringComparison.OrdinalIgnoreCase);
        return idx > 0 ? hwId.Substring(0, idx) : hwId;
    }

    /// <summary>极简 INF 解析：抓取 [Models*] 段每行的第一个 token 作为硬件 ID。</summary>
    public static HashSet<string> ParseInfHardwareIds(string infPath)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            bool inModels = false;
            foreach (var raw in File.ReadLines(infPath))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";")) continue;
                if (line.StartsWith("["))
                {
                    inModels = line.StartsWith("[models", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!inModels) continue;
                // 形如  %IntelDesc% = IntelEEC, PCI\VEN_8086&DEV_xxxx
                var parts = line.Split('=');
                if (parts.Length < 2) continue;
                var right = parts[1];
                var segs = right.Split(',');
                if (segs.Length >= 2)
                {
                    var id = segs[1].Trim();
                    if (id.Length > 3) ids.Add(id);
                }
            }
        }
        catch
        {
        }
        return ids;
    }

    private static DriverOpResult RunPnputil(IEnumerable<string> args) =>
        RunPnputil(new List<string>(args));

    private static DriverOpResult RunPnputil(string singleArg) =>
        RunPnputil(new List<string> { singleArg });

    private static DriverOpResult RunPnputil(List<string> args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "pnputil.exe",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        var cmdLine = "pnputil " + string.Join(' ', args);
        try
        {
            using var p = Process.Start(psi)!;
            var tOut = Task.Run(() => ConsoleText.ReadAll(p.StandardOutput.BaseStream));
            var tErr = Task.Run(() => ConsoleText.ReadAll(p.StandardError.BaseStream));
            p.WaitForExit(60000);
            string stdout = ConsoleText.Decode(tOut.GetAwaiter().GetResult());
            string stderr = ConsoleText.Decode(tErr.GetAwaiter().GetResult());
            return new DriverOpResult
            {
                Success = p.HasExited && p.ExitCode == 0,
                ExitCode = p.HasExited ? p.ExitCode : -1,
                Output = (stdout + Environment.NewLine + stderr).Trim(),
                Command = cmdLine,
            };
        }
        catch (Exception ex)
        {
            return new DriverOpResult { Success = false, ExitCode = -1, Output = ex.Message, Command = cmdLine };
        }
    }
}
