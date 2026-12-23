using System.Management;
using Wtm.Core.Models;
using Wtm.Core.Wmi;

namespace Wtm.Core.Collect;

/// <summary>
/// 采集编排器：把 WMI 各来源的硬件/系统信息汇总为一个 SystemSnapshot。
/// 每类采集独立 try，一类失败不影响整体（应对不同机型 WMI 支持差异）。
/// </summary>
public class SystemCollector
{
    private readonly WmiQueryService _wmi = new();

    public WmiQueryService Wmi => _wmi;

    public SystemSnapshot Collect(bool withPerf = true)
    {
        var s = new SystemSnapshot();
        // 各 WMI 查询相互独立，并行执行；WmiQueryService 每次查询新建 searcher，线程安全。
        var tasks = new List<System.Threading.Tasks.Task>
        {
            Run(() => s.Cpus = CollectCpus()),
            Run(() => s.MemoryModules = CollectMemoryModules()),
            Run(() => s.MemoryArrays = _wmi.Query<MemoryArrayInfo>("SELECT * FROM Win32_PhysicalMemoryArray")),
            Run(() => s.Disks = CollectDisks()),
            Run(() => s.LogicalDisks = _wmi.Query<LogicalDiskInfo>("SELECT * FROM Win32_LogicalDisk WHERE DriveType = 3")),
            Run(() => s.Gpus = CollectGpus()),
            Run(() => s.Networks = CollectNetworks()),
            Run(() => s.Board = CollectSingle<BaseBoardInfo>("SELECT * FROM Win32_BaseBoard")),
            Run(() => s.Bios = CollectSingle<BiosInfo>("SELECT * FROM Win32_BIOS")),
            Run(() => s.System = CollectSingle<ComputerSystemInfo>("SELECT * FROM Win32_ComputerSystem")),
            Run(() => s.Os = CollectSingle<OsInfo>("SELECT * FROM Win32_OperatingSystem")),
            Run(() => s.ProblemDevices = CollectProblemDevices()),
            Run(() => s.SmartStatuses = _wmi.Query<SmartStatusInfo>("SELECT * FROM MSStorageDriver_FailurePredictStatus", WmiQueryService.WmiNamespace)),
            Run(() => s.DiskTemps = _wmi.Query<StorageTempInfo>("SELECT * FROM MSAStorage_temperature", WmiQueryService.WmiNamespace)),
            Run(() => s.ThermalZones = CollectThermalZones()),
            Run(() => s.Battery = CollectBattery()),
        };
        System.Threading.Tasks.Task.WaitAll(tasks.ToArray());
        if (withPerf)
        {
            Try(() => s.Perf = PerfSampler.Sample(s));
        }
        return s;
    }

    private static System.Threading.Tasks.Task Run(Action a) =>
        System.Threading.Tasks.Task.Run(() => Try(a));

    private T? CollectSingle<T>(string wql, string scope = WmiQueryService.Cimv2) where T : class, new()
    {
        var list = _wmi.Query<T>(wql, scope);
        return list.Count > 0 ? list[0] : null;
    }

    private List<CpuInfo> CollectCpus()
    {
        var list = _wmi.Query<CpuInfo>("SELECT * FROM Win32_Processor");
        return list;
    }

    /// <summary>内存条：Win32_PhysicalMemory 自带 SerialNumber（部分机型/插槽可能为空）。</summary>
    private List<MemoryModuleInfo> CollectMemoryModules()
    {
        var list = _wmi.Query<MemoryModuleInfo>("SELECT * FROM Win32_PhysicalMemory");
        foreach (var m in list)
        {
            m.PartNumber = m.PartNumber.Trim();
            m.SerialNumber = CleanSerial(m.SerialNumber);
        }
        return list;
    }

    /// <summary>NVMe 等磁盘在 WMI 中的序列号常带尾部 '.' 占位符，去掉便于复制核对。</summary>
    internal static string CleanSerial(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        return raw.Trim().TrimEnd('.', ' ');
    }

    private List<GpuInfo> CollectGpus()
    {
        var list = _wmi.Query<GpuInfo>("SELECT * FROM Win32_VideoController");
        foreach (var g in list)
        {
            // Win32_VideoController.DriverDate 是 CIM_DATETIME，映射失败时回退再解析一次
        }
        return list;
    }

    private List<NetworkAdapterInfo> CollectNetworks()
    {
        // 仅物理适配器；VMware 虚拟网卡也报告为物理，本机 WQL 不支持 NOT LIKE，改在代码侧排除
        var list = _wmi.Query<NetworkAdapterInfo>("SELECT * FROM Win32_NetworkAdapter WHERE PhysicalAdapter = TRUE");
        list.RemoveAll(n => n.Name.Contains("VMware", StringComparison.OrdinalIgnoreCase));
        return list;
    }

    private List<PnpDeviceInfo> CollectProblemDevices()
    {
        // ConfigManagerErrorCode <> 0 即设备管理器里带感叹号的设备
        return _wmi.Query<PnpDeviceInfo>("SELECT * FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0");
    }

    /// <summary>CPU 温度：ACPI 热区返回值单位是 0.1K，需换算为摄氏度。</summary>
    private List<ThermalZoneInfo> CollectThermalZones()
    {
        var zones = _wmi.Query<ThermalZoneInfo>("SELECT * FROM MSAcpi_ThermalZoneTemperature", WmiQueryService.WmiNamespace);
        foreach (var z in zones)
        {
            // 原始为十分之一开尔文，转成摄氏度存入同一字段便于展示
            if (z.CurrentTemperature > 2732)
            {
                z.CurrentTemperature = (uint)((z.CurrentTemperature - 2732) / 10);
            }
        }
        return zones;
    }

    private BatteryInfo? CollectBattery()
    {
        var b = CollectSingle<BatteryInfo>("SELECT * FROM Win32_Battery");
        if (b is null) return null;
        // 尝试用 root\wmi 的静态/满充容量补充磨损信息
        try
        {
            _wmi.QueryRaw("SELECT * FROM BatteryStaticData", bo =>
            {
                var dc = bo["DesignedCapacity"];
                if (dc is not null) b.DesignCapacity = Convert.ToUInt64(dc);
            }, WmiQueryService.WmiNamespace);
            _wmi.QueryRaw("SELECT * FROM BatteryFullChargedCapacity", bo =>
            {
                var fc = bo["FullChargedCapacity"];
                if (fc is not null) b.FullChargedCapacity = Convert.ToUInt64(fc);
            }, WmiQueryService.WmiNamespace);
        }
        catch
        {
        }
        return b;
    }

    /// <summary>物理盘 + 通过关联链找到其上的逻辑盘符。</summary>
    private List<DiskDriveInfo> CollectDisks()
    {
        var result = new List<DiskDriveInfo>();
        _wmi.QueryRaw("SELECT * FROM Win32_DiskDrive", bo =>
        {
            var d = WmiValueMapper.Map<DiskDriveInfo>(bo);
            d.SerialNumber = CleanSerial(d.SerialNumber);
            var rel = WmiQueryService.RelPath(bo);
            if (!string.IsNullOrEmpty(rel))
            {
                // DiskDrive -> ASSOCIATORS Partition -> ASSOCIATORS LogicalDisk
                _wmi.QueryRaw($"ASSOCIATORS OF {{{rel}}} WHERE ResultClass = Win32_DiskPartition", pbo =>
                {
                    var prel = WmiQueryService.RelPath(pbo);
                    if (string.IsNullOrEmpty(prel)) return;
                    _wmi.QueryRaw($"ASSOCIATORS OF {{{prel}}} WHERE ResultClass = Win32_LogicalDisk", lbo =>
                    {
                        var dev = lbo["DeviceID"] as string;
                        if (!string.IsNullOrEmpty(dev)) d.LogicalDriveLetters.Add(dev);
                    });
                });
            }
            result.Add(d);
        });
        return result;
    }

    private static void Try(Action a)
    {
        try
        {
            a();
        }
        catch
        {
            // 采集项失败静默跳过，保证快照其余部分可用
        }
    }
}
