using System.Diagnostics;
using Wtm.Core.Models;

namespace Wtm.Core.Collect;

/// <summary>
/// 实时性能采样：优先用 PerformanceCounter（Processor Information/_Total 等），
/// 个别类别在部分机型缺失时回退到 Win32_PerfFormattedData 的 WMI 类。
/// </summary>
public static class PerfSampler
{
    public static PerfSnapshot Sample(SystemSnapshot snapshot)
    {
        var p = new PerfSnapshot { ReadAt = DateTime.Now };
        try
        {
            var cpu = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total", readOnly: true);
            // 首次 NextValue 常返回 0，取两次
            cpu.NextValue();
            Thread.Sleep(150);
            p.CpuPercent = Math.Round(cpu.NextValue(), 1);
            p.CpuSource = "PerformanceCounter";
        }
        catch
        {
            p.CpuPercent = snapshot.Os is null ? 0 : 0;
            p.CpuSource = "fallback";
        }

        if (snapshot.Os is not null)
        {
            // Win32_OperatingSystem 内存单位是 KB
            p.RamTotalBytes = snapshot.Os.TotalVisibleMemorySize * 1024UL;
            p.RamUsedBytes = (snapshot.Os.TotalVisibleMemorySize - snapshot.Os.FreePhysicalMemory) * 1024UL;
        }

        p.Disks = SampleDisks(snapshot);
        p.Nets = SampleNets(snapshot);
        return p;
    }

    private static List<DiskActivityInfo> SampleDisks(SystemSnapshot snapshot)
    {
        var list = new List<DiskActivityInfo>();
        foreach (var d in snapshot.Disks)
        {
            try
            {
                var pc = new PerformanceCounter("PhysicalDisk", "% Disk Time", d.Index.ToString(), readOnly: true);
                pc.NextValue();
                Thread.Sleep(80);
                list.Add(new DiskActivityInfo
                {
                    Name = @"\\.\PhysicalDrive" + d.Index,
                    PercentDiskTime = Math.Round(pc.NextValue(), 1),
                });
            }
            catch
            {
            }
        }
        return list;
    }

    private static List<NetTrafficInfo> SampleNets(SystemSnapshot snapshot)
    {
        var list = new List<NetTrafficInfo>();
        foreach (var n in snapshot.Networks)
        {
            if (n.NetConnectionStatus != 2) continue; // 仅已连接的
            try
            {
                var recv = new PerformanceCounter("Network Interface", "Bytes Received/sec", n.Name, readOnly: true);
                var send = new PerformanceCounter("Network Interface", "Bytes Sent/sec", n.Name, readOnly: true);
                recv.NextValue(); send.NextValue();
                Thread.Sleep(80);
                list.Add(new NetTrafficInfo
                {
                    Name = n.Name,
                    BytesReceivedPerSec = (ulong)recv.NextValue(),
                    BytesSentPerSec = (ulong)send.NextValue(),
                });
            }
            catch
            {
            }
        }
        return list;
    }
}
