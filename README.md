# CSV 信号绘图（CsvSignalViewer）

WPF + MVVM 小工具：把 TestingSoftware 实时记录的 CSV 打开看曲线。左侧是目录里的 CSV 列表，勾选后右侧按**单位**自动分成多张图，同一单位的多条信号叠在一张图上对比。

## 运行

```powershell
dotnet build -c Release
dotnet run -c Release
```

也可以直接用 Visual Studio 2022 打开 `CsvSignalViewer.csproj`（.NET 8 桌面开发工作负载）。

启动时不写死任何路径，由 `Services/CsvFolderLocator.cs` 动态定位 TestingSoftware 实际落盘的 CSV 目录：先探测 `%LOCALAPPDATA%` / `%APPDATA%` / 公共文档 / 我的文档下的 `TestingSoftware\RealtimeCsv`，再从注册表卸载项（`DisplayName` 含 TestingSoftware、ElectricControl）取 `InstallLocation` / `DisplayIcon` 并拼 `RealtimeCsv`、`Csv`、`Data`、`Logs` 等常见子目录，最后在 `%LOCALAPPDATA%` 下浅层搜索名为 `RealtimeCsv` 的目录。多个候选取「有 CSV 且最新」的那个；都没找到时退回程序目录 `SampleData` → 工程根 `SampleData` → 我的文档。点“选择目录…”可临时切到别的目录。

## 功能

- 左侧列表：**单选**，勾选某一项会自动取消其它项，主信息显示 SN（可直接从文件名 `RT_{MAC}_{SN}_{时间}` 解析，不用等解析完成）、文件名（超长省略，悬停看完整路径）、解析状态（行数 / 可绘列数）；启动默认勾选第一个文件。“取消选择”清空图表。
- 右侧图表：按列名括号里的单位分组，例如 `A` 一张图（母线电流 / Iq / Id / 相电流）、`V` 一张图（母线电压）、`RPM` 一张图、`℃` 一张图（电机温度 / MCU温度）；没有单位的列（如故障码），以及单位本身就写成 `N/A`、`NA`、`-`、`—` 的列，统一进“N/A”图。同义单位（`A`/`安`、`V`/`VDC`、`RPM`/`r/min`、`℃`/`°C`）合并成同一组。图表顺序固定为 电流 → 电压 → 转速 → 温度 → 其它 → N/A。
- 曲线颜色按「组内线序」分配，同一张图里的曲线颜色两两不同，便于区分（例如 ℃ 图里电机温度与 MCU 温度）。
- 曲线名格式 `SN · 列名`，图例超出宽度自动换行，超出三行显示 `+N 条`。
- 鼠标移到曲线上：出现竖直虚线，各曲线在光标时间的采样点打标记，并在光标旁浮层显示 `t = x.xxx s` 和每条曲线该时刻的数值（二分查找最近采样点，不做插值，所以读到的都是真实帧值）。
- 图表事件标注：**每一张图**都会在对应时间画竖直虚线——橙色 `故障触发 0xXXXX · t s`（故障码首次非 0 的帧，故障码为空时回退到历史故障码），红色 `测试失败 · t s`（`事件` 列出现“测试失败”的时刻）；时间轴会自动把事件时刻纳入，不会被截断。
- 时间轴按文件首帧归零，单位秒；数值轴自动量程（含 6% 余量，平坦信号自动加 ±10% 上下限）。
- 交互：按住鼠标左键在绘图区拖动可平移该图，双击复位；每张图的视图各自独立（不提供滚轮缩放）。
- Ctrl 连按 5 次打开「使用说明」页（内容来自 `Docs\使用说明.md`，纯使用说明），Esc 或再连按 5 次关闭。
- 解析在后台线程执行，勾选变化时用版本号防止旧任务覆盖新结果；单文件解析失败不影响其它文件。

## 兼容的 CSV 格式

首行是表头，列名形如 `名称(单位)`。当前 TestingSoftware 的表头（17 列，新增 MCU 温度与母线电压）：

```
时间,时间戳(ms),蓝牙地址,SN,事件,详情,帧号,母线电流(A),转速(RPM),电机温度(℃),故障码,历史故障码,Iq(A),Id(A),相电流(A),MCU温度(℃),母线电压(V)
```

旧版 15 列（到 `相电流(A)` 为止）仍然兼容，缺少的列只是不画。

- `时间 / 时间戳(ms) / 蓝牙地址 / SN / 事件 / 详情 / 帧号` 视为元数据，不绘图；时间戳取 `时间戳(ms)` 列（缺失时用第 2 列）。
- `事件` 列非空的行（开始测试 / 测试成功 / 测试失败 / 测试手动停止）整行跳过，只画数据帧。
- 无法解析为数字的单元格跳过；`0x0004` 这类十六进制值按数值解析，所以故障码也会出图。
- 少于 2 个有效点的列直接丢弃。

## 目录结构

```
CsvSignalViewer.csproj       net8.0-windows / WPF / 无第三方依赖
App.xaml(.cs)                配色、按钮样式、BoolToVis
Mvvm/                        ObservableObject、RelayCommand
Models/ChartModels.cs        ChartSeries（名称/颜色/横纵坐标数组）
Services/CsvLogReader.cs     CSV 解析（引号转义、单位拆分、事件行过滤）
Services/CsvFolderLocator.cs 动态定位 TestingSoftware 的 CSV 目录（环境变量目录 + 注册表安装位置 + 浅层搜索，按“有 CSV 且最新”择优）
Services/MarkdownView.cs     极简 Markdown → FlowDocument（说明页渲染）
Services/CtrlHotkey.cs       Ctrl 连按 5 次计数
ViewModels/                  MainViewModel（扫描/分组/配色）、CsvFileViewModel、ChartGroupViewModel
Controls/SeriesChart.cs      自绘曲线控件（网格、图例、量程、拖动平移、逐点绘制不抽稀）
Views/HelpWindow.xaml(.cs)   使用说明页
Docs/使用说明.md              说明页正文（打包进程序，同时随程序输出）
installer/                   → 已替换为 CsvSignalViewerSetup（WiX SDK 工程）
CsvSignalViewer.sln          解决方案：主项目 + 安装包项目
CsvSignalViewerSetup/        WiX 安装包工程（.wixproj / Product.wxs / License / Resources）
MainWindow.xaml(.cs)         界面、文件夹选择、Ctrl×5 快捷键
SampleData/                  13 份模拟 CSV（12 份 17 列新格式含 4 份失败样例 + 1 份旧版 15 列兼容样例）
tools/generate_samples.py    重新生成示例数据
```

## 安装包（MSI）

`CsvSignalViewerSetup` 是 WiX v5 的 SDK 工程（`WixToolset.Sdk/5.0.2`），已加入 `CsvSignalViewer.sln`，在 Visual Studio 里直接编译即可出 MSI，不依赖任何 ps1 脚本：

1. 打开 `CsvSignalViewer.sln`；
2. 解决方案平台选 **x64**、配置选 **Release**；
3. 生成解决方案（或右键 `CsvSignalViewerSetup` → 生成）。

产物：`CsvSignalViewerSetup\bin\x64\Release\CsvSignalViewerSetup.msi`

工程要点：

- 安装包版本改 `CsvSignalViewerSetup.wixproj` 里的 `<InstallerVersion>`，通过 `$(var.Version)` 注入 `Product.wxs`。
- 主项目输出用 `HarvestDirectory` 自动收集（含 `Docs`、`SampleData` 子目录），构建前会先以独立进程编译主项目并校验 exe。
- 与 TestingSoftware 等产品隔离：独立 UpgradeCode / ProductCode、安装到 `%ProgramFiles%\CsvSignalViewer`、开始菜单组与快捷方式均为「信号绘图」。
- 安装界面用 `WixUI_Minimal`（欢迎 → 许可协议 → 进度 → 完成），许可协议在 `License\License.zh-cn.rtf`。
- 命令行等价构建：`dotnet build CsvSignalViewerSetup\CsvSignalViewerSetup.wixproj -c Release -p:Platform=x64`。

## 示例数据

12 个文件对应 12 个 SN（`MSM0005-0001` 到 `MSM0005-0012`），表头为当前 17 列格式，每份 520–800 帧、15–20ms 间隔，含“开始测试”与“测试成功/失败”事件行；其中 4 份是失败样例（温度冲高、母线电流过冲、转速跌落）。另外 1 份 `MSM0005-0099` 是旧版 15 列样例，用于验证向后兼容。重新生成：

```powershell
python tools/generate_samples.py
```

## 说明

- 曲线用 `StreamGeometry` 折线绘制，按原始采样点逐点连线（不抽稀），单文件查看时波形细节完整。
- 没有引入任何 NuGet 包，离线/内网环境还原无风险。
