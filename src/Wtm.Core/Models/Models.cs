namespace Wtm.Core.Models;

/// <summary>CPU 信息（Win32_Processor）。</summary>
public class CpuInfo
{
    public string DeviceID { get; set; } = "";
    public string Name { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public int NumberOfCores { get; set; }
    public int NumberOfLogicalProcessors { get; set; }
    public int MaxClockSpeed { get; set; }
    public long L2CacheSize { get; set; }
    public long L3CacheSize { get; set; }
}

/// <summary>内存条（Win32_PhysicalMemory）。</summary>
public class MemoryModuleInfo
{
    public string DeviceLocator { get; set; } = "";
    public ulong Capacity { get; set; }
    public int Speed { get; set; }
    public int ConfiguredClockSpeed { get; set; }
    public string Manufacturer { get; set; } = "";
    public string PartNumber { get; set; } = "";
    public string SerialNumber { get; set; } = "";
    public int SMBIOSMemoryType { get; set; }
    public int FormFactor { get; set; }
}

/// <summary>内存插槽阵列（Win32_PhysicalMemoryArray）。</summary>
public class MemoryArrayInfo
{
    public string Tag { get; set; } = "";
    public int MemoryDevices { get; set; }
    public ulong MaxCapacityEx { get; set; }
}

/// <summary>物理磁盘（Win32_DiskDrive）。</summary>
public class DiskDriveInfo
{
    public uint Index { get; set; }
    public string Model { get; set; } = "";
    public string InterfaceType { get; set; } = "";
    public ulong Size { get; set; }
    public string Status { get; set; } = "";
    public string StatusInfo { get; set; } = "";
    public string PNPDeviceID { get; set; } = "";
    public string SerialNumber { get; set; } = "";
    public List<string> LogicalDriveLetters { get; set; } = new();
}

/// <summary>逻辑磁盘（Win32_LogicalDisk）。</summary>
public class LogicalDiskInfo
{
    public string DeviceID { get; set; } = "";
    public string VolumeName { get; set; } = "";
    public string FileSystem { get; set; } = "";
    public ulong Size { get; set; }
    public ulong FreeSpace { get; set; }
}

/// <summary>显卡（Win32_VideoController）。</summary>
public class GpuInfo
{
    public string Name { get; set; } = "";
    public ulong AdapterRAM { get; set; }
    public string DriverVersion { get; set; } = "";
    public DateTime? DriverDate { get; set; }
    public string VideoModeDescription { get; set; } = "";
    public string PNPDeviceID { get; set; } = "";
}

/// <summary>网卡（Win32_NetworkAdapter，物理适配器）。</summary>
public class NetworkAdapterInfo
{
    public string DeviceID { get; set; } = "";
    public string Name { get; set; } = "";
    public string ProductName { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public string MACAddress { get; set; } = "";
    public ulong Speed { get; set; }
    public string NetConnectionID { get; set; } = "";
    public int NetConnectionStatus { get; set; }
    public string PNPDeviceID { get; set; } = "";
}

/// <summary>主板（Win32_BaseBoard）。</summary>
public class BaseBoardInfo
{
    public string Manufacturer { get; set; } = "";
    public string Product { get; set; } = "";
    public string Version { get; set; } = "";
    public string SerialNumber { get; set; } = "";
}

/// <summary>计算机系统（Win32_ComputerSystem，用于识别整机品牌与机型）。</summary>
public class ComputerSystemInfo
{
    public string Manufacturer { get; set; } = "";
    public string Model { get; set; } = "";
    public string SystemFamily { get; set; } = "";
}

/// <summary>BIOS（Win32_BIOS）。</summary>
public class BiosInfo
{
    public string Manufacturer { get; set; } = "";
    public string SMBIOSBIOSVersion { get; set; } = "";
    public DateTime? ReleaseDate { get; set; }
    public string SerialNumber { get; set; } = "";
}

/// <summary>操作系统（Win32_OperatingSystem）。</summary>
public class OsInfo
{
    public string Caption { get; set; } = "";
    public string Version { get; set; } = "";
    public string BuildNumber { get; set; } = "";
    public string OSArchitecture { get; set; } = "";
    public DateTime? InstallDate { get; set; }
    public DateTime? LastBootUpTime { get; set; }
    public ulong TotalVisibleMemorySize { get; set; }
    public ulong FreePhysicalMemory { get; set; }
}

/// <summary>即插即用设备（Win32_PnPEntity 精简）。</summary>
public class PnpDeviceInfo
{
    public string Name { get; set; } = "";
    public string PNPClass { get; set; } = "";
    public string PNPDeviceID { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public uint ConfigManagerErrorCode { get; set; }
    public bool Present { get; set; }
}

/// <summary>已安装驱动（Win32_PnPSignedDriver 精简）。</summary>
public class DriverRecord
{
    public string DeviceName { get; set; } = "";
    public string Description { get; set; } = "";
    public string DriverVersion { get; set; } = "";
    public DateTime? DriverDate { get; set; }
    public string InfName { get; set; } = "";
    public string DriverProviderName { get; set; } = "";
    public string DeviceID { get; set; } = "";
    public string DeviceClass { get; set; } = "";
    public bool IsSigned { get; set; }
}

/// <summary>SMART 故障预测（root\wmi MSStorageDriver_FailurePredictStatus）。</summary>
public class SmartStatusInfo
{
    public string InstanceName { get; set; } = "";
    public bool PredictFailure { get; set; }
    public int Reason { get; set; }
}

/// <summary>磁盘温度（root\wmi MSAStorage_temperature）。</summary>
public class StorageTempInfo
{
    public string InstanceName { get; set; } = "";
    public uint CurrentTemperature { get; set; }
}

/// <summary>ACPI 热区温度（root\wmi MSAcpi_ThermalZoneTemperature）。</summary>
public class ThermalZoneInfo
{
    public string InstanceName { get; set; } = "";
    public uint CurrentTemperature { get; set; }
}

/// <summary>电池信息（Win32_Battery + root\wmi 容量类）。</summary>
public class BatteryInfo
{
    public string Name { get; set; } = "";
    public int EstimatedChargeRemaining { get; set; }
    public int BatteryStatus { get; set; }
    public ulong DesignCapacity { get; set; }
    public ulong FullChargedCapacity { get; set; }
}

/// <summary>物理盘 IO 活动（Win32_PerfFormattedData_PerfDisk_PhysicalDisk）。</summary>
public class DiskActivityInfo
{
    public string Name { get; set; } = "";
    public double PercentDiskTime { get; set; }
    public ulong DiskReadBytesPerSec { get; set; }
    public ulong DiskWriteBytesPerSec { get; set; }
}

/// <summary>网卡流量（Win32_PerfFormattedData_Tcpip_NetworkInterface）。</summary>
public class NetTrafficInfo
{
    public string Name { get; set; } = "";
    public ulong BytesReceivedPerSec { get; set; }
    public ulong BytesSentPerSec { get; set; }
}

/// <summary>实时性能快照。</summary>
public class PerfSnapshot
{
    public DateTime ReadAt { get; set; }
    public double CpuPercent { get; set; }
    public string CpuSource { get; set; } = "";
    public ulong RamTotalBytes { get; set; }
    public ulong RamUsedBytes { get; set; }
    public List<DiskActivityInfo> Disks { get; set; } = new();
    public List<NetTrafficInfo> Nets { get; set; } = new();
}

/// <summary>一次完整采集的快照。</summary>
public class SystemSnapshot
{
    public DateTime SnapshotTime { get; set; } = DateTime.Now;
    public string MachineName { get; set; } = Environment.MachineName;
    public List<CpuInfo> Cpus { get; set; } = new();
    public List<MemoryModuleInfo> MemoryModules { get; set; } = new();
    public List<MemoryArrayInfo> MemoryArrays { get; set; } = new();
    public List<DiskDriveInfo> Disks { get; set; } = new();
    public List<LogicalDiskInfo> LogicalDisks { get; set; } = new();
    public List<GpuInfo> Gpus { get; set; } = new();
    public List<NetworkAdapterInfo> Networks { get; set; } = new();
    public BaseBoardInfo? Board { get; set; }
    public BiosInfo? Bios { get; set; }
    public ComputerSystemInfo? System { get; set; }
    public OsInfo? Os { get; set; }
    public List<PnpDeviceInfo> ProblemDevices { get; set; } = new();
    public List<SmartStatusInfo> SmartStatuses { get; set; } = new();
    public List<StorageTempInfo> DiskTemps { get; set; } = new();
    public List<ThermalZoneInfo> ThermalZones { get; set; } = new();
    public BatteryInfo? Battery { get; set; }
    public PerfSnapshot? Perf { get; set; }
    public List<DriverRecord> Drivers { get; set; } = new();
    public List<string> DriverStore { get; set; } = new();
}
