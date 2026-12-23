using Wtm.Core.Models;

namespace Wtm.Core.Health;

public enum HealthLevel { Good, Warning, Critical, Info }

/// <summary>单条检测结论。</summary>
public class HealthFinding
{
    public HealthLevel Level { get; set; }
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public string Suggestion { get; set; } = "";
}

/// <summary>整体健康评估结果。</summary>
public class HealthReport
{
    public DateTime EvaluatedAt { get; set; } = DateTime.Now;
    public int Score { get; set; } = 100;
    public List<HealthFinding> Findings { get; set; } = new();

    public int CriticalCount => Findings.Count(f => f.Level == HealthLevel.Critical);
    public int WarningCount => Findings.Count(f => f.Level == HealthLevel.Warning);
}

/// <summary>
/// 健康规则引擎：针对磁盘 SMART、存储余量、温度、异常设备、内存一致性等
/// 关键项做阈值判断，输出评分与问题清单。专科毕设定位——规则清晰、可解释、可扩展。
/// </summary>
public class HealthEngine
{
    public HealthReport Evaluate(SystemSnapshot s)
    {
        var r = new HealthReport();

        CheckSmart(s, r);
        CheckDiskFree(s, r);
        CheckTemps(s, r);
        CheckProblemDevices(s, r);
        CheckMemoryConsistency(s, r);
        CheckDiskHealthStatus(s, r);
        CheckBattery(s, r);
        CheckOsBoot(s, r);

        // 评分：起始 100，每个 Critical 扣 25，每个 Warning 扣 8，下限 0
        int score = 100 - r.CriticalCount * 25 - r.WarningCount * 8;
        r.Score = Math.Max(0, Math.Min(100, score));
        r.Findings = r.Findings
            .OrderByDescending(f => f.Level)
            .ThenBy(f => f.Category)
            .ToList();
        return r;
    }

    private static void CheckSmart(SystemSnapshot s, HealthReport r)
    {
        if (s.SmartStatuses.Count == 0)
        {
            r.Findings.Add(new HealthFinding
            {
                Level = HealthLevel.Info,
                Category = "磁盘",
                Title = "未读取到 SMART 预测数据",
                Detail = "部分存储控制器或虚拟磁盘不暴露 MSStorageDriver_FailurePredictStatus。",
                Suggestion = "可用 CrystalDiskInfo 等工具交叉验证物理盘 SMART。",
            });
            return;
        }
        foreach (var sm in s.SmartStatuses.Where(x => x.PredictFailure))
        {
            r.Findings.Add(new HealthFinding
            {
                Level = HealthLevel.Critical,
                Category = "磁盘",
                Title = "磁盘报告 SMART 故障预测",
                Detail = $"{sm.InstanceName} 的 PredictFailure 为真，厂商已判定该盘存在故障前兆。",
                Suggestion = "立即备份重要数据并准备更换该硬盘。",
            });
        }
    }

    private static void CheckDiskFree(SystemSnapshot s, HealthReport r)
    {
        foreach (var d in s.LogicalDisks)
        {
            if (d.Size == 0) continue;
            double freePct = d.FreeSpace * 100.0 / d.Size;
            if (freePct < 5)
            {
                r.Findings.Add(new HealthFinding
                {
                    Level = HealthLevel.Critical,
                    Category = "存储",
                    Title = $"{d.DeviceID} 剩余空间严重不足",
                    Detail = $"剩余 {Fmt(d.FreeSpace)}，占比 {freePct:F1}%。",
                    Suggestion = "清理临时文件或转移数据，避免系统盘写满导致故障。",
                });
            }
            else if (freePct < 15)
            {
                r.Findings.Add(new HealthFinding
                {
                    Level = HealthLevel.Warning,
                    Category = "存储",
                    Title = $"{d.DeviceID} 剩余空间偏低",
                    Detail = $"剩余 {Fmt(d.FreeSpace)}，占比 {freePct:F1}%。",
                    Suggestion = "建议清理，保持 15% 以上余量以利于更新与虚拟内存。",
                });
            }
        }
    }

    private static void CheckTemps(SystemSnapshot s, HealthReport r)
    {
        foreach (var t in s.ThermalZones)
        {
            int c = (int)t.CurrentTemperature;
            if (c >= 90)
            {
                r.Findings.Add(new HealthFinding
                {
                    Level = HealthLevel.Critical,
                    Category = "温度",
                    Title = "CPU 区域温度过高",
                    Detail = $"热区 {t.InstanceName} 约 {c}℃。",
                    Suggestion = "检查风扇与散热硅脂，清理灰尘，避免降频或宕机。",
                });
            }
            else if (c >= 75)
            {
                r.Findings.Add(new HealthFinding
                {
                    Level = HealthLevel.Warning,
                    Category = "温度",
                    Title = "CPU 区域温度偏高",
                    Detail = $"热区 {t.InstanceName} 约 {c}℃。",
                    Suggestion = "关注散热，高负载时留意是否继续升高。",
                });
            }
        }
        foreach (var dt in s.DiskTemps)
        {
            int c = (int)dt.CurrentTemperature;
            if (c >= 55)
            {
                r.Findings.Add(new HealthFinding
                {
                    Level = HealthLevel.Warning,
                    Category = "温度",
                    Title = "硬盘温度偏高",
                    Detail = $"{dt.InstanceName} 约 {c}℃。",
                    Suggestion = "改善机箱风道，长时间高温会缩短硬盘寿命。",
                });
            }
        }
    }

    private static void CheckProblemDevices(SystemSnapshot s, HealthReport r)
    {
        foreach (var d in s.ProblemDevices)
        {
            r.Findings.Add(new HealthFinding
            {
                Level = HealthLevel.Warning,
                Category = "设备",
                Title = $"设备异常（代码 {d.ConfigManagerErrorCode}）",
                Detail = $"{d.Name}｜类别 {d.PNPClass}｜{Desc(d.ConfigManagerErrorCode)}",
                Suggestion = "在驱动管理页查看该设备，尝试重新安装或更新驱动程序。",
            });
        }
    }

    private static void CheckMemoryConsistency(SystemSnapshot s, HealthReport r)
    {
        if (s.MemoryModules.Count == 0)
        {
            r.Findings.Add(new HealthFinding
            {
                Level = HealthLevel.Info,
                Category = "内存",
                Title = "未读取到物理内存条信息",
                Detail = "部分主板 BIOS 不上报 Win32_PhysicalMemory 明细。",
                Suggestion = "以任务管理器容量为准核对。",
            });
            return;
        }
        var speeds = s.MemoryModules.Select(m => m.ConfiguredClockSpeed).Where(x => x > 0).Distinct().ToList();
        if (speeds.Count > 1)
        {
            r.Findings.Add(new HealthFinding
            {
                Level = HealthLevel.Warning,
                Category = "内存",
                Title = "内存运行频率不一致",
                Detail = string.Join("/", speeds.Select(x => x + "MHz")) + "，可能未组双通道或混插不匹配。",
                Suggestion = "核对内存规格，尽量使用同型号同频率内存。",
            });
        }
    }

    private static void CheckDiskHealthStatus(SystemSnapshot s, HealthReport r)
    {
        foreach (var d in s.Disks)
        {
            if (!string.IsNullOrEmpty(d.Status) &&
                !d.Status.Equals("OK", StringComparison.OrdinalIgnoreCase) &&
                !d.Status.Equals("Degraded", StringComparison.OrdinalIgnoreCase))
            {
                r.Findings.Add(new HealthFinding
                {
                    Level = HealthLevel.Warning,
                    Category = "磁盘",
                    Title = $"磁盘状态异常：{d.Status}",
                    Detail = $"{d.Model}（PhysicalDrive{d.Index}）。",
                    Suggestion = "检查磁盘连接与驱动，必要时备份。",
                });
            }
        }
    }

    private static void CheckBattery(SystemSnapshot s, HealthReport r)
    {
        if (s.Battery is null) return;
        var b = s.Battery;
        if (b.FullChargedCapacity > 0 && b.DesignCapacity > 0 && b.FullChargedCapacity < b.DesignCapacity)
        {
            double health = b.FullChargedCapacity * 100.0 / b.DesignCapacity;
            var level = health < 70 ? HealthLevel.Warning : HealthLevel.Info;
            r.Findings.Add(new HealthFinding
            {
                Level = level,
                Category = "电池",
                Title = $"电池健康度约 {health:F0}%",
                Detail = $"设计容量 {b.DesignCapacity} mWh，满充 {b.FullChargedCapacity} mWh。",
                Suggestion = health < 70 ? "电池衰减明显，考虑更换。" : "电池状态正常。",
            });
        }
    }

    private static void CheckOsBoot(SystemSnapshot s, HealthReport r)
    {
        if (s.Os?.LastBootUpTime is DateTime boot)
        {
            var up = DateTime.Now - boot;
            if (up.TotalDays > 30)
            {
                r.Findings.Add(new HealthFinding
                {
                    Level = HealthLevel.Info,
                    Category = "系统",
                    Title = "系统连续运行时间较长",
                    Detail = $"已运行约 {up.TotalDays:F0} 天。",
                    Suggestion = "择机重启以释放累积资源、应用待装更新。",
                });
            }
        }
    }

    private static string Desc(uint code) => code switch
    {
        1 => "设备未正确安装（代码1）",
        3 => "驱动程序可能已损坏（代码3）",
        10 => "设备无法启动（代码10）",
        12 => "应用资源冲突（代码12）",
        14 => "设备注册表中的配置有问题（代码14）",
        18 => "需要重新安装驱动程序（代码18）",
        22 => "设备被禁用（代码22）",
        28 => "未安装设备的驱动程序（代码28）",
        31 => "Windows 无法加载该设备的驱动程序（代码31）",
        37 => "传统实模式驱动程序失败（代码37）",
        43 => "操作系统已停止该设备，因其报告问题（代码43）",
        45 => "该硬件设备未连接（代码45）",
        52 => "该设备正在等待其他设备（代码52）",
        _ => $"错误代码 {code}",
    };

    public static string Fmt(ulong bytes)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return $"{v:F1} {u[i]}";
    }
}
