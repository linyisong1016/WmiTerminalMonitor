using Wtm.Core.Collect;
using Wtm.Core.Drivers;
using Wtm.Core.Health;
using Wtm.Core.Report;

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("=== 终端硬件状态监测与驱动管理系统 · 采集自测 ===");
Console.WriteLine("正在通过 WMI 采集本机快照，请稍候...");

var collector = new SystemCollector();
var sw = System.Diagnostics.Stopwatch.StartNew();
var snap = collector.Collect(withPerf: true);
sw.Stop();
Console.WriteLine($"采集完成，耗时 {sw.ElapsedMilliseconds} ms。\n");

var engine = new HealthEngine();
var report = engine.Evaluate(snap);

Console.WriteLine($"计算机名: {snap.MachineName}");
Console.WriteLine($"操作系统: {snap.Os?.Caption} {snap.Os?.Version} (内部 {snap.Os?.BuildNumber})");
Console.WriteLine($"健康评分: {report.Score}  严重: {report.CriticalCount}  警告: {report.WarningCount}\n");

Console.WriteLine("--- CPU ---");
foreach (var c in snap.Cpus)
    Console.WriteLine($"  {c.Name} | {c.NumberOfCores}核/{c.NumberOfLogicalProcessors}线程 | 最大 {c.MaxClockSpeed} MHz");

Console.WriteLine("--- 内存条 ---");
foreach (var m in snap.MemoryModules)
    Console.WriteLine($"  插槽{m.DeviceLocator}: {HealthEngine.Fmt(m.Capacity)} {m.Speed}MHz {m.Manufacturer} {m.PartNumber} | 序列号 {(string.IsNullOrEmpty(m.SerialNumber) ? "(未提供)" : m.SerialNumber)}");
Console.WriteLine($"  插槽总数(阵列): {snap.MemoryArrays.Sum(a => a.MemoryDevices)}  已用: {snap.MemoryModules.Count}");

Console.WriteLine("--- 物理磁盘 ---");
foreach (var d in snap.Disks)
    Console.WriteLine($"  磁盘{d.Index}: {d.Model} | {HealthEngine.Fmt(d.Size)} | {d.InterfaceType} | 状态 {d.Status} | 序列号 {(string.IsNullOrEmpty(d.SerialNumber) ? "(未提供)" : d.SerialNumber)} | 分区[{string.Join(",", d.LogicalDriveLetters)}]");

Console.WriteLine("--- 逻辑磁盘 ---");
foreach (var d in snap.LogicalDisks)
{
    double pct = d.Size > 0 ? d.FreeSpace * 100.0 / d.Size : 0;
    Console.WriteLine($"  {d.DeviceID}: 总 {HealthEngine.Fmt(d.Size)} 剩 {HealthEngine.Fmt(d.FreeSpace)} ({pct:F1}%) {d.FileSystem}");
}

Console.WriteLine("--- 显卡 ---");
foreach (var g in snap.Gpus)
    Console.WriteLine($"  {g.Name} | 驱动 {g.DriverVersion}");

Console.WriteLine("--- 网卡(物理) ---");
foreach (var n in snap.Networks)
    Console.WriteLine($"  {n.Name} | MAC {n.MACAddress} | {n.NetConnectionID}");

Console.WriteLine("--- 主板/BIOS ---");
Console.WriteLine($"  主板: {snap.Board?.Manufacturer} {snap.Board?.Product}");
Console.WriteLine($"  BIOS: {snap.Bios?.Manufacturer} {snap.Bios?.SMBIOSBIOSVersion}");

Console.WriteLine("--- 实时性能 ---");
if (snap.Perf is not null)
{
    Console.WriteLine($"  CPU占用: {snap.Perf.CpuPercent}% ({snap.Perf.CpuSource})");
    Console.WriteLine($"  内存: 已用 {HealthEngine.Fmt(snap.Perf.RamUsedBytes)} / {HealthEngine.Fmt(snap.Perf.RamTotalBytes)}");
}

Console.WriteLine("--- 异常设备 ---");
if (snap.ProblemDevices.Count == 0)
    Console.WriteLine("  无异常设备。");
foreach (var d in snap.ProblemDevices)
    Console.WriteLine($"  [代码{d.ConfigManagerErrorCode}] {d.Name} ({d.PNPClass})");

Console.WriteLine("--- 健康明细 ---");
foreach (var f in report.Findings)
    Console.WriteLine($"  [{f.Level}] {f.Category} · {f.Title}");

// 驱动枚举（只读）
Console.WriteLine("\n--- 驱动仓库(第三方 OEM INF) ---");
var ds = new DriverService();
var drivers = ds.ListInstalledDrivers();
var store = ds.EnumerateDriverStore(drivers);
Console.WriteLine($"  pnputil 可用: {store.Count >= 0}，检测到驱动包 {store.Count} 个（示例）");
foreach (var inf in store.Take(5)) Console.WriteLine("   " + inf);

Console.WriteLine("\n--- 厂商官网驱动 ---");
var vendor = VendorDriverService.Detect(snap);
if (vendor is null)
{
    Console.WriteLine("  未能识别整机厂商信息。");
}
else
{
    VendorDriverService.VerifyAsync(snap, vendor).GetAwaiter().GetResult();
    Console.WriteLine($"  品牌: {vendor.Brand}  型号: {vendor.ModelText}  检索词: {vendor.SearchTerm}  序列号: {vendor.SerialNumber}");
    Console.WriteLine($"  入口类型: {(vendor.DirectHit ? "官网直达" : "回退检索/通用")}");
    Console.WriteLine($"  直达: {vendor.MainUrl ?? vendor.FallbackUrl ?? "(无)"}");
    if (!string.IsNullOrEmpty(vendor.Note)) Console.WriteLine($"  提示: {vendor.Note}");
}

// 导出 CSV
var outDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WtmReports");
Directory.CreateDirectory(outDir);
var csv = Path.Combine(outDir, $"采集自测_{snap.MachineName}_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
new ReportExporter().ExportSnapshot(snap, report, csv);
Console.WriteLine($"\nCSV 报表已导出: {csv}");
Console.WriteLine("=== 自测结束 ===");
