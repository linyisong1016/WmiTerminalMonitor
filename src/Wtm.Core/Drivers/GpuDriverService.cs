namespace Wtm.Core.Drivers;

/// <summary>显卡驱动官方入口。</summary>
public sealed class GpuDriverEntry
{
    public string Name { get; init; } = "";
    public string Url { get; init; } = "";
    public string Note { get; init; } = "";
}

/// <summary>
/// 主流核显/独显官方驱动下载入口。链接均指向芯片厂商官网驱动页，
/// 页面名称以官网实际显示为准（已于 2026-12 逐一 curl 核验可达）。
/// 程序只做入口导航，具体型号驱动由用户在官网自动检测或手动选择下载。
/// </summary>
public static class GpuDriverService
{
    public static IReadOnlyList<GpuDriverEntry> Entries { get; } = new List<GpuDriverEntry>
    {
        new()
        {
            Name = "Intel 核显（第 11–14 代酷睿 · Iris Xe / UHD）",
            Url = "https://www.intel.cn/content/www/cn/zh/download/864990/intel-11th-14th-gen-processor-graphics-windows.html",
            Note = "官方页名：Intel® 11th – 14th Gen Processor Graphics - Windows*（下载 ID #864990），适用第 11~14 代酷睿处理器核显。",
        },
        new()
        {
            Name = "Intel Core Ultra 核显 / Arc 独显",
            Url = "https://www.intel.cn/content/www/cn/zh/download/785597/intel-arc-iris-xe-graphics-windows.html",
            Note = "官方页名：Intel® Arc™ Graphics - Windows*（下载 ID #785597），适用 Core Ultra 内置 Arc 核显与 Arc 系列独立显卡。",
        },
        new()
        {
            Name = "AMD 核显 / 独显（Radeon 显卡）",
            Url = "https://www.amd.com/zh-cn/support/download/drivers.html",
            Note = "官方页名：处理器和显卡驱动程序及支持，核显与独显同页，选“自动检测工具”或按 Radeon 系列/型号筛选下载。",
        },
        new()
        {
            Name = "NVIDIA Game Ready 驱动",
            Url = "https://www.nvidia.cn/geforce/drivers/",
            Note = "官方页名：GeForce 驱动程序，面向游戏玩家的 Game Ready 驱动，可按显卡型号手动/自动检测。",
        },
        new()
        {
            Name = "NVIDIA Studio 驱动",
            Url = "https://www.nvidia.cn/drivers/",
            Note = "官方页名：下载 NVIDIA 官方驱动，下载类型选择“NVIDIA Studio”即面向创作者的 Studio 驱动。",
        },
    };

    /// <summary>用系统默认浏览器打开入口。</summary>
    public static void Open(GpuDriverEntry entry) => VendorDriverService.OpenInBrowser(entry.Url);
}
