using System.Text;
using Wtm.Core.Collect;
using Wtm.Core.Drivers;
using Wtm.Core.Health;
using Wtm.Core.Models;

namespace Wtm.Core.Report;

/// <summary>
/// 报表导出（CSV，UTF-8 BOM 便于 Excel 直接打开中文）。
/// 用轻量 CSV 而非引入 ClosedXML，命令行自测阶段即可产出，界面版再接 Excel。
/// </summary>
public class ReportExporter
{
    private static readonly Encoding Utf8Bom = new UTF8Encoding(true);

    public void ExportSnapshot(SystemSnapshot s, HealthReport h, string csvPath)
    {
        var sb = new StringBuilder();
        Append(sb, "报告项", "值");
        Append(sb, "计算机名", s.MachineName);
        Append(sb, "采集时间", s.SnapshotTime.ToString("yyyy-MM-dd HH:mm:ss"));
        Append(sb, "健康评分", h.Score.ToString());
        Append(sb, "严重问题", h.CriticalCount.ToString());
        Append(sb, "警告问题", h.WarningCount.ToString());
        sb.AppendLine();

        Append(sb, "== 操作系统 ==");
        if (s.Os is not null)
            Append(sb, s.Os.Caption, $"版本 {s.Os.Version} 内部 {s.Os.BuildNumber} {s.Os.OSArchitecture}");
        sb.AppendLine();

        Append(sb, "== CPU ==");
        foreach (var c in s.Cpus)
            Append(sb, c.Name, $"{c.NumberOfCores}核/{c.NumberOfLogicalProcessors}线程 最大{c.MaxClockSpeed}MHz");
        sb.AppendLine();

        Append(sb, "== 内存条 ==");
        foreach (var m in s.MemoryModules)
            Append(sb, $"插槽 {m.DeviceLocator}", $"{HealthEngine.Fmt(m.Capacity)} {m.Speed}MHz {m.Manufacturer} {m.PartNumber} 序列号{(string.IsNullOrEmpty(m.SerialNumber) ? "(未提供)" : m.SerialNumber)}");
        sb.AppendLine();

        Append(sb, "== 物理磁盘 ==");
        foreach (var d in s.Disks)
            Append(sb, $"磁盘{d.Index} {d.Model}", $"{HealthEngine.Fmt(d.Size)} {d.InterfaceType} 状态{d.Status} 序列号{(string.IsNullOrEmpty(d.SerialNumber) ? "(未提供)" : d.SerialNumber)} 分区[{string.Join(",", d.LogicalDriveLetters)}]");
        sb.AppendLine();

        Append(sb, "== 逻辑磁盘 ==");
        foreach (var d in s.LogicalDisks)
        {
            double pct = d.Size > 0 ? d.FreeSpace * 100.0 / d.Size : 0;
            Append(sb, $"{d.DeviceID} {d.VolumeName}", $"容量{HealthEngine.Fmt(d.Size)} 剩余{HealthEngine.Fmt(d.FreeSpace)}({pct:F1}%) {d.FileSystem}");
        }
        sb.AppendLine();

        Append(sb, "== 显卡 ==");
        foreach (var g in s.Gpus)
            Append(sb, g.Name, $"显存{HealthEngine.Fmt(g.AdapterRAM * 1024)} 驱动{g.DriverVersion}");
        sb.AppendLine();

        Append(sb, "== 网卡 ==");
        foreach (var n in s.Networks)
            Append(sb, n.Name, $"MAC {n.MACAddress} 速率{n.Speed} 状态{n.NetConnectionID}");
        sb.AppendLine();

        Append(sb, "== 主板/BIOS ==");
        if (s.Board is not null) Append(sb, "主板", $"{s.Board.Manufacturer} {s.Board.Product} {s.Board.Version}");
        if (s.Bios is not null) Append(sb, "BIOS", $"{s.Bios.Manufacturer} {s.Bios.SMBIOSBIOSVersion}");
        sb.AppendLine();

        Append(sb, "== 健康检测明细 ==");
        Append(sb, "级别", "类别|标题|详情|建议");
        foreach (var f in h.Findings)
            Append(sb, f.Level.ToString(), $"{f.Category}|{f.Title}|{f.Detail}|{f.Suggestion}");

        File.WriteAllText(csvPath, sb.ToString(), Utf8Bom);
    }

    private static void Append(StringBuilder sb, string a, string b)
    {
        sb.Append(Esc(a)).Append(',').AppendLine(Esc(b));
    }

    private static void Append(StringBuilder sb, string a)
    {
        sb.AppendLine(Esc(a));
    }

    private static string Esc(string? v)
    {
        v ??= "";
        if (v.Contains(',') || v.Contains('"') || v.Contains('\n'))
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        return v;
    }
}
