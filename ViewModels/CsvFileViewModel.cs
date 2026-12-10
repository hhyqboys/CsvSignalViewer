using CsvSignalViewer.Mvvm;
using CsvSignalViewer.Services;
using System.IO;

namespace CsvSignalViewer.ViewModels
{
    /// <summary>左侧文件列表中的一项。</summary>
    public sealed class CsvFileViewModel : ObservableObject
    {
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
        }

        public string FilePath { get; }

        public string FileName { get; }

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
    }
}
