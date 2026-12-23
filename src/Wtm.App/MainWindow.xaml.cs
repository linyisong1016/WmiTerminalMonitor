using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml.Media;
using Wtm.Core.Collect;
using Wtm.Core.Drivers;
using Wtm.Core.Health;
using Wtm.Core.Models;

namespace Wtm.App;

public sealed partial class MainWindow : Window
{
    private SystemSnapshot? _snap;
    private HealthReport? _report;
    private List<DriverRecord> _drivers = new();
    private List<string> _driverStore = new();
    private VendorDriverLink? _vendorLink;
    private string _page = "overview";

    private static readonly (string Key, string Title)[] PageTitles =
    {
        ("overview", "总览"),
        ("hardware", "硬件明细"),
        ("health", "健康检测"),
        ("driver", "驱动管理"),
    };

    public MainWindow()
    {
        this.InitializeComponent();
        this.Title = "终端硬件状态监测与驱动管理系统";
        try { SetWindowIcon(); } catch { }
        try { this.SystemBackdrop = new MicaBackdrop(); } catch { }
        OverviewText.Text = "正在采集本机信息，请稍候...";
        BuildGpuList();
        ShowPage();
    }

    private async void RootGrid_Loaded(object sender, RoutedEventArgs e) => await RefreshAsync();

    // ---- 窗口/任务栏图标（WinUI3 Window 无 Icon 属性，走 Win32 WM_SETICON） ----
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr LoadImageW(IntPtr hInst, string name, int type, int cx, int cy, int fuLoad);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern IntPtr GetModuleHandle(string? name);

    private const int IMAGE_ICON = 1;
    private const int LR_LOADFROMFILE = 0x00000010;
    private const int WM_SETICON = 0x0080;
    private const int ICON_SMALL = 0;
    private const int ICON_BIG = 1;

    private void SetWindowIcon()
    {
        var icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app_icon.ico");
        if (!File.Exists(icoPath)) return;
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var hInst = GetModuleHandle(null);
        var hSmall = LoadImageW(hInst, icoPath, IMAGE_ICON, 16, 16, LR_LOADFROMFILE);
        var hBig = LoadImageW(hInst, icoPath, IMAGE_ICON, 32, 32, LR_LOADFROMFILE);
        if (hSmall != IntPtr.Zero) SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL, hSmall);
        if (hBig != IntPtr.Zero) SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_BIG, hBig);
        // 图标句柄随窗口生命周期保留，不立即 DestroyIcon
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem item && item.Tag is string key)
        {
            _page = key;
            ShowPage();
        }
    }

    private void ShowPage()
    {
        foreach (var (key, title) in PageTitles)
        {
            if (key == _page) { PageTitle.Text = title; break; }
        }
        OverviewPanel.Visibility = _page == "overview" ? Visibility.Visible : Visibility.Collapsed;
        HardwarePanel.Visibility = _page == "hardware" ? Visibility.Visible : Visibility.Collapsed;
        HealthPanel.Visibility = _page == "health" ? Visibility.Visible : Visibility.Collapsed;
        DriverPanel.Visibility = _page == "driver" ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task RefreshAsync()
    {
        RefreshBtn.IsEnabled = false;
        RefreshBtn.Content = "采集中...";
        try
        {
            var snap = await Task.Run(() =>
            {
                // 硬件采集与驱动清单是两条独立慢查询，并行跑；驱动仓库从驱动清单内存派生，不再重复扫描
                var collectTask = Task.Run(() => new SystemCollector().Collect());
                var driverTask = Task.Run(() => new DriverService().ListInstalledDrivers());
                Task.WaitAll(collectTask, driverTask);
                var s = collectTask.Result;
                s.Drivers = driverTask.Result;
                s.DriverStore = new DriverService().EnumerateDriverStore(s.Drivers);
                return s;
            });
            _snap = snap;
            _report = new HealthEngine().Evaluate(snap);
            _drivers = snap.Drivers;
            _driverStore = snap.DriverStore;

            OverviewText.Text = BuildOverview(snap, _report);
            HardwareText.Text = BuildHardware(snap);
            BuildHealthList(_report);
            DriverStoreText.Text = $"驱动仓库第三方包：{_driverStore.Count} 个";
            DriversText.Text = BuildDriverList(_drivers);
            UpdateVendorCard(snap);
            _ = VerifyVendorAsync(snap);
            var upd = new DriverUpdateService();
            AdminStateText.Text = upd.IsAdmin ? "管理员权限：是" : "管理员权限：否（安装驱动更新需点「以管理员重启」）";
        }
        catch (Exception ex)
        {
            OverviewText.Text = "采集失败：" + ex.Message;
        }
        finally
        {
            RefreshBtn.IsEnabled = true;
            RefreshBtn.Content = "重新采集";
        }
    }

    private async void RefreshBtn_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async void AddBtn_Click(object sender, RoutedEventArgs e)
    {
        string path = InfBox.Text.Trim();
        if (path.Length == 0) { DriverResultText.Text = "请先填写 INF 路径。"; return; }
        AddBtn.IsEnabled = DelBtn.IsEnabled = false;
        DriverResultText.Text = "正在添加驱动，请稍候...";
        try
        {
            var r = await Task.Run(() => new DriverService().AddDriver(path));
            DriverResultText.Text = (r.Success ? "成功：" : "失败：") + r.Output;
        }
        finally { AddBtn.IsEnabled = DelBtn.IsEnabled = true; }
    }

    private async void DelBtn_Click(object sender, RoutedEventArgs e)
    {
        string inf = InfBox.Text.Trim();
        if (inf.Length == 0) { DriverResultText.Text = "请先填写 oemXX.inf。"; return; }
        DelBtn.IsEnabled = AddBtn.IsEnabled = false;
        DriverResultText.Text = "正在删除驱动，请稍候...";
        try
        {
            var r = await Task.Run(() => new DriverService().DeleteDriver(inf));
            DriverResultText.Text = (r.Success ? "成功：" : "失败：") + r.Output;
        }
        finally { DelBtn.IsEnabled = AddBtn.IsEnabled = true; }
    }

    private async void ExportBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_drivers.Count == 0) { DriverResultText.Text = "暂无驱动数据，请先重新采集。"; return; }
        ExportBtn.IsEnabled = false;
        try
        {
            string path = await Task.Run(() => ExportDriversCsv(_drivers));
            DriverResultText.Text = "已导出驱动明细：" + path;
        }
        catch (Exception ex)
        {
            DriverResultText.Text = "导出失败：" + ex.Message;
        }
        finally { ExportBtn.IsEnabled = true; }
    }

    private void UpdateVendorCard(SystemSnapshot snap)
    {
        _vendorLink = VendorDriverService.Detect(snap);
        RenderVendorCard();
    }

    /// <summary>华硕等官网无法靠拼地址判断的型号，后台联网核实后刷新卡片。</summary>
    private async Task VerifyVendorAsync(SystemSnapshot snap)
    {
        var link = _vendorLink;
        if (link is null) return;
        try
        {
            await VendorDriverService.VerifyAsync(snap, link);
        }
        catch
        {
            return;
        }
        if (!ReferenceEquals(link, _vendorLink)) return;
        var old = VendorInfoText.Text;
        RenderVendorCard();
        if (VendorInfoText.Text != old) VendorResultText.Text = "已联网向厂商官网核实型号。";
    }

    private void RenderVendorCard()
    {
        if (_vendorLink is null)
        {
            VendorInfoText.Text = "未能识别整机厂商信息。";
            VendorOpenBtn.IsEnabled = VendorCopyBtn.IsEnabled = false;
            return;
        }
        var sb = new StringBuilder();
        sb.AppendLine($"品牌：{_vendorLink.Brand}");
        sb.AppendLine(_vendorLink.DirectHit
            ? "入口：官网直达下载页（已按产品型号匹配）"
            : "入口：未匹配到直达页，已回退检索/通用入口");
        if (!string.IsNullOrEmpty(_vendorLink.ModelText)) sb.AppendLine($"型号：{_vendorLink.ModelText}");
        if (!string.IsNullOrEmpty(_vendorLink.BoardCode) &&
            !string.Equals(_vendorLink.BoardCode, _vendorLink.ModelText, StringComparison.OrdinalIgnoreCase))
            sb.AppendLine($"主板板号：{_vendorLink.BoardCode}");
        if (!string.IsNullOrEmpty(_vendorLink.SerialNumber)) sb.AppendLine($"序列号/主机编号：{_vendorLink.SerialNumber}");
        sb.Append(_vendorLink.Note);
        VendorInfoText.Text = sb.ToString();
        bool hasUrl = !string.IsNullOrEmpty(_vendorLink.MainUrl) || !string.IsNullOrEmpty(_vendorLink.FallbackUrl);
        VendorOpenBtn.IsEnabled = VendorCopyBtn.IsEnabled = hasUrl;
        VendorResultText.Text = "";
    }

    private void VendorOpenBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_vendorLink is null) { VendorResultText.Text = "尚未识别到厂商信息。"; return; }
        string url = string.IsNullOrEmpty(_vendorLink.MainUrl) ? _vendorLink.FallbackUrl : _vendorLink.MainUrl;
        if (string.IsNullOrEmpty(url)) { VendorResultText.Text = "该品牌暂无官网入口。"; return; }
        try
        {
            VendorDriverService.OpenInBrowser(url);
            VendorResultText.Text = "已在默认浏览器打开厂商官网驱动页。";
        }
        catch (Exception ex)
        {
            VendorResultText.Text = "打开失败：" + ex.Message;
        }
    }

    private void VendorCopyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_vendorLink is null) { VendorResultText.Text = "尚未识别到厂商信息。"; return; }
        string url = string.IsNullOrEmpty(_vendorLink.MainUrl) ? _vendorLink.FallbackUrl : _vendorLink.MainUrl;
        if (string.IsNullOrEmpty(url)) { VendorResultText.Text = "该品牌暂无官网链接可复制。"; return; }
        try
        {
            var pkg = new Windows.ApplicationModel.DataTransfer.DataPackage();
            pkg.SetText(url);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(pkg);
            VendorResultText.Text = "驱动页链接已复制到剪贴板。";
        }
        catch (Exception ex)
        {
            VendorResultText.Text = "复制失败：" + ex.Message;
        }
    }

    // ---- 显卡驱动官方入口列表 ----
    private void BuildGpuList()
    {
        GpuDriverList.Children.Clear();
        foreach (var entry in GpuDriverService.Entries)
        {
            var row = new StackPanel { Spacing = 2, Margin = new Thickness(0, 2, 0, 2) };
            var btn = new Button
            {
                Content = entry.Name,
                HorizontalAlignment = HorizontalAlignment.Left,
                Tag = entry,
            };
            btn.Click += GpuDriverBtn_Click;
            row.Children.Add(btn);
            row.Children.Add(new TextBlock
            {
                Text = entry.Note,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Margin = new Thickness(2, 0, 0, 0),
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Microsoft.UI.Xaml.Application.Current.Resources["TextFillColorSecondaryBrush"],
            });
            GpuDriverList.Children.Add(row);
        }
    }

    private void GpuDriverBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GpuDriverEntry entry }) return;
        try
        {
            GpuDriverService.Open(entry);
            GpuResultText.Text = $"已在默认浏览器打开：{entry.Name}";
        }
        catch (Exception ex)
        {
            GpuResultText.Text = "打开失败：" + ex.Message;
        }
    }

    private async void CheckOnlineBtn_Click(object sender, RoutedEventArgs e)
    {
        var svc = new DriverUpdateService();
        AdminStateText.Text = svc.IsAdmin ? "管理员权限：是" : "管理员权限：否（安装需提权）";
        if (!svc.IsOnline()) { OnlineUpdateText.Text = "本机当前不可联网，无法检查驱动更新。"; return; }
        CheckOnlineBtn.IsEnabled = InstallOnlineBtn.IsEnabled = false;
        OnlineUpdateText.Text = "正在联网检索 Windows 更新驱动库（可能需要 1~2 分钟）...";
        try
        {
            var list = await Task.Run(() => svc.SearchDriverUpdates());
            string note = string.IsNullOrEmpty(svc.LastNote) ? "" : "\n" + svc.LastNote;
            if (list.Count == 0)
            {
                OnlineUpdateText.Text = "联网检索结果：Windows 更新驱动库中没有待安装的驱动更新。" + note;
            }
            else
            {
                var sb = new StringBuilder();
                sb.AppendLine($"联网检索结果：发现 {list.Count} 条待安装驱动更新：");
                foreach (var u in list.Take(30))
                    sb.AppendLine("  · " + u.Title + (string.IsNullOrEmpty(u.Kb) ? "" : $" (KB{u.Kb})"));
                if (list.Count > 30) sb.AppendLine($"  … 其余 {list.Count - 30} 条略");
                if (note.Length > 0) sb.AppendLine(note.Trim());
                OnlineUpdateText.Text = sb.ToString();
            }
        }
        catch (Exception ex)
        {
            OnlineUpdateText.Text = "联网检索失败：" + ex.Message;
        }
        finally { CheckOnlineBtn.IsEnabled = InstallOnlineBtn.IsEnabled = true; }
    }

    private async void InstallOnlineBtn_Click(object sender, RoutedEventArgs e)
    {
        var svc = new DriverUpdateService();
        AdminStateText.Text = svc.IsAdmin ? "管理员权限：是" : "管理员权限：否（安装需提权）";
        InstallOnlineBtn.IsEnabled = CheckOnlineBtn.IsEnabled = false;
        DriverResultText.Text = "正在联网检索并下载安装驱动更新（可能需要数分钟）...";
        try
        {
            var r = await Task.Run(() => svc.DownloadAndInstallDriverUpdates());
            DriverResultText.Text = (r.Success ? "完成：" : "未执行：") + r.Output;
        }
        finally { InstallOnlineBtn.IsEnabled = CheckOnlineBtn.IsEnabled = true; }
    }

    private void AdminRestartBtn_Click(object sender, RoutedEventArgs e)
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) { DriverResultText.Text = "无法定位当前程序路径。"; return; }
        if (DriverUpdateService.RestartAsAdmin(exe))
            DriverResultText.Text = "已请求以管理员权限重启（请在系统弹窗中确认）。";
        else
            DriverResultText.Text = "提权重启被取消或失败。";
    }

    private static string ExportDriversCsv(List<DriverRecord> drivers)
    {
        // 输出到用户文档目录下的 WtmReports 文件夹；UTF-8 with BOM 便于 Excel 直接正确识别中文
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WtmReports");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir,
            $"驱动明细_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmmss}.csv");

        static string Esc(string? s)
        {
            s ??= "";
            if (s.Contains(',') || s.Contains('"') || s.Contains('\n'))
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        var sb = new StringBuilder();
        sb.AppendLine("设备名称,描述,驱动版本,驱动日期,INF,提供方,设备类,是否签名");
        foreach (var d in drivers)
        {
            sb.AppendLine(string.Join(',',
                Esc(d.DeviceName), Esc(d.Description), Esc(d.DriverVersion),
                Esc(d.DriverDate?.ToString("yyyy-MM-dd")), Esc(d.InfName),
                Esc(d.DriverProviderName), Esc(d.DeviceClass), d.IsSigned ? "是" : "否"));
        }
        File.WriteAllText(file, sb.ToString(), new UTF8Encoding(true));
        return file;
    }

    private static void BuildHealthInto(StackPanel host, HealthReport r)
    {
        host.Children.Clear();
        host.Children.Add(new TextBlock
        {
            Text = $"健康评分 {r.Score}    严重 {r.CriticalCount}    警告 {r.WarningCount}",
            Style = (Style)Microsoft.UI.Xaml.Application.Current.Resources["SubtitleTextBlockStyle"],
            Margin = new Thickness(0, 0, 0, 10),
        });
        foreach (var f in r.Findings)
        {
            var body = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = new GridLength(4) },
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                },
            };
            var bar = new Border
            {
                CornerRadius = new CornerRadius(7, 0, 0, 7),
                Background = new SolidColorBrush(LevelColor(f.Level)),
            };
            Grid.SetColumn(bar, 0);
            var text = new StackPanel
            {
                Margin = new Thickness(14, 10, 14, 10),
                Children =
                {
                    new TextBlock
                    {
                        Text = $"[{f.Level}] {f.Category} · {f.Title}",
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    },
                    new TextBlock
                    {
                        Text = f.Detail,
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 13,
                        Margin = new Thickness(0, 2, 0, 0),
                    },
                },
            };
            Grid.SetColumn(text, 1);
            body.Children.Add(bar);
            body.Children.Add(text);
            var card = new Border
            {
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(8),
                Background = (SolidColorBrush)Microsoft.UI.Xaml.Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
                BorderBrush = (SolidColorBrush)Microsoft.UI.Xaml.Application.Current.Resources["CardStrokeColorDefaultBrush"],
                BorderThickness = new Thickness(1),
                Child = body,
            };
            host.Children.Add(card);
        }
    }

    private void BuildHealthList(HealthReport r) => BuildHealthInto(HealthList, r);

    private static Windows.UI.Color LevelColor(HealthLevel lv) => lv switch
    {
        HealthLevel.Critical => Microsoft.UI.Colors.IndianRed,
        HealthLevel.Warning => Microsoft.UI.Colors.Khaki,
        HealthLevel.Info => Microsoft.UI.Colors.LightSkyBlue,
        _ => Microsoft.UI.Colors.LightGreen,
    };

    private static string BuildOverview(SystemSnapshot s, HealthReport r)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"计算机名：{s.MachineName}");
        sb.AppendLine($"操作系统：{s.Os?.Caption}  {s.Os?.Version} (内部 {s.Os?.BuildNumber})");
        sb.AppendLine($"采集时间：{s.SnapshotTime:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"健康评分：{r.Score}    严重 {r.CriticalCount}    警告 {r.WarningCount}");
        sb.AppendLine();
        if (s.Cpus.Count > 0)
            sb.AppendLine($"CPU：{s.Cpus[0].Name}｜{s.Cpus[0].NumberOfCores}核/{s.Cpus[0].NumberOfLogicalProcessors}线程");
        sb.AppendLine($"内存：{s.MemoryModules.Count} 条｜共 {HealthEngine.Fmt((ulong)s.MemoryModules.Sum(m => (long)m.Capacity))}");
        sb.AppendLine($"物理磁盘：{s.Disks.Count} 块｜逻辑分区：{s.LogicalDisks.Count} 个");
        sb.AppendLine($"显卡：{s.Gpus.Count} 个｜网卡：{s.Networks.Count} 个");
        if (s.Perf is not null)
            sb.AppendLine($"实时：CPU {s.Perf.CpuPercent}%｜内存 {HealthEngine.Fmt(s.Perf.RamUsedBytes)}/{HealthEngine.Fmt(s.Perf.RamTotalBytes)}");
        sb.AppendLine($"驱动仓库第三方包：{s.DriverStore.Count} 个");
        sb.AppendLine();
        sb.AppendLine("使用左侧导航查看硬件明细、健康检测与驱动管理。");
        return sb.ToString();
    }

    private static string BuildHardware(SystemSnapshot s)
    {
        var sb = new StringBuilder();
        sb.AppendLine("【CPU】");
        foreach (var c in s.Cpus)
            // Win32_Processor 的 L2/L3CacheSize 单位是 KB，需乘 1024 转成字节再格式化
            sb.AppendLine($"  {c.Name}｜{c.NumberOfCores}核/{c.NumberOfLogicalProcessors}线程｜最大 {c.MaxClockSpeed} MHz｜L2 {HealthEngine.Fmt((ulong)Math.Max(0, c.L2CacheSize) * 1024UL)}｜L3 {HealthEngine.Fmt((ulong)Math.Max(0, c.L3CacheSize) * 1024UL)}");

        sb.AppendLine("【内存】");
        foreach (var m in s.MemoryModules)
            sb.AppendLine($"  {m.DeviceLocator}：{HealthEngine.Fmt(m.Capacity)} {m.Speed}MHz {m.Manufacturer} {m.PartNumber}｜序列号 {Sn(m.SerialNumber)}");
        sb.AppendLine($"  插槽 {s.MemoryArrays.Sum(a => a.MemoryDevices)} 个，已用 {s.MemoryModules.Count} 条");

        sb.AppendLine("【物理磁盘】");
        foreach (var d in s.Disks)
            sb.AppendLine($"  磁盘{d.Index}：{d.Model}｜{HealthEngine.Fmt(d.Size)}｜{d.InterfaceType}｜状态 {d.Status}｜[{string.Join(",", d.LogicalDriveLetters)}]｜序列号 {Sn(d.SerialNumber)}");

        sb.AppendLine("【逻辑磁盘】");
        foreach (var d in s.LogicalDisks)
        {
            double pct = d.Size > 0 ? d.FreeSpace * 100.0 / d.Size : 0;
            sb.AppendLine($"  {d.DeviceID}：总 {HealthEngine.Fmt(d.Size)}｜剩 {HealthEngine.Fmt(d.FreeSpace)} ({pct:F1}%)｜{d.FileSystem}");
        }

        sb.AppendLine("【显卡】");
        foreach (var g in s.Gpus)
            sb.AppendLine($"  {g.Name}｜显存 {HealthEngine.Fmt(g.AdapterRAM)}｜驱动 {g.DriverVersion}");

        sb.AppendLine("【网卡（物理）】");
        foreach (var n in s.Networks)
            sb.AppendLine($"  {n.Name}｜MAC {n.MACAddress}｜{n.NetConnectionID}");

        sb.AppendLine("【主板 / BIOS】");
        sb.AppendLine($"  主板：{s.Board?.Manufacturer} {s.Board?.Product}");
        sb.AppendLine($"  BIOS：{s.Bios?.Manufacturer} {s.Bios?.SMBIOSBIOSVersion}");
        return sb.ToString();
    }

    private static string Sn(string? serial) => string.IsNullOrWhiteSpace(serial) ? "（未提供）" : serial;

    private static string BuildDriverList(List<DriverRecord> drivers)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"共 {drivers.Count} 条已安装驱动（按提供方）：");
        foreach (var d in drivers
                 .GroupBy(x => string.IsNullOrWhiteSpace(x.DriverProviderName) ? "(未标注提供方)" : x.DriverProviderName)
                 .OrderByDescending(g => g.Count())
                 .Take(40))
        {
            sb.AppendLine($"  {d.Key}：{d.Count()} 个");
        }
        sb.AppendLine();
        sb.AppendLine("（完整列表可用“导出CSV”获取，或在下方输入 INF 进行增删操作）");
        return sb.ToString();
    }
}
