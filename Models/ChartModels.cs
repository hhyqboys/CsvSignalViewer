using System.Windows.Media;

namespace CsvSignalViewer.Models
{
    /// <summary>绘图用的单条曲线（横轴已归一化为秒）。</summary>
    public sealed class ChartSeries
    {
        public ChartSeries(string name, Brush stroke, double[] x, double[] y)
        {
            Name = name;
            Stroke = stroke;
            X = x;
            Y = y;
        }

        public string Name { get; }

        public Brush Stroke { get; }

        public double[] X { get; }

        public double[] Y { get; }
    }

    /// <summary>图表上的竖直事件标注（测试失败、故障触发等）。</summary>
    public sealed class ChartMarker
    {
        public ChartMarker(double time, string label, Brush stroke)
        {
            Time = time;
            Label = label;
            Stroke = stroke;
        }

        /// <summary>相对首帧的时间（秒）。</summary>
        public double Time { get; }

        public string Label { get; }

        public Brush Stroke { get; }
    }

    /// <summary>
    /// 图表上的任务区间色块：由 CSV 的“任务开始 / 任务结束”事件行配对得到，
    /// 用来在曲线上标出每个 Job 覆盖的时间段。
    /// </summary>
    public sealed class ChartBand
    {
        public ChartBand(double start, double end, string label, string detail, Brush fill, Brush stroke, bool failed)
        {
            Start = start;
            End = end;
            Label = label;
            Detail = detail;
            Fill = fill;
            Stroke = stroke;
            Failed = failed;
        }

        /// <summary>任务开始时间（秒，相对首帧）。</summary>
        public double Start { get; }

        /// <summary>任务结束时间（秒）；未结束时为文件末尾。</summary>
        public double End { get; }

        /// <summary>色块上的短标签，例如 “[3] 产线配置”。</summary>
        public string Label { get; }

        /// <summary>悬停时显示的完整说明，例如 “产线配置 通过 · 16.0s”。</summary>
        public string Detail { get; }

        public Brush Fill { get; }

        public Brush Stroke { get; }

        /// <summary>该任务是否失败 / 手动停止（用红色系填充）。</summary>
        public bool Failed { get; }
    }

    /// <summary>
    /// 电机状态区间：CSV 的“电机状态”文本列在一段时间内保持不变，
    /// 这里按变化点切成若干段，在图表底部画成一条状态轨道，便于按时间回看控制器状态。
    /// </summary>
    public sealed class ChartStateSegment
    {
        public ChartStateSegment(double start, double end, string state, Brush fill, Brush stroke)
        {
            Start = start;
            End = end;
            State = state;
            Fill = fill;
            Stroke = stroke;
        }

        /// <summary>该状态的起始时间（秒，相对首帧）。</summary>
        public double Start { get; }

        /// <summary>该状态的结束时间（秒）；最后一段延到文件末尾。</summary>
        public double End { get; }

        /// <summary>状态文字，例如 RUN / IDLE / FAULT_NOW。</summary>
        public string State { get; }

        /// <summary>轨道块填充色（按状态分色，故障态为红）。</summary>
        public Brush Fill { get; }

        /// <summary>文字与边框颜色。</summary>
        public Brush Stroke { get; }

        /// <summary>持续时间（秒）。</summary>
        public double Duration => Math.Max(0, End - Start);
    }
}
