using CsvSignalViewer.Models;
using CsvSignalViewer.Mvvm;
using CsvSignalViewer.Services;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;

namespace CsvSignalViewer.ViewModels
{
    /// <summary>主视图模型：左侧文件列表 + 右侧按单位分组的图表。</summary>
    public sealed class MainViewModel : ObservableObject
    {
        /// <summary>曲线配色（按线序循环）。</summary>
        /// <summary>无单位分组的统一名称：空单位与单位本身写成 N/A 的列都归入此组。</summary>
        private const string NoUnit = "N/A";

        private static readonly string[] Palette =
        {
            "#2F6FD0", "#E8590C", "#178FA0", "#8E44AD", "#DFA300", "#2E9E5B",
            "#C0392B", "#4C6FA8", "#B36A00", "#0E7C86", "#7D3C98", "#5D6D7E"
        };

        private readonly IFolderPicker _folderPicker;
        private string _logFolder = string.Empty;
        private string _statusText = "等待加载";
        private bool _isBusy;
        private bool _suppressRebuild;
        private int _rebuildVersion;

        public MainViewModel(IFolderPicker folderPicker)
        {
            _folderPicker = folderPicker;

            BrowseCommand = new RelayCommand(_ => Browse());
            RefreshCommand = new RelayCommand(_ => RefreshAsync());
            ClearAllCommand = new RelayCommand(_ => SetAllSelected(false));

            LogFolder = ResolveDefaultFolder();
            _ = RefreshAsync();
        }

        public ObservableCollection<CsvFileViewModel> Files { get; } = new ObservableCollection<CsvFileViewModel>();

        public ObservableCollection<ChartGroupViewModel> Charts { get; } = new ObservableCollection<ChartGroupViewModel>();

        public RelayCommand BrowseCommand { get; }

        public RelayCommand RefreshCommand { get; }

        public RelayCommand ClearAllCommand { get; }

        /// <summary>CSV 所在目录。</summary>
        public string LogFolder
        {
            get => _logFolder;
            private set => SetProperty(ref _logFolder, value);
        }

        public string StatusText
        {
            get => _statusText;
            private set => SetProperty(ref _statusText, value);
        }

        public bool IsBusy
        {
            get => _isBusy;
            private set => SetProperty(ref _isBusy, value);
        }

        public string FileCountText => $"{Files.Count} 个文件";

        /// <summary>
        /// 默认目录：优先本机 TestingSoftware 实际落盘的 CSV 目录（动态定位，不写死路径），
        /// 找不到时退回程序旁的 SampleData，最后“文档”。
        /// </summary>
        private static string ResolveDefaultFolder()
        {
            string? testingFolder = CsvFolderLocator.FindTestingSoftwareFolder();
            if (!string.IsNullOrEmpty(testingFolder)) return testingFolder;

            string exeDir = AppContext.BaseDirectory;
            string sample = Path.Combine(exeDir, "SampleData");
            if (Directory.Exists(sample)) return sample;

            string projectSample = Path.GetFullPath(Path.Combine(exeDir, "..", "..", "..", "SampleData"));
            if (Directory.Exists(projectSample)) return projectSample;

            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        private void Browse()
        {
            string? folder = _folderPicker.PickFolder(LogFolder);
            if (string.IsNullOrEmpty(folder)) return;

            LogFolder = folder;
            _ = RefreshAsync();
        }

        /// <summary>扫描目录下的 CSV 并重建列表（单选，默认勾选第一个文件）。</summary>
        public async Task RefreshAsync()
        {
            if (IsBusy) return;
            IsBusy = true;

            try
            {
                Files.Clear();
                Charts.Clear();

                string folder = LogFolder;
                StatusText = $"扫描：{folder}";

                List<string> paths = await Task.Run(() =>
                {
                    if (!Directory.Exists(folder)) return new List<string>();
                    return Directory.EnumerateFiles(folder, "*.csv").ToList();
                }).ConfigureAwait(true);

                // 按采集时间倒序：最新的测试记录排在最前；时间相同再按文件名排序。
                List<CsvFileViewModel> items = paths
                    .Select(path => new CsvFileViewModel(path, OnFileSelectionChanged))
                    .OrderByDescending(item => item.Time)
                    .ThenBy(item => item.FileName, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                _suppressRebuild = true;
                foreach (CsvFileViewModel item in items)
                {
                    Files.Add(item);
                }

                if (Files.Count > 0)
                {
                    Files[0].IsSelected = true;
                }
                _suppressRebuild = false;

                OnPropertyChanged(nameof(FileCountText));

                if (Files.Count == 0)
                {
                    StatusText = "目录里没有 *.csv 文件";
                    return;
                }

                await RebuildChartsAsync().ConfigureAwait(true);
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>单选：勾选某一项时自动取消其它项的勾选；取消勾选则清空图表。</summary>
        private void OnFileSelectionChanged(CsvFileViewModel item)
        {
            if (_suppressRebuild) return;

            if (item.IsSelected)
            {
                _suppressRebuild = true;
                foreach (CsvFileViewModel file in Files)
                {
                    if (!ReferenceEquals(file, item)) file.IsSelected = false;
                }
                _suppressRebuild = false;
            }

            _ = RebuildChartsAsync();
        }

        private void SetAllSelected(bool selected)
        {
            _suppressRebuild = true;
            foreach (CsvFileViewModel file in Files)
            {
                file.IsSelected = selected;
            }
            _suppressRebuild = false;
            _ = RebuildChartsAsync();
        }

        /// <summary>解析勾选的文件，按单位分组重建右侧图表。</summary>
        public async Task RebuildChartsAsync()
        {
            if (_suppressRebuild) return;

            int version = ++_rebuildVersion;
            List<CsvFileViewModel> selected = Files.Where(f => f.IsSelected).ToList();

            if (selected.Count == 0)
            {
                Charts.Clear();
                StatusText = "未勾选文件";
                return;
            }

            IsBusy = true;
            StatusText = $"解析 {selected.Count} 个文件…";

            try
            {
                List<(CsvFileViewModel File, ParsedCsv Data)> loaded = await Task.Run(() =>
                {
                    List<(CsvFileViewModel, ParsedCsv)> list = new List<(CsvFileViewModel, ParsedCsv)>();
                    foreach (CsvFileViewModel file in selected)
                    {
                        try
                        {
                            list.Add((file, file.Load()));
                        }
                        catch (Exception)
                        {
                            // 单个文件解析失败不影响其它文件
                        }
                    }

                    return list;
                }).ConfigureAwait(true);

                if (version != _rebuildVersion) return;

                Dictionary<string, List<ChartSeries>> groups = new Dictionary<string, List<ChartSeries>>();
                List<ChartMarker> markers = new List<ChartMarker>();
                List<ChartBand> bands = new List<ChartBand>();
                List<ChartStateSegment> states = new List<ChartStateSegment>();

                foreach (var item in loaded)
                {
                    CsvFileViewModel file = item.File;
                    ParsedCsv data = item.Data;
                    string label = data.Sn.Length > 0 ? data.Sn : file.FileName;

                    // 事件标注：故障触发点（橙）+ 测试失败（红）
                    if (data.FaultTime is double faultTime)
                    {
                        markers.Add(new ChartMarker(
                            faultTime,
                            data.FaultCode.Length > 0 ? $"故障触发 {data.FaultCode}" : "故障触发",
                            MakeBrush("#D35400")));
                    }

                    if (data.FailureTime is double failureTime)
                    {
                        markers.Add(new ChartMarker(failureTime, "测试失败", MakeBrush("#C0392B")));
                    }

                    // 任务区间：把“任务开始 / 任务结束”事件成对拼成色块，让每个 Job 落在曲线的哪一段一眼可见
                    bands.AddRange(BuildTaskBands(data, loaded.Count > 1 ? label : string.Empty));

                    // 电机状态：CSV 的“电机状态”文本列按变化切段，画成图表底部的状态轨道
                    states.AddRange(BuildStateSegments(data, loaded.Count > 1 ? label : string.Empty));

                    foreach (CsvSeriesData series in data.Series)
                    {
                        string unit = NormalizeUnit(series.Unit);
                        if (!groups.TryGetValue(unit, out List<ChartSeries>? list))
                        {
                            list = new List<ChartSeries>();
                            groups[unit] = list;
                        }

                        // 配色按“组内线序”分配，保证同一张图里的曲线颜色两两不同
                        list.Add(new ChartSeries(
                            $"{label} · {series.Name}",
                            MakeBrush(Palette[list.Count % Palette.Length]),
                            series.X,
                            series.Y));
                    }
                }

                Charts.Clear();
                foreach (KeyValuePair<string, List<ChartSeries>> pair in groups
                             .OrderBy(g => UnitRank(g.Key))
                             .ThenBy(g => g.Key, StringComparer.Ordinal))
                {
                    Charts.Add(new ChartGroupViewModel(
                        pair.Key,
                        new ObservableCollection<ChartSeries>(pair.Value),
                        markers,
                        bands,
                        states,
                        $"{loaded.Count} 个文件 · {pair.Value.Count} 条曲线"
                        + (bands.Count > 0 ? $" · {bands.Count} 个任务" : string.Empty)
                        + (states.Count > 0 ? $" · {states.Count} 段电机状态" : string.Empty)));
                }

                int totalSeries = groups.Sum(g => g.Value.Count);
                StatusText = $"已选 {selected.Count} 个文件，共 {Charts.Count} 个单位分组、{totalSeries} 条曲线";
            }
            finally
            {
                if (version == _rebuildVersion)
                {
                    IsBusy = false;
                }
            }
        }

        /// <summary>
        /// 归一化单位：没有单位（空），或单位本身就写成 N/A、NA、-、— 的列，统一归入 “N/A” 一组；
        /// 同义写法（A/安、V/VDC、RPM/r/min、℃/°C）合并成同一组，避免新旧版本 CSV 被拆成多张图。
        /// </summary>
        private static string NormalizeUnit(string? unit)
        {
            string text = (unit ?? string.Empty).Trim();
            if (text.Length == 0) return NoUnit;

            switch (text.ToUpperInvariant())
            {
                case "N/A":
                case "NA":
                case "-":
                case "--":
                case "—":
                    return NoUnit;

                case "A":
                case "AMP":
                case "安":
                case "安培":
                    return "A";

                // 母线电压(V)、电压(VDC) 等写法归入同一组
                case "V":
                case "VDC":
                case "V[DC]":
                case "V(DC)":
                case "伏":
                    return "V";

                case "RPM":
                case "R/MIN":
                case "R/M":
                case "转/分":
                    return "RPM";

                case "℃":
                case "°C":
                case "C°":
                case "摄氏度":
                    return "℃";

                default:
                    return text;
            }
        }

        /// <summary>
        /// 把 CSV 的“电机状态”文本列转成可绘制的状态区间；状态按类别分色，
        /// 故障态（FAULT_NOW / FAULT_OVER）用红色，运行用绿色，其余用蓝/青/灰区分。
        /// </summary>
        private static List<ChartStateSegment> BuildStateSegments(ParsedCsv data, string fileLabel)
        {
            List<ChartStateSegment> segments = new List<ChartStateSegment>();

            foreach (CsvStateSegment state in data.MotorStates)
            {
                string name = state.State.Trim();
                if (name.Length == 0) continue;

                (string stroke, string fill) = StateColors(name);
                segments.Add(new ChartStateSegment(
                    state.Start,
                    state.End,
                    name,
                    MakeBrush(fill),
                    MakeBrush(stroke)));
            }

            return segments;
        }

        /// <summary>电机状态的描边色 / 填充色（填充为同色低透明度，避免盖住曲线）。</summary>
        private static (string Stroke, string Fill) StateColors(string state)
        {
            switch (state.ToUpperInvariant())
            {
                case "RUN":
                    return ("#2FA84F", "#3C2FA84F");
                case "FAULT_NOW":
                case "FAULT_OVER":
                    return ("#C0392B", "#3CC0392B");
                case "IDLE":
                    return ("#5A6677", "#335A6677");
                case "ICL_WAIT":
                case "WAIT_STOP":
                    return ("#7A8797", "#2E7A8797");
                case "STOP":
                    return ("#8A6D3B", "#338A6D3B");
                case "START":
                case "CHARGING":
                case "SWITCH_OVER":
                    return ("#178FA0", "#33178FA0");
                case "ALIGNMENT":
                case "CALIBRATION":
                    return ("#2F6FD0", "#332F6FD0");
                default:
                    return ("#7E57C2", "#337E57C2");
            }
        }

        /// <summary>
        /// 把 CSV 里的“任务开始 / 任务结束”事件配成任务区间色块。
        /// 事件顺序成对出现；未闭合的“任务开始”（任务失败后中断、文件刚好截断）延到文件末尾。
        /// </summary>
        private static List<ChartBand> BuildTaskBands(ParsedCsv data, string fileLabel)
        {
            List<ChartBand> bands = new List<ChartBand>();

            double lastTime = 0;
            foreach (CsvEvent ev in data.Events)
            {
                if (ev.Time > lastTime) lastTime = ev.Time;
            }

            foreach (CsvSeriesData series in data.Series)
            {
                if (series.X.Length > 0 && series.X[^1] > lastTime) lastTime = series.X[^1];
            }

            CsvEvent? open = null;
            int index = 0;

            foreach (CsvEvent ev in data.Events.OrderBy(e => e.Time))
            {
                if (string.Equals(ev.Name, "任务开始", StringComparison.Ordinal))
                {
                    if (open != null)
                    {
                        // 上一个任务没等到结束事件：按到本次开始为止计算
                        bands.Add(MakeBand(open, null, ev.Time, index++, fileLabel));
                    }

                    open = ev;
                    continue;
                }

                if (string.Equals(ev.Name, "任务结束", StringComparison.Ordinal))
                {
                    if (open == null) continue;
                    bands.Add(MakeBand(open, ev, ev.Time, index++, fileLabel));
                    open = null;
                }
            }

            if (open != null)
            {
                bands.Add(MakeBand(open, null, lastTime, index, fileLabel));
            }

            return bands;
        }

        /// <summary>由一个“任务开始”事件（和可选的“任务结束”事件）构造任务色块。</summary>
        private static ChartBand MakeBand(CsvEvent start, CsvEvent? end, double endTime, int index, string fileLabel)
        {
            string startDetail = start.Detail.Trim();
            string taskName = startDetail;
            int bracket = startDetail.IndexOf(']');
            if (startDetail.StartsWith("[", StringComparison.Ordinal) && bracket > 0)
            {
                taskName = startDetail.Substring(bracket + 1).Trim();
            }

            string result = end == null ? "未结束" : "结束";
            bool failed = false;
            if (end != null)
            {
                if (end.Detail.Contains("失败", StringComparison.Ordinal))
                {
                    result = "失败";
                    failed = true;
                }
                else if (end.Detail.Contains("手动停止", StringComparison.Ordinal))
                {
                    result = "手动停止";
                    failed = true;
                }
                else
                {
                    result = "通过";
                }
            }

            double duration = Math.Max(0, endTime - start.Time);
            string label = startDetail.Length > 0 ? startDetail : taskName;
            string detail = string.IsNullOrEmpty(fileLabel)
                ? $"{taskName} · {result} · {duration:0.0}s"
                : $"{fileLabel} · {taskName} · {result} · {duration:0.0}s";

            // 相邻任务交替用蓝/青两种淡色区分；失败任务用淡红
            string fill = failed ? "#1FC0392B" : (index % 2 == 0 ? "#142F6FD0" : "#14178FA0");
            string stroke = failed ? "#B0341B1B" : (index % 2 == 0 ? "#802F6FD0" : "#78178FA0");

            return new ChartBand(start.Time, Math.Max(start.Time, endTime), label, detail, MakeBrush(fill), MakeBrush(stroke), failed);
        }

        /// <summary>图表顺序：电流 → 电压 → 转速 → 温度 → 其它 → N/A（无单位）。</summary>
        private static int UnitRank(string unit)
        {
            switch (unit)
            {
                case "A":
                    return 0;
                case "V":
                    return 1;
                case "RPM":
                    return 2;
                case "℃":
                    return 3;
                case NoUnit:
                    return 99;
                default:
                    return 10;
            }
        }

        private static Brush MakeBrush(string hex)
        {
            object? parsed = ColorConverter.ConvertFromString(hex);
            Color color = parsed is Color c ? c : Colors.SteelBlue;
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    /// <summary>文件夹选择对话框的抽象，保持 ViewModel 不直接依赖 UI。</summary>
    public interface IFolderPicker
    {
        string? PickFolder(string initialFolder);
    }
}

