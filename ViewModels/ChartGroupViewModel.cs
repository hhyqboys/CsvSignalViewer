using CsvSignalViewer.Models;
using System.Collections.ObjectModel;

namespace CsvSignalViewer.ViewModels
{
    /// <summary>右侧一张图（对应一个单位）。</summary>
    public sealed class ChartGroupViewModel
    {
        public ChartGroupViewModel(
            string unit,
            ObservableCollection<ChartSeries> series,
            IReadOnlyList<ChartMarker> markers,
            IReadOnlyList<ChartBand> bands,
            IReadOnlyList<ChartStateSegment> states,
            string summary)
        {
            Unit = unit;
            Series = series;
            Markers = markers;
            Bands = bands;
            States = states;
            Summary = summary;
        }

        /// <summary>单位，同时作为图表标题。</summary>
        public string Unit { get; }

        /// <summary>标题下方的说明（几条曲线、来自几个文件）。</summary>
        public string Summary { get; }

        public ObservableCollection<ChartSeries> Series { get; }

        /// <summary>该文件的事件标注（测试失败、故障触发）。</summary>
        public IReadOnlyList<ChartMarker> Markers { get; }

        /// <summary>任务区间色块（任务开始 / 任务结束配对）。</summary>
        public IReadOnlyList<ChartBand> Bands { get; }

        /// <summary>电机状态区间（“电机状态”文本列按变化切段），画成底部状态轨道。</summary>
        public IReadOnlyList<ChartStateSegment> States { get; }
    }
}
