using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using Wtm.Core.Models;

namespace Wtm.Core.Drivers;

/// <summary>厂商官网驱动入口信息。</summary>
public class VendorDriverLink
{
    public string Brand { get; set; } = "";
    public string ModelText { get; set; } = "";
    /// <summary>主板编号（Win32_BaseBoard.Product），DIY 主机常为厂商内部板号。</summary>
    public string BoardCode { get; set; } = "";
    public string SerialNumber { get; set; } = "";
    /// <summary>主链接：按产品型号拼出的官网直达页，或检索/序列号入口。</summary>
    public string MainUrl { get; set; } = "";
    /// <summary>官网支持页兜底入口。</summary>
    public string FallbackUrl { get; set; } = "";
    public string Note { get; set; } = "";
    /// <summary>是否按扫描到的产品型号拼出了官网直达下载页。</summary>
    public bool DirectHit { get; set; }
    /// <summary>实际使用的检索词（产品型号优先，缺失时退回内部板号）。</summary>
    public string SearchTerm { get; set; } = "";
}

/// <summary>
/// 自动识别整机品牌与型号（Win32_ComputerSystem / Win32_BaseBoard / Win32_BIOS），
/// 生成对应厂商官网的驱动下载页链接，并用系统默认浏览器打开。
/// 覆盖主流整机厂（联想/戴尔/惠普/华硕/宏碁/华为/小米/三星/荣耀/微软 Surface/
/// 神舟/机械革命/雷神）与主板厂（微星/技嘉/华擎/精英/七彩虹/铭瑄/昂达/映泰/
/// 精粤/华南/英特尔）。
/// 链接策略（2026-12 重新核验）：
/// 1) 能扫到产品型号（营销型号）时，优先按型号拼官网直达下载页：
///    微星主板 /Motherboard/{型号}/support、技嘉主板 /Motherboard/{型号}-rev-10/support，
///    以及整机厂按序列号直达的入口；
/// 2) 华硕官网对任意型号名都返回 200 页面（未必有驱动），拼地址无法判断真假，
///    改由 VerifyAsync 联网向华硕官方型号接口核实，核实到再给直达下载页；
/// 3) 扫不到产品型号（零售主板在 WMI 常只登记内部板号如 MS-7D46）或该型号无法拼出
///    官网地址时，回退到厂商官网站内检索页或必应检索（实测必应检索内部板号命中率低，
///    仅作为最后兜底）。
/// 厂商官网驱动接口均有防爬/登录验证，程序内直接抓取列表不可行，只做入口导航。
/// </summary>
public static class VendorDriverService
{
    /// <summary>厂商配置：匹配关键字（大写包含匹配）、显示名、直达页生成、检索入口、兜底官网、备注。</summary>
    private sealed class Vendor
    {
        public string[] Keys { get; init; } = Array.Empty<string>();
        public string Brand { get; init; } = "";
        /// <summary>按产品型号拼官网直达下载页；返回 null 表示该型号无法直达（回退检索）。</summary>
        public Func<string, string?>? Direct { get; init; }
        /// <summary>回退主链接，参数为（检索词=产品型号或内部板号, 序列号）；null 表示走必应检索。</summary>
        public Func<string, string, string>? Main { get; init; }
        /// <summary>必应检索后缀（Direct 与 Main 均为 null 时必填），如 "msi support"。</summary>
        public string SearchSuffix { get; init; } = "";
        public string Fallback { get; init; } = "";
        public string Note { get; init; } = "";
    }

    private static string Bing(string q, string suffix) =>
        $"https://www.bing.com/search?q={Uri.EscapeDataString(q + " " + suffix)}";

    private static readonly Vendor[] Vendors =
    {
        // —— 主板厂：有产品型号走官网直达，只有内部板号时回退站内检索 ——
        new()
        {
            Keys = new[] { "MSI", "MICRO-STAR", "微星" },
            Brand = "微星 (MSI)",
            Direct = q => LooksLikeMotherboardModel(q)
                ? $"https://www.msi.cn/Motherboard/{Slug(q)}/support"
                : null,
            // 实测微星站内检索接口对 "MS-7D46" 报错，用 "7D46" 才能命中同一板号下的多款产品
            Main = (q, sn) => "https://www.msi.cn/search?q=" + Uri.EscapeDataString(StripBoardPrefix(q)),
            Fallback = "https://www.msi.cn/support",
            Note = "未识别到可直达的产品型号（微星零售主板在系统中常只登记内部板号 MS-xxxx），已改为按扫描到的型号/板号生成微星官网站内检索入口，结果中会列出同一板号下的多款产品；序列号：",
        },
        new()
        {
            Keys = new[] { "GIGABYTE", "GIGA-BYTE", "AORUS", "技嘉" },
            Brand = "技嘉 (GIGABYTE)",
            Direct = q => LooksLikeMotherboardModel(q)
                ? $"https://www.gigabyte.cn/Motherboard/{Slug(q.StartsWith("GA-", StringComparison.OrdinalIgnoreCase) ? q[3..] : q)}-rev-10/support"
                : null,
            Main = (q, sn) => "https://www.gigabyte.cn/Search?q=" + Uri.EscapeDataString(q),
            Fallback = "https://www.gigabyte.cn/Support",
            Note = "未识别到可直达的主板产品型号（技嘉主板在系统中登记的多为板号 GA-xxxx），已改为生成技嘉官网中文站内检索入口；序列号：",
        },
        new()
        {
            Keys = new[] { "ASROCK", "华擎" },
            Brand = "华擎 (ASRock)",
            SearchSuffix = "asrock support",
            Fallback = "https://www.asrock.com/support/index.asp",
            Note = "华擎官网有反爬验证，无法探测直达规律，已生成检索入口；序列号：",
        },
        new()
        {
            Keys = new[] { "ELITEGROUP", "ECS", "精英" },
            Brand = "精英 (ECS)",
            SearchSuffix = "ecs motherboards support",
            Fallback = "https://www.ecs.com.tw",
            Note = "精英主板支持页可按型号查找驱动；序列号：",
        },
        new()
        {
            Keys = new[] { "COLORFUL", "七彩虹", "COLORFUL TECHNOLOGY" },
            Brand = "七彩虹 (COLORFUL)",
            SearchSuffix = "colorful support 驱动",
            Fallback = "https://www.colorful.cn",
            Note = "七彩虹官网支持中心可按型号下载主板/显卡驱动；序列号：",
        },
        new()
        {
            Keys = new[] { "MAXSUN", "铭瑄" },
            Brand = "铭瑄 (MAXSUN)",
            SearchSuffix = "maxsun 铭瑄 支持 驱动",
            Fallback = "https://www.maxsun.com.cn",
            Note = "铭瑄官网支持中心可按型号下载驱动；序列号：",
        },
        new()
        {
            Keys = new[] { "ONDA", "昂达" },
            Brand = "昂达 (ONDA)",
            SearchSuffix = "昂达 主板 驱动 支持",
            Fallback = "",
            Note = "昂达官网直连不稳定，已生成检索入口，结果中可进入昂达官方支持页；序列号：",
        },
        new()
        {
            Keys = new[] { "BIOSTAR", "映泰" },
            Brand = "映泰 (Biostar)",
            SearchSuffix = "biostar support",
            Fallback = "",
            Note = "映泰官网直连不稳定，已生成检索入口，结果中可进入官网下载页；序列号：",
        },
        new()
        {
            Keys = new[] { "JGINYUE", "精粤" },
            Brand = "精粤 (JGINYUE)",
            SearchSuffix = "jginyue 精粤 驱动",
            Fallback = "https://www.jginyue.com",
            Note = "精粤官网下载中心可按型号查找驱动；序列号：",
        },
        new()
        {
            Keys = new[] { "HUANANZHI", "HUANAN", "华南" },
            Brand = "华南金牌 (HUANANZHI)",
            SearchSuffix = "huananzhi driver",
            Fallback = "https://www.huananzhi.com",
            Note = "华南金牌主板多为 X79/X99 等板号，官网下载中心按型号查找；序列号：",
        },
        new()
        {
            Keys = new[] { "INTEL" },
            Brand = "英特尔 (Intel)",
            SearchSuffix = "intel motherboard support",
            Fallback = "https://www.intel.cn",
            Note = "英特尔主板驱动多已并入芯片组驱动，可在官网下载中心查找；序列号：",
        },
        // —— 整机厂（支持按序列号/型号直达）——
        new()
        {
            Keys = new[] { "LENOVO", "联想" },
            Brand = "联想 (Lenovo)",
            Main = (q, sn) => string.IsNullOrEmpty(sn)
                ? "https://newsupport.lenovo.com.cn/"
                : "https://newsupport.lenovo.com.cn/searchDriverList.html?machineNumber=" + Uri.EscapeDataString(sn),
            Fallback = "https://newsupport.lenovo.com.cn/",
            Note = "联想服务官网按主机编号自动匹配机型驱动；序列号：",
        },
        new()
        {
            Keys = new[] { "DELL", "ALIENWARE" },
            Brand = "戴尔 (Dell)",
            Main = (q, sn) => string.IsNullOrEmpty(sn)
                ? "https://www.dell.com/support/home/zh-cn"
                : "https://www.dell.com/support/home/zh-cn/product-support/servicetag/" + Uri.EscapeDataString(sn) + "/drivers",
            Fallback = "https://www.dell.com/support/home/zh-cn",
            Note = "戴尔支持站按服务编号定位驱动；序列号：",
        },
        new()
        {
            Keys = new[] { "HEWLETT", "HP" },
            Brand = "惠普 (HP)",
            Main = (q, sn) => "https://support.hp.com/cn-zh/drivers",
            Fallback = "https://support.hp.com/cn-zh",
            Note = "惠普驱动页支持自动检测或输入序列号 ",
        },
        new()
        {
            Keys = new[] { "ASUS", "华硕", "ASUSTEK" },
            Brand = "华硕 (ASUS)",
            // 实测华硕官网对任意型号名都返回 200 的页面（未必有驱动），只靠拼地址无法判断真假，
            // 所以华硕不设 Direct：由 VerifyAsync 联网查华硕官方型号接口核实后再给直达下载页，
            // 核实不到时保留官网支持中心入口。
            Main = (q, sn) => "https://www.asus.com.cn/support/",
            Fallback = "https://www.asus.com.cn/support/",
            Note = "华硕官网对任意型号名都会返回页面，已改为联网向华硕官网核实该型号；未能核实时请用华硕支持中心按型号查找。序列号：",
        },
        new()
        {
            Keys = new[] { "ACER", "宏碁" },
            Brand = "宏碁 (Acer)",
            Main = (q, sn) => "https://www.acer.com.cn/support.html",
            Fallback = "https://www.acer.com.cn/support.html",
            Note = "宏碁支持页输入序列号 ",
        },
        new()
        {
            Keys = new[] { "HUAWEI", "华为" },
            Brand = "华为 (HUAWEI)",
            Main = (q, sn) => "https://consumer.huawei.com/cn/support/search/?keyword=" + Uri.EscapeDataString(q),
            Fallback = "https://consumer.huawei.com/cn/support/",
            Note = "已按型号生成华为官网服务站内检索入口；序列号：",
        },
        new()
        {
            Keys = new[] { "XIAOMI", "REDMI", "小米" },
            Brand = "小米 (Xiaomi)",
            Main = (q, sn) => "https://www.mi.com/service/mi-laptop",
            Fallback = "https://www.mi.com/service",
            Note = "小米笔记本服务页；序列号：",
        },
        new()
        {
            Keys = new[] { "SAMSUNG", "三星" },
            Brand = "三星 (Samsung)",
            Main = (q, sn) => "https://www.samsung.com.cn/support/",
            Fallback = "https://www.samsung.com.cn/support/",
            Note = "三星中国支持页按型号查找驱动；序列号：",
        },
        new()
        {
            Keys = new[] { "HONOR", "荣耀" },
            Brand = "荣耀 (HONOR)",
            Main = (q, sn) => "https://www.honor.com/cn/support/search/?keyword=" + Uri.EscapeDataString(q),
            Fallback = "https://www.honor.com/cn/support/",
            Note = "已按型号生成荣耀官网服务站内检索入口；序列号：",
        },
        new()
        {
            Keys = new[] { "MICROSOFT", "SURFACE" },
            Brand = "微软 Surface",
            Main = (q, sn) => "https://support.microsoft.com/en-us/surface",
            Fallback = "https://support.microsoft.com/en-us/surface",
            Note = "Surface 驱动与固件由微软支持页统一提供，也可用 Windows 更新获取；序列号：",
        },
        new()
        {
            Keys = new[] { "HASEE", "HASEE COMPUTER", "神舟" },
            Brand = "神舟 (Hasee)",
            SearchSuffix = "hasee 神舟 支持 驱动",
            Fallback = "",
            Note = "神舟官网直连不稳定，已生成检索入口，结果中可进入神舟官方服务页；序列号：",
        },
        new()
        {
            Keys = new[] { "MECHREVO", "MECHREOV", "机械革命" },
            Brand = "机械革命 (MECHREVO)",
            SearchSuffix = "mechrevo 机械革命 驱动",
            Fallback = "https://www.mechrevo.com",
            Note = "机械革命官网服务支持页按型号下载驱动；序列号：",
        },
        new()
        {
            Keys = new[] { "THUNDEROBOT", "THUNDER", "雷神" },
            Brand = "雷神 (Thunderobot)",
            SearchSuffix = "thunderobot 雷神 驱动",
            Fallback = "https://www.thunderobot.com",
            Note = "雷神官网服务支持页按型号下载驱动；序列号：",
        },
        new()
        {
            Keys = new[] { "TONGFANG", "同方", "TF7", "ZENITH" },
            Brand = "同方 (Tongfang)",
            SearchSuffix = "同方 电脑 驱动 支持",
            Fallback = "",
            Note = "同方多为代工机型，已生成检索入口；序列号：",
        },
    };

    public static VendorDriverLink? Detect(SystemSnapshot s)
    {
        var brandRaw = FirstNonEmpty(s.System?.Manufacturer, s.Board?.Manufacturer, s.Bios?.Manufacturer);
        var modelRaw = FirstNonEmpty(s.System?.Model);
        var familyRaw = FirstNonEmpty(s.System?.SystemFamily);
        var rawModel = FirstNonEmpty(s.System?.Model, s.System?.SystemFamily, s.Board?.Product);
        var boardCode = FirstNonEmpty(s.Board?.Product);
        var sn = FirstNonEmpty(s.Bios?.SerialNumber, s.Board?.SerialNumber);
        if (string.IsNullOrEmpty(brandRaw)) return null;

        // 产品型号优先：依次尝试系统型号、系统系列（整机营销名常在这里）、主板型号，
        // 剔除括号里的内部板号；都扫不到产品型号时退回内部板号
        var productModel = CleanProductModel(modelRaw, boardCode);
        // 系统型号若只是 GA- 这类板号写法，而系统系列里有正式营销名，优先用营销名
        if (productModel.Length > 0 && BareBoardCodeRegex.IsMatch(productModel))
        {
            var fam = CleanProductModel(familyRaw, boardCode);
            if (fam.Length > 0) productModel = fam;
        }
        if (productModel.Length == 0) productModel = CleanProductModel(familyRaw, boardCode);
        if (productModel.Length == 0) productModel = CleanProductModel(FirstNonEmpty(s.Board?.Product), boardCode);
        var term = productModel.Length > 0 ? productModel : boardCode;
        if (term.Length == 0) term = rawModel;

        var b = brandRaw.Trim().ToUpperInvariant();
        var link = new VendorDriverLink
        {
            ModelText = productModel.Length > 0 ? productModel : rawModel,
            BoardCode = boardCode,
            SerialNumber = sn,
            SearchTerm = term,
        };

        foreach (var v in Vendors)
        {
            if (!v.Keys.Any(k => b.Contains(k))) continue;
            link.Brand = v.Brand;

            // 先尝试按产品型号拼官网直达下载页，适配不了再回退检索
            string? direct = productModel.Length > 0 ? v.Direct?.Invoke(productModel) : null;
            if (!string.IsNullOrEmpty(direct))
            {
                link.MainUrl = direct;
                link.DirectHit = true;
                link.Note = "已按扫描到的产品型号生成官网直达下载页；若官网改版导致页面无效，可用兜底官网入口手动查找。序列号：" + sn;
            }
            else
            {
                link.MainUrl = v.Main is not null ? v.Main(term, sn) : Bing(term, v.SearchSuffix);
                link.DirectHit = false;
                link.Note = v.Note + sn;
            }
            link.FallbackUrl = v.Fallback;
            return link;
        }

        // 未收录品牌：兜底生成必应检索链接（按产品型号优先、板号兜底）
        link.Brand = brandRaw;
        link.MainUrl = Bing(term, brandRaw.Split(' ')[0] + " 驱动 支持");
        link.FallbackUrl = "";
        link.Note = "未收录该品牌官网直达入口，已生成检索页：" + brandRaw + " " + term + " 驱动";
        return link;
    }

    /// <summary>用系统默认浏览器打开链接。</summary>
    public static void OpenInBrowser(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    // —— 华硕型号联网核实（华硕官网对任意型号名都返回 200 页面，拼地址无法判断真假）——

    private static readonly Lazy<HttpClient> HttpLazy = new(() =>
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0 Safari/537.36");
        c.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://www.asus.com.cn/support/");
        return c;
    });

    private static HttpClient Http => HttpLazy.Value;

    /// <summary>
    /// 联网核实整机/主板型号（目前用于华硕）：把扫描到的型号拆成若干候选写法，
    /// 逐个送华硕官方型号接口确认；确认存在后取官方返回的驱动下载页地址并覆盖主链接。
    /// 官网接口异常/超时不影响主流程，核实不到时保留 Detect 给出的回退入口。
    /// </summary>
    public static async Task VerifyAsync(SystemSnapshot s, VendorDriverLink link, CancellationToken ct = default)
    {
        if (link is null || !link.Brand.Contains("华硕", StringComparison.Ordinal)) return;
        try
        {
            foreach (var cand in AsusCandidates(s.System?.Model, s.System?.SystemFamily, s.Board?.Product))
            {
                var (pid, apiModel, display) = await AsusCheckAsync(cand, ct).ConfigureAwait(false);
                if (pid <= 0) continue;
                var url = await AsusDownloadUrlAsync(apiModel, pid, ct).ConfigureAwait(false);
                if (string.IsNullOrEmpty(url)) continue;

                link.MainUrl = url;
                link.DirectHit = true;
                if (display.Length > 0) link.ModelText = display;
                link.Note = "已在华硕官网核实该型号，并取到官方驱动下载页（华硕官网对不存在的型号也返回页面，故必须联网核实）。若官网改版导致页面无效，可用兜底入口手动查找。序列号：" + link.SerialNumber;
                return;
            }
        }
        catch
        {
            // 联网失败（断网/超时/接口变更）时保持原回退入口，不弹错
        }
    }

    /// <summary>从扫描到的原始型号串里拆出可能被华硕官网登记的写法：原串、下划线末段、末个词、型号代码。</summary>
    private static IEnumerable<string> AsusCandidates(params string?[] raws)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in raws)
        {
            var r = (raw ?? "").Trim();
            if (r.Length == 0) continue;
            var list = new List<string> { r };
            if (r.Contains('_'))
                list.Add(r.Split('_', StringSplitOptions.RemoveEmptyEntries).Last().Trim());
            var toks = r.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (toks.Length > 1) list.Add(toks[^1]);
            foreach (var t in toks)
                if (Regex.IsMatch(t, @"^[A-Z]{1,4}\d{3,5}[A-Z]{0,4}$", RegexOptions.IgnoreCase)) list.Add(t);

            foreach (var x in list)
                foreach (var v in new[] { x, x.ToLowerInvariant() })
                    if (v.Length >= 2 && seen.Add(v)) yield return v;
        }
    }

    /// <summary>华硕官方型号接口：返回 (产品ID, 接口登记型号, 显示用营销名)；0 表示该写法查不到。</summary>
    private static async Task<(int Pid, string ApiModel, string Display)> AsusCheckAsync(string cand, CancellationToken ct)
    {
        var url = "https://www.asus.com.cn/support/webapi/Product/CheckModelExists?website=cn&model=" +
                  Uri.EscapeDataString(cand) + "&siteID=www&sitelang=cn";
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url, ct).ConfigureAwait(false));
        var root = doc.RootElement;
        if (!root.TryGetProperty("Message", out var msg) || msg.GetString() != "SUCCESS") return (0, "", "");
        if (!root.TryGetProperty("Result", out var res) || !res.TryGetProperty("Obj", out var obj) ||
            obj.ValueKind != JsonValueKind.Object) return (0, "", "");
        int pid = obj.TryGetProperty("productId", out var p) && p.TryGetInt32(out var pv) ? pv : 0;
        string apiModel = obj.TryGetProperty("model", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() ?? "" : "";
        string mkt = obj.TryGetProperty("mktmodel", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() ?? "" : "";
        return (pid, apiModel, mkt.Length > 0 ? mkt : apiModel);
    }

    /// <summary>取华硕官方支持页里“驱动程序与工具软件”一栏的地址。</summary>
    private static async Task<string?> AsusDownloadUrlAsync(string apiModel, int pid, CancellationToken ct)
    {
        var url = "https://www.asus.com.cn/support/api/product.asmx/GetPDSupportTab?website=cn&model=" +
                  Uri.EscapeDataString(apiModel) + "&pdid=" + pid + "&siteID=www&sitelang=cn";
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url, ct).ConfigureAwait(false));
        if (!doc.RootElement.TryGetProperty("Result", out var res) ||
            !res.TryGetProperty("Obj", out var obj) || obj.ValueKind != JsonValueKind.Array) return null;
        foreach (var it in obj.EnumerateArray())
        {
            if (it.TryGetProperty("Type", out var t) && t.GetString() == "HelpDesk_Download" &&
                it.TryGetProperty("Url", out var u))
            {
                var s = u.GetString();
                if (!string.IsNullOrWhiteSpace(s) && s.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return s;
            }
        }
        return null;
    }

    // —— 型号清洗与官网直达地址生成 ——

    /// <summary>内部板号：MSI 的 MS-7D46、联想 OEM 板号 LNVNB161216 等。</summary>
    private static readonly Regex InternalCodeRegex = new(
        @"^(MS-\w{3,}|LNVNB\w+|M[A-Z]\d[\w-]*)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>看起来只是板号写法（GA-B760M-DS3H 等），不同于对外销售的产品名。</summary>
    private static readonly Regex BareBoardCodeRegex = new(
        @"^(MS-\w{3,}|GA-\w+|LNVNB\w+)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>去掉板号前缀（MS-7D46 → 7D46），站内检索更容易命中。</summary>
    private static string StripBoardPrefix(string q)
    {
        var t = q.Trim();
        return t.StartsWith("MS-", StringComparison.OrdinalIgnoreCase) ? t[3..] : t;
    }

    /// <summary>主板型号特征：含 B760/H610/Z790/B650/X670 等芯片组代号。</summary>
    private static readonly Regex MotherboardModelRegex = new(
        @"\b(B(75|85|150|250|360|365|450|460|550|560|650|660|760|840|860)|H(61|81|110|170|270|310|370|410|470|510|610|670|770|810)|Z(87|97|170|270|370|390|490|590|690|790|890)|A(320|520|620)|X(58|79|99|299|370|399|470|570|670|870)|TRX40|P67|P55|B55)\w*",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TrademarkRegex = new(@"[®™©]", RegexOptions.Compiled);
    private static readonly Regex BracketTailRegex = new(@"^(.*?)\s*[\(（]([^\)）]*)[\)）]\s*$", RegexOptions.Compiled);
    private static readonly Regex NonSlugRegex = new(@"[^A-Z0-9]+", RegexOptions.Compiled);

    /// <summary>判断型号是否为厂商内部板号（官网按营销型号组织，内部板号搜不到）。</summary>
    private static bool IsInternalCode(string s) => InternalCodeRegex.IsMatch(s.Trim());

    private static bool LooksLikeMotherboardModel(string model) => MotherboardModelRegex.IsMatch(model);

    /// <summary>型号转官网 URL 片段：转大写、空格和符号转连字符。</summary>
    private static string Slug(string model) =>
        NonSlugRegex.Replace(model.Trim().ToUpperInvariant(), "-").Trim('-');

    /// <summary>
    /// 提取产品型号：去掉商标符号，并剔除末尾括号里的内部板号
    /// （如 "PRO H610M-B DDR4 (MS-7D46)" → "PRO H610M-B DDR4"）；
    /// 本身只有内部板号或占位符时返回空串。
    /// </summary>
    private static string CleanProductModel(string raw, string boardCode)
    {
        var m = TrademarkRegex.Replace(raw ?? "", "").Trim();
        if (m.Length == 0) return "";

        var mb = BracketTailRegex.Match(m);
        if (mb.Success)
        {
            var inner = mb.Groups[2].Value.Trim();
            if (inner.Length > 0 && (IsInternalCode(inner) || inner.Equals(boardCode, StringComparison.OrdinalIgnoreCase)))
                m = mb.Groups[1].Value.Trim();
        }

        if (m.Length == 0) return "";
        if (IsInternalCode(m)) return "";
        if (Placeholders.Any(p => m.StartsWith(p, StringComparison.OrdinalIgnoreCase))) return "";
        return m;
    }

    private static readonly string[] Placeholders =
    {
        "To be filled by O.E.M.", "System manufacturer", "System Product Name",
        "Base Board Manufacturer", "Default string", "None", "Not specified",
        "Undefined", "O.E.M.", "OEM", "Type1 - O.E.M.",
    };

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (var v in values)
        {
            if (string.IsNullOrWhiteSpace(v)) continue;
            var t = v.Trim();
            bool bad = Placeholders.Any(p => t.Equals(p, StringComparison.OrdinalIgnoreCase)
                || t.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            if (!bad) return t;
        }
        return "";
    }
}
