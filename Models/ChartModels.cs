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
}
