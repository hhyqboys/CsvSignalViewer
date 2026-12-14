using CsvSignalViewer.Mvvm;
using CsvSignalViewer.Services;
using System;
using System.IO;
using System.Text.RegularExpressions;

namespace CsvSignalViewer.ViewModels
{
    /// <summary>左侧文件列表中的一项。</summary>
    public sealed class CsvFileViewModel : ObservableObject
    {
        /// <summary>文件名末尾的采集时间：RT_{MAC}_{SN}_{yyyyMMdd}_{HHmmss}.csv。</summary>
        private static readonly Regex NameTimePattern = new Regex(
            @"(\d{8})_(\d{6})$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private readonly Action<CsvFileViewModel> _selectionChanged;
        private readonly string _snFromName;
        private readonly string _macFromName;
        private bool _isSelected;
        private ParsedCsv? _data;
        private string _status = "未加载";

        public CsvFileViewModel(string path, Action<CsvFileViewModel> selectionChanged)
        {
            FilePath = path;
            FileName = Path.GetFileNameWithoutExtension(path);
            _selectionChanged = selectionChanged;

            // 从文件名 RT_{MAC12}_{SN}_{时间} 直接取 MAC / SN，列表不用等待解析
            string[] parts = FileName.Split('_');
            _macFromName = parts.Length > 1 ? parts[1] : string.Empty;
            _snFromName = parts.Length > 2 ? parts[2] : string.Empty;

            Time = ResolveTime(path, FileName);
        }

        public string FilePath { get; }

        public string FileName { get; }

        /// <summary>采集时间：取文件名里的时间戳，文件名不含时间时退回文件修改时间。</summary>
        public DateTime Time { get; }

        /// <summary>列表上显示的采集时间。</summary>
        public string TimeText => Time == DateTime.MinValue
            ? "采集时间未知"
            : Time.ToString("yyyy-MM-dd HH:mm:ss");

        public string Sn => _data?.Sn ?? _snFromName;

        public string Mac => _data?.Mac ?? _macFromName;

        /// <summary>是否参与绘图。</summary>
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (!SetProperty(ref _isSelected, value)) return;
                _selectionChanged(this);
            }
        }

        /// <summary>加载状态说明（行数 / 信号列数）。</summary>
        public string Status
        {
            get => _status;
            private set => SetProperty(ref _status, value);
        }

        /// <summary>懒加载解析（首次勾选时执行）。</summary>
        public ParsedCsv Load()
        {
            if (_data != null) return _data;

            _data = CsvLogReader.Load(FilePath);
            Status = $"{_data.FrameCount} 行 · {_data.Series.Count} 列";
            OnPropertyChanged(nameof(Sn));
            OnPropertyChanged(nameof(Mac));
            return _data;
        }

        /// <summary>采集时间：优先文件名时间戳，其次文件修改时间，都取不到时返回 DateTime.MinValue。</summary>
        private static DateTime ResolveTime(string path, string fileNameWithoutExtension)
        {
            Match match = NameTimePattern.Match(fileNameWithoutExtension);
            if (match.Success
                && DateTime.TryParseExact(
                    $"{match.Groups[1].Value}_{match.Groups[2].Value}",
                    "yyyyMMdd_HHmmss",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None,
                    out DateTime parsed))
            {
                return parsed;
            }

            try
            {
                return File.GetLastWriteTime(path);
            }
            catch (Exception)
            {
                return DateTime.MinValue;
            }
        }
    }
}
