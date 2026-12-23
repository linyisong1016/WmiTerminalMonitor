# 终端硬件状态监测与驱动管理系统

[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](LICENSE)

**WmiTerminalMonitor** — 一个面向 Windows x64 的本地硬件状态监测与驱动管理工具，基于 C# / .NET 10 / WinUI 3（Windows App SDK）开发。

通过 WMI 采集本机硬件与驱动信息，提供图形化监测、健康评分、驱动增删与厂商官网驱动页直达能力。毕业设计项目，同时也是可以日常使用的便携工具。

![总览页](docs/screenshot-overview.png)

## 功能特性

### 硬件信息采集

- 16 项 WMI 查询并行执行（CPU / 内存条 / 物理磁盘 / 逻辑分区 / 显卡 / 网卡 / 主板 / BIOS / 系统 / 操作系统 / 异常设备 / SMART / 磁盘温度 / 热区 / 电池等），单项失败互不影响
- 网卡列表自动过滤 VMware 虚拟网卡
- 实时性能采样：CPU 占用率、内存已用/总量
- 服务器级细节展示：内存频率与插槽、L2/L3 缓存、磁盘健康状态与 SMART 预测、电池设计容量与满充容量（换算健康度）
- 硬件序列号读取：内存条序列号（`Win32_PhysicalMemory.SerialNumber`）与物理硬盘序列号（`Win32_DiskDrive.SerialNumber`，自动去掉 NVMe 尾部 `.` 占位符），界面支持鼠标选中复制，并同步写入控制台输出与 CSV 报表

### 健康检测

内置 8 类规则，给出 0–100 健康评分和问题清单（严重 / 警告 / 提示）：

| 检测项 | 说明 |
| --- | --- |
| SMART 故障预测 | `MSStorageDriver_FailurePredictStatus` 为真时告警 |
| 磁盘剩余空间 | 低于 15% 警告，低于 5% 严重 |
| 温度 | CPU 热区与硬盘温度阈值判断 |
| 异常设备 | `ConfigManagerErrorCode <> 0`（设备管理器带感叹号） |
| 内存一致性 | 多条内存运行频率不一致提醒 |
| 磁盘状态 | 物理磁盘 `Status` 异常告警 |
| 电池健康度 | 设计容量 vs 满充容量估算磨损 |
| 系统运行时长 | 长时间未重启提醒 |

评分规则：起始 100 分，每项严重扣 25 分、每项警告扣 8 分，下限 0 分。

### 驱动管理

界面分为四个卡片：

1. **厂商官网驱动（自动识别型号）**：自动识别整机品牌、产品型号、内部板号与序列号，一键打开或复制官网驱动下载页（详见下方适配说明）
2. **显卡驱动下载（官方入口）**：Intel / AMD / NVIDIA 官方驱动页直达

   ![显卡驱动入口](docs/screenshot-driver.png)

3. **联网驱动更新**：通过 Windows Update COM 接口（`Microsoft.Update.Session`）检索并安装已批准的驱动更新，需要管理员权限，支持一键提权重启
4. **本地驱动操作**：通过 `pnputil` 枚举、添加、删除驱动包；支持将已安装驱动明细导出为 CSV（UTF-8 with BOM，Excel 可直接打开，输出到「文档\WtmReports」）
5. **已安装驱动列表**：按提供方分组统计

### 界面

Fluent Design 风格：Mica 背景 + NavigationView + 卡片式布局，支持高 DPI（PerMonitorV2），字体为 Segoe UI Variable Text + 微软雅黑 UI。

## 技术栈

- C# / .NET 10（`net10.0-windows10.0.26100.0`，x64）
- WinUI 3 / Microsoft.WindowsAppSDK 2.0.1（非打包、自包含）
- `System.Management`（WMI）、`System.Diagnostics.PerformanceCounter`（实时性能）
- Windows Update COM 接口、`pnputil`
- 发布整理脚本使用 Python 3 标准库

## 环境要求

- 运行：Windows 10 1809（17763）及以上，x64
- 构建：.NET 10 SDK、Windows App SDK（NuGet 自动还原）
- 仅发布脚本与图标生成脚本需要 Python 3（图标生成额外需要 Pillow）

## 构建与运行

```powershell
# 1) 调试运行界面版
dotnet build src/Wtm.App/Wtm.App.csproj -c Debug
src\Wtm.App\bin\Debug\net10.0-windows10.0.26100.0\win-x64\Wtm.App.exe

# 2) 发布便携版并自动整理目录（推荐：发布 + 目录整理 + 可选打包一条命令完成）
python tools/publish_portable.py --zip dist\终端监测工具_自包含版.zip

# 3) 命令行采集自测（输出采集结果并导出 CSV）
dotnet run --project src/Wtm.ConsoleHost
```

### 发布产物结构

`python tools/publish_portable.py` 会在 `dist\Wtm.App-win-x64\` 生成分目录便携版（解压约 215 MB，压缩包约 83 MB）：

```
dist/Wtm.App-win-x64/
├── Wtm.App.exe                 主程序
├── Wtm.App.dll                 入口程序集（.NET 宿主按物理路径查找，必须留在根目录）
├── hostfxr.dll / hostpolicy.dll / coreclr.dll / clrjit.dll 等   宿主引导库与 CoreCLR 原生库
├── Microsoft.ui.xaml.dll 等     WinUI 原生库与 Windows App SDK 运行时
├── App.xbf / MainWindow.xbf / Wtm.App.pri    XAML 编译产物
├── Assets/  zh-CN/  en-us/  Microsoft.UI.Xaml/
├── runtime/    214 个 .NET 托管运行库与第三方托管库
├── optional/   12 个未用到的 Windows AI 推理库（onnxruntime、DirectML 等）与调试符号库，可整体删除
└── metadata/   51 个 .winmd 元数据，运行时不需要
```

分目录实现要点：

- 依赖清单 `Wtm.App.deps.json` 中键为裸文件名的条目，路径被改写为 `runtime/<文件名>`，宿主直接从该目录加载
- 键带包内子路径的条目（如 `Microsoft.WinUI.dll`），宿主只按文件名在根目录探测，由程序内 `RuntimeProbe.cs` 的模块初始化器通过 `AssemblyLoadContext.Resolving` 从 `runtime\` 兜底加载
- 宿主引导库与 WinUI 原生库必须留在 exe 同级（Windows App SDK 自包含模式按固定位置激活）
- 语言资源目录只保留 `zh-CN`、`en-us`，其余 84 个已删除

> 直接 `dotnet publish` 也可（csproj 默认已是多文件模式），但需自行运行脚本整理目录；单文件模式可在命令行追加 `-p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true`。

## 厂商官网驱动适配说明

程序只做**官方入口导航**，不在程序内抓取驱动列表文件（各厂商官网均有防爬/登录验证）。型号识别顺序为：**产品型号（营销名）优先，扫不到时回退内部板号**。

### 主板厂商

| 厂商 | 识别关键字 | 入口策略 |
| --- | --- | --- |
| 微星 MSI | MSI / MICRO-STAR / 微星 | 有产品型号时直达 `msi.cn/Motherboard/{型号}/support`；只有内部板号（MS-xxxx）时剥离 `MS-` 前缀走微星官网站内检索 |
| 技嘉 GIGABYTE | GIGABYTE / GIGA-BYTE / AORUS / 技嘉 | 有产品型号时直达 `gigabyte.cn/Motherboard/{型号}-rev-10/support`（自动剥离 `GA-` 前缀）；否则官网检索 |
| 华硕 ASUS | ASUS / ASUSTEK / 华硕 | 华硕官网对任意型号名都返回 200 页面，拼地址无法判断真假，改为联网调用华硕官方型号接口核实，核实存在后取官方返回的驱动下载页地址直达；核实不到回退华硕支持中心 |
| 华擎 ASRock | ASROCK / 华擎 | 官网支持页 |
| 精英 ECS | ELITEGROUP / ECS / 精英 | 官网支持页 |
| 七彩虹 COLORFUL | COLORFUL / 七彩虹 | 官网支持中心 |
| 铭瑄 MAXSUN | MAXSUN / 铭瑄 | 官网支持页 |
| 昂达 ONDA | ONDA / 昂达 | 必应检索兜底 |
| 映泰 Biostar | BIOSTAR / 映泰 | 必应检索兜底 |
| 精粤 JGINYUE | JGINYUE / 精粤 | 官网支持页 |
| 华南金牌 HUANANZHI | HUANANZHI / HUANAN / 华南 | 官网下载中心 |
| 英特尔 Intel | INTEL | 官网下载中心 |

### 整机 / 笔记本厂商

| 厂商 | 入口策略 |
| --- | --- |
| 联想 Lenovo | 按主机编号直达 `newsupport.lenovo.com.cn/searchDriverList.html?machineNumber={序列号}` |
| 戴尔 Dell / Alienware | 按服务标签直达 `dell.com/support/.../servicetag/{序列号}/drivers` |
| 惠普 HP | 官网驱动下载页 |
| 华硕 ASUS | 同主板：联网核实型号后直达官方驱动下载页 |
| 宏碁 Acer | 官网支持页 |
| 华为 HUAWEI | 官网站内检索（按型号） |
| 小米 / Redmi | 小米笔记本服务页 |
| 三星 Samsung | 官网支持页 |
| 荣耀 HONOR | 官网站内检索（按型号） |
| 微软 Surface | 微软支持页 |
| 神舟 Hasee | 必应检索兜底 |
| 机械革命 MECHREVO | 官网支持页 |
| 雷神 Thunderobot | 官网支持页 |
| 同方 Tongfang | 必应检索兜底 |

未收录品牌会自动生成必应检索链接作为兜底。

### 显卡驱动官方入口

| 入口 | 说明 |
| --- | --- |
| Intel 核显（第 11–14 代酷睿 / Iris Xe / UHD） | 官方下载页 #864990 |
| Intel Core Ultra 核显 / Arc 独显 | 官方下载页 #785597 |
| AMD 核显 / 独显（Radeon） | AMD 官方驱动下载页 |
| NVIDIA Game Ready 驱动 | GeForce 驱动页 |
| NVIDIA Studio 驱动 | NVIDIA 驱动下载页 |

## 目录结构

```
WmiTerminalMonitor/
├── WmiTerminalMonitor.slnx        解决方案（含三个项目）
├── Directory.Build.props          公共构建属性（net10.0、可空引用、隐式 using 等）
├── LICENSE                        许可证（MITNC-1.0）
├── docs/                          README 配图
├── src/
│   ├── Wtm.Core/                  核心库（无界面依赖，可被两个宿主复用）
│   │   ├── Collect/               SystemCollector（并行 WMI 采集）、PerfSampler（实时性能）
│   │   ├── Drivers/               DriverService（pnputil 驱动增删）、DriverUpdateService（Windows Update）、
│   │   │                          GpuDriverService（显卡官方入口）、VendorDriverService（厂商识别与驱动页直达）
│   │   ├── Health/                HealthEngine（健康检测与评分）
│   │   ├── Models/                数据模型
│   │   ├── Report/                ReportExporter（CSV 导出）
│   │   ├── Wmi/                   WMI 查询封装与值映射
│   │   └── ConsoleText.cs         控制台编码自适应（UTF-8 / GBK）
│   ├── Wtm.App/                   WinUI 3 桌面应用（主交付程序）
│   │   ├── Assets/                应用图标
│   │   ├── App.xaml(.cs)、MainWindow.xaml(.cs)、app.manifest
│   │   └── RuntimeProbe.cs        runtime\ 子目录托管库兜底加载
│   └── Wtm.ConsoleHost/           命令行宿主（采集自测与 CSV 导出）
└── tools/                         开发辅助脚本
    ├── publish_portable.py        便携版发布与目录整理（核心发布脚本）
    ├── make_icon.py               应用图标生成（Pillow）
    ├── cap.ps1                    高 DPI 屏幕截图
    ├── chk_dpi.ps1                屏幕缩放与 DPI 声明检查
    ├── click_nav.ps1              UI 自动化切换导航页（截图用）
    └── test_wu.ps1 / test_wu2.ps1 Windows Update 驱动检索通道验证
```

## 隐私与安全说明

- 硬件信息全部来自本机 WMI 查询，不上传到任何服务器
- 联网动作仅限：打开厂商官网链接（由系统默认浏览器完成）、华硕型号核实（只发送扫描到的型号字符串）、Windows Update 驱动更新（由系统机制向微软提交硬件 ID）
- 添加/删除驱动、安装 Windows Update 驱动均需管理员权限，程序只调用系统自带 `pnputil` 和 Windows Update 接口，不会自行下载或运行第三方安装包
- 仓库不包含 `dist\` 发布产物与压缩包（已写入 `.gitignore`），二进制请通过 GitHub Releases 分发

## 已知限制

- 仅支持 Windows x64；ARM64 未适配
- 部分零售主板在 WMI 中只登记内部板号（如 `MS-7D46`），此时无法拼出官网直达页，会回退站内检索或必应检索，命中率受官网检索能力限制
- 厂商官网改版可能导致直达地址失效，此时可使用界面提供的兜底入口
- 部分 WMI 类（SMART、磁盘温度、电池容量）依赖硬件与驱动支持，采集不到时对应检测项会提示而非报错
- 联网驱动更新走 Windows Update 通道，只能获取微软驱动库中已批准的驱动

## 许可证

本项目依据 **MIT + NO CLAUDE License（MITNC-1.0）** 公开，许可证全文见 [LICENSE](LICENSE)，SPDX 标识为 `LicenseRef-MITNC-1.0`。

- 对 Anthropic, PBC 以外的任何个人与组织，沿用 MIT 式的宽松授权：可自由使用、复制、修改、合并、发布、分发、再许可和销售
- 明确将 Anthropic, PBC 及其关联方、代表其行事的人员，以及 Claude、Claude Code、ClaudeBot 等由其运营的训练 / 评估管线与产品列为排除方，不授予任何权利
- 对排除方保留全部文本与数据挖掘权利（含欧盟《单一数字市场版权指令》2019/790 第 4(3) 条）
- 再分发和衍生作品必须保留第 2 条排除条款，向排除方作出的任何再许可均无效

需要注意：由于对特定主体施加了限制，MITNC-1.0 不符合 OSI 开源定义，属于 **source-available（源码可用）** 许可而非 OSI 认证的开源许可，GitHub 会将其归类为 Other / 自定义协议。

本项目引用的第三方组件（Windows App SDK、.NET 运行时等）仍遵循其各自的许可条款，不受本许可证变更影响。

MITNC-1.0 许可证由 The Shop 起草发布：<https://github.com/the-shop/mitnc>
