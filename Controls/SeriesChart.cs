using CsvSignalViewer.Models;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace CsvSignalViewer.Controls
{
    /// <summary>
    /// 轻量曲线图控件：多序列折线、自动量程、秒级时间轴、单位图例、
    /// 事件标注（测试失败 / 故障触发）、鼠标悬停读数，以及滚轮缩放 + 拖动平移。
    /// 无第三方依赖，直接 OnRender 绘制。
    /// </summary>
    public class SeriesChart : FrameworkElement
    {
        private const double MarginLeft = 58;
        private const double MarginRight = 16;
        private const double MarginTop = 52;
        private const double MarginBottom = 26;

        public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(
            nameof(Series), typeof(IEnumerable<ChartSeries>), typeof(SeriesChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnDataChanged));

        public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(
            nameof(Unit), typeof(string), typeof(SeriesChart),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty MarkersProperty = DependencyProperty.Register(
            nameof(Markers), typeof(IEnumerable<ChartMarker>), typeof(SeriesChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnDataChanged));

        public static readonly DependencyProperty BandsProperty = DependencyProperty.Register(
            nameof(Bands), typeof(IEnumerable<ChartBand>), typeof(SeriesChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnDataChanged));

        public static readonly DependencyProperty StateSegmentsProperty = DependencyProperty.Register(
            nameof(StateSegments), typeof(IEnumerable<ChartStateSegment>), typeof(SeriesChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnDataChanged));

        /// <summary>底部状态轨道的高度（px）。</summary>
        private const double StateTrackHeight = 15;

        // 数据全量范围（缩放/平移的边界）
        private double _autoMin;
        private double _autoMax;
        private double _autoMaxTime;

        // 当前视口
        private double _viewX0;
        private double _viewXSpan;
        private double _viewYMin;
        private double _viewYMax;
        private bool _viewValid;

        // 鼠标交互
        private Rect _plot;
        private bool _hasPlot;
        private Point? _cursor;
        private bool _dragging;
        private Point _dragStart;
        private double _dragX0;
        private double _dragYMin;
        private double _dragYSpan;

        private readonly List<ChartSeries> _hitSeries = new List<ChartSeries>();

        public IEnumerable<ChartSeries>? Series
        {
            get => (IEnumerable<ChartSeries>?)GetValue(SeriesProperty);
            set => SetValue(SeriesProperty, value);
        }

        public string Unit
        {
            get => (string)GetValue(UnitProperty);
            set => SetValue(UnitProperty, value);
        }

        /// <summary>事件标注（测试失败、故障触发），画成贯穿绘图区的竖直虚线。</summary>
        public IEnumerable<ChartMarker>? Markers
        {
            get => (IEnumerable<ChartMarker>?)GetValue(MarkersProperty);
            set => SetValue(MarkersProperty, value);
        }

        /// <summary>任务区间色块（来自 CSV 的“任务开始 / 任务结束”事件）。</summary>
        public IEnumerable<ChartBand>? Bands
        {
            get => (IEnumerable<ChartBand>?)GetValue(BandsProperty);
            set => SetValue(BandsProperty, value);
        }

        /// <summary>电机状态区间（来自 CSV 的“电机状态”文本列），画成底部状态轨道。</summary>
        public IEnumerable<ChartStateSegment>? StateSegments
        {
            get => (IEnumerable<ChartStateSegment>?)GetValue(StateSegmentsProperty);
            set => SetValue(StateSegmentsProperty, value);
        }

        private static void OnDataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            // 换了数据就回到全量视图
            SeriesChart chart = (SeriesChart)d;
            chart._viewValid = false;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth;
            double height = ActualHeight;
            if (width < 120 || height < 90) return;

            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            dc.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)),
                new Pen(new SolidColorBrush(Color.FromRgb(0xE3, 0xE8, 0xEF)), 1),
                new Rect(0.5, 0.5, width - 1, height - 1),
                6,
                6);

            List<ChartSeries> list = Series?.ToList() ?? new List<ChartSeries>();
            List<ChartMarker> markers = Markers?.ToList() ?? new List<ChartMarker>();
            List<ChartBand> bands = Bands?.ToList() ?? new List<ChartBand>();
            List<ChartStateSegment> states = StateSegments?.ToList() ?? new List<ChartStateSegment>();

            if (list.Count == 0)
            {
                _hasPlot = false;
                _hitSeries.Clear();
                _cursor = null;
                FormattedText empty = MakeText("没有可绘制的数据", 12, new SolidColorBrush(Color.FromRgb(0x98, 0xA5, 0xB6)), dpi);
                dc.DrawText(empty, new Point((width - empty.Width) / 2, height / 2));
                return;
            }

            Rect plot = new Rect(
                MarginLeft,
                MarginTop,
                Math.Max(10, width - MarginLeft - MarginRight),
                Math.Max(10, height - MarginTop - MarginBottom));

            // 1) 全量范围
            double min = double.MaxValue;
            double max = double.MinValue;
            double maxTime = 0;

            foreach (ChartSeries series in list)
            {
                foreach (double y in series.Y)
                {
                    if (double.IsNaN(y) || double.IsInfinity(y)) continue;
                    if (y < min) min = y;
                    if (y > max) max = y;
                }

                if (series.X.Length > 0 && series.X[^1] > maxTime) maxTime = series.X[^1];
            }

            foreach (ChartMarker marker in markers)
            {
                if (marker.Time > maxTime) maxTime = marker.Time;
            }

            foreach (ChartBand band in bands)
            {
                if (band.End > maxTime) maxTime = band.End;
            }

            foreach (ChartStateSegment state in states)
            {
                if (state.End > maxTime) maxTime = state.End;
            }

            if (min == double.MaxValue)
            {
                min = 0;
                max = 1;
            }

            if (max - min < 1e-9)
            {
                double pad = Math.Abs(max) * 0.1 + 1;
                min -= pad;
                max += pad;
            }
            else
            {
                double pad = (max - min) * 0.06;
                min -= pad;
                max += pad;
            }

            if (maxTime < 1e-6) maxTime = 1;

            _autoMin = min;
            _autoMax = max;
            _autoMaxTime = maxTime;

            // 2) 视口初始化 / 边界修正
            if (!_viewValid)
            {
                _viewX0 = 0;
                _viewXSpan = _autoMaxTime;
                _viewYMin = _autoMin;
                _viewYMax = _autoMax;
                _viewValid = true;
            }

            ClampView();

            double x0 = _viewX0;
            double xSpan = _viewXSpan;
            double yMin = _viewYMin;
            double yMax = _viewYMax;

            DrawGrid(dc, plot, x0, xSpan, yMin, yMax, dpi);
            // 先算提示文字宽度，图例首行必须让开它，否则曲线多时文字会叠在一起
            double hintWidth = DrawHint(dc, width, dpi);
            DrawLegend(dc, list, width, dpi, hintWidth);

            // 曲线和事件线都裁剪在绘图区内：平移/复位时超出量程的部分不会画到刻度带或卡片外面
            dc.PushClip(new RectangleGeometry(plot));

            // 任务区间色块画在曲线下面：一眼能看出每个 Job 覆盖哪段时间
            DrawBands(dc, plot, bands, x0, xSpan);

            foreach (ChartSeries series in list)
            {
                DrawSeries(dc, plot, series, x0, xSpan, yMin, yMax);
            }

            // 任务标签画在曲线上方，避免被密集曲线盖住；有状态轨道时整体上移，不压在轨道上
            double bandLabelInset = states.Count > 0 ? StateTrackHeight + 2 : 0;
            DrawBandLabels(dc, plot, bands, x0, xSpan, dpi, bandLabelInset);

            // 电机状态轨道贴绘图区底边：按时间分段上色并写状态名，横向缩放后仍能对到具体时段
            DrawStateTrack(dc, plot, states, x0, xSpan, dpi);

            DrawMarkers(dc, plot, markers, x0, xSpan, dpi);

            dc.Pop();

            // 3) 供鼠标命中和读数使用
            _plot = plot;
            _hitSeries.Clear();
            _hitSeries.AddRange(list);
            _hasPlot = true;

            if (_cursor is Point cursor && !_dragging)
            {
                DrawCrosshair(dc, plot, list, bands, states, x0, xSpan, yMin, yMax, cursor, width, height, dpi);
            }
        }

        /// <summary>把视口夹在数据范围内，避免缩放到空白区或翻出数据之外。</summary>
        private void ClampView()
        {
            double minXSpan = Math.Max(_autoMaxTime / 2000.0, 0.001);
            double maxXSpan = _autoMaxTime;

            _viewXSpan = Math.Clamp(_viewXSpan, minXSpan, maxXSpan);

            double maxX0 = Math.Max(0, _autoMaxTime - _viewXSpan);
            // 向右可多拖一点露出留白，向左不早于 0 s，拖动才有可见反馈（双击复位回到标准视图）
            double xSlack = _viewXSpan * 0.25;
            _viewX0 = Math.Clamp(_viewX0, 0, maxX0 + xSlack);

            double autoSpan = _autoMax - _autoMin;
            double minYSpan = Math.Max(autoSpan / 2000.0, 1e-6);

            _viewYMax = Math.Clamp(_viewYMax, _autoMin + minYSpan, _autoMax);
            _viewYMin = Math.Clamp(_viewYMin, _autoMin, _viewYMax - minYSpan);

            double ySpan = _viewYMax - _viewYMin;
            double ySlack = ySpan * 0.25;
            double yLo = _autoMin - ySlack;
            double yHi = _autoMax + ySlack - ySpan;
            if (yHi < yLo)
            {
                yHi = yLo;
            }

            _viewYMin = Math.Clamp(_viewYMin, yLo, yHi);
            _viewYMax = _viewYMin + ySpan;
        }

        // ── 鼠标：左键拖动平移 / 双击复位 ───────────────────────────────

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (!_hasPlot) return;

            Point p = e.GetPosition(this);
            if (p.X < _plot.Left || p.X > _plot.Right || p.Y < _plot.Top || p.Y > _plot.Bottom) return;

            if (e.ClickCount >= 2)
            {
                _viewValid = false; // 双击复位
                _cursor = p;
                e.Handled = true;
                InvalidateVisual();
                return;
            }

            _dragging = true;
            _dragStart = p;
            _dragX0 = _viewX0;
            _dragYMin = _viewYMin;
            _dragYSpan = _viewYMax - _viewYMin;
            _cursor = null;
            CaptureMouse();
            Cursor = Cursors.Hand;
            e.Handled = true;
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_hasPlot) return;

            Point p = e.GetPosition(this);

            if (_dragging)
            {
                double dx = (p.X - _dragStart.X) / _plot.Width * _viewXSpan;
                double dy = (p.Y - _dragStart.Y) / _plot.Height * (_viewYMax - _viewYMin);

                _viewX0 = _dragX0 - dx;
                _viewYMin = _dragYMin + dy;
                _viewYMax = _viewYMin + _dragYSpan;
                ClampView();
                InvalidateVisual();
                return;
            }

            bool inside = p.X >= _plot.Left && p.X <= _plot.Right
                          && p.Y >= _plot.Top && p.Y <= _plot.Bottom;

            if (!inside)
            {
                ClearCursor();
                return;
            }

            _cursor = p;
            Cursor = Cursors.Cross;
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!_dragging) return;

            _dragging = false;
            ReleaseMouseCapture();
            Cursor = Cursors.Arrow;
            e.Handled = true;
            InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (_dragging) return;
            ClearCursor();
        }

        private void ClearCursor()
        {
            if (_cursor == null) return;
            _cursor = null;
            Cursor = Cursors.Arrow;
            InvalidateVisual();
        }

        private enum HoverZone
        {
            None,
            Plot,
            XAxis,
            YAxis
        }

        // ── 绘制 ────────────────────────────────────────────────────────

        private static void DrawGrid(
            DrawingContext dc,
            Rect plot,
            double x0,
            double xSpan,
            double yMin,
            double yMax,
            double dpi)
        {
            Pen gridPen = new Pen(new SolidColorBrush(Color.FromRgb(0xEC, 0xF0, 0xF5)), 1);
            Brush labelBrush = new SolidColorBrush(Color.FromRgb(0x76, 0x83, 0x9A));

            double ySpan = yMax - yMin;

            for (int i = 0; i <= 4; i++)
            {
                double y = plot.Bottom - plot.Height * i / 4.0;
                dc.DrawLine(gridPen, new Point(plot.Left, y), new Point(plot.Right, y));

                double value = yMin + ySpan * i / 4.0;
                FormattedText label = MakeText(FormatValue(value, ySpan), 10.5, labelBrush, dpi);
                dc.DrawText(label, new Point(plot.Left - label.Width - 6, y - label.Height / 2));
            }

            Pen axisPen = new Pen(new SolidColorBrush(Color.FromRgb(0xC8, 0xD2, 0xDF)), 1);
            dc.DrawLine(axisPen, new Point(plot.Left, plot.Top), new Point(plot.Left, plot.Bottom));
            dc.DrawLine(axisPen, new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom));

            string timeFormat = xSpan < 1 ? "0.###s" : xSpan < 10 ? "0.##s" : "0.#s";

            for (int i = 0; i <= 5; i++)
            {
                double x = plot.Left + plot.Width * i / 5.0;
                dc.DrawLine(gridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));

                FormattedText label = MakeText((x0 + xSpan * i / 5.0).ToString(timeFormat, CultureInfo.InvariantCulture), 10.5, labelBrush, dpi);
                double lx = Math.Min(x - label.Width / 2, plot.Right - label.Width);
                dc.DrawText(label, new Point(Math.Max(plot.Left, lx), plot.Bottom + 6));
            }
        }

        private static void DrawSeries(
            DrawingContext dc,
            Rect plot,
            ChartSeries series,
            double x0,
            double xSpan,
            double yMin,
            double yMax)
        {
            int count = series.X.Length;
            if (count < 2) return;

            double ySpan = yMax - yMin;
            double x1 = x0 + xSpan;

            StreamGeometry geometry = new StreamGeometry();
            using (StreamGeometryContext ctx = geometry.Open())
            {
                bool started = false;
                for (int i = 0; i < count; i++)
                {
                    double tx = series.X[i];
                    if (tx < x0 || tx > x1) continue;

                    double px = plot.Left + (tx - x0) / xSpan * plot.Width;
                    double py = plot.Bottom - (series.Y[i] - yMin) / ySpan * plot.Height;

                    if (!started)
                    {
                        ctx.BeginFigure(new Point(px, py), false, false);
                        started = true;
                    }
                    else
                    {
                        ctx.LineTo(new Point(px, py), true, false);
                    }
                }
            }

            if (geometry.IsEmpty()) return;

            geometry.Freeze();
            Pen pen = new Pen(series.Stroke, 1.6)
            {
                LineJoin = PenLineJoin.Round
            };
            dc.DrawGeometry(null, pen, geometry);
        }

        /// <summary>任务区间底色 + 起止分隔线（画在曲线下方）。</summary>
        private static void DrawBands(
            DrawingContext dc,
            Rect plot,
            List<ChartBand> bands,
            double x0,
            double xSpan)
        {
            if (bands.Count == 0 || xSpan <= 0) return;

            double x1 = x0 + xSpan;

            foreach (ChartBand band in bands)
            {
                double start = Math.Max(band.Start, x0);
                double end = Math.Min(band.End, x1);
                if (end <= start) continue;

                double px0 = plot.Left + (start - x0) / xSpan * plot.Width;
                double px1 = plot.Left + (end - x0) / xSpan * plot.Width;

                dc.DrawRectangle(band.Fill, null, new Rect(px0, plot.Top, Math.Max(1, px1 - px0), plot.Height));

                // 分界线：任务起点画实线，终点画淡线，区间相邻时不会糊成一片
                dc.DrawLine(
                    new Pen(band.Stroke, 1),
                    new Point(px0, plot.Top),
                    new Point(px0, plot.Bottom));
            }
        }

        /// <summary>每个任务区间顶部的小标签（“3 产线配置”）；区间太窄只画序号。</summary>
        private static void DrawBandLabels(
            DrawingContext dc,
            Rect plot,
            List<ChartBand> bands,
            double x0,
            double xSpan,
            double dpi,
            double bottomInset = 0)
        {
            if (bands.Count == 0 || xSpan <= 0) return;

            double x1 = x0 + xSpan;

            foreach (ChartBand band in bands)
            {
                double start = Math.Max(band.Start, x0);
                double end = Math.Min(band.End, x1);
                if (end <= start) continue;

                double px0 = plot.Left + (start - x0) / xSpan * plot.Width;
                double px1 = plot.Left + (end - x0) / xSpan * plot.Width;

                string text = band.Label;
                FormattedText label = MakeText(text, 10, band.Stroke, dpi);
                if (label.Width + 8 > px1 - px0)
                {
                    // 区间太窄：退化成“序号”或“·”，避免文字糊成一条
                    int closeBracket = text.IndexOf(']');
                    string compact = closeBracket > 0 ? text.Substring(0, closeBracket + 1) : "·";
                    label = MakeText(compact, 10, band.Stroke, dpi);
                    if (label.Width + 6 > px1 - px0) continue;
                }

                double boxWidth = label.Width + 8;
                double boxX = px0 + Math.Max(0, (px1 - px0 - boxWidth) / 2);
                Rect box = new Rect(boxX, plot.Bottom - bottomInset - label.Height - 5, boxWidth, label.Height + 2);

                dc.DrawRoundedRectangle(
                    new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF)),
                    null,
                    box,
                    2,
                    2);
                dc.DrawText(label, new Point(box.X + 4, box.Y + 1));
            }
        }

        /// <summary>
        /// 底部电机状态轨道：按时间把每段状态画成带色条块，块内写状态名（太窄只显示色块）。
        /// 缩放/平移跟随 X 视口，因此任意时段都能对上具体状态。
        /// </summary>
        private static void DrawStateTrack(
            DrawingContext dc,
            Rect plot,
            List<ChartStateSegment> states,
            double x0,
            double xSpan,
            double dpi)
        {
            if (states.Count == 0 || xSpan <= 0) return;

            double x1 = x0 + xSpan;
            double top = plot.Bottom - StateTrackHeight;

            // 轨道底衬：让状态块在白底/曲线密处都看得清
            dc.DrawRectangle(
                new SolidColorBrush(Color.FromArgb(0xF0, 0xF7, 0xF9, 0xFC)),
                null,
                new Rect(plot.Left, top, plot.Width, StateTrackHeight));

            dc.DrawLine(
                new Pen(new SolidColorBrush(Color.FromRgb(0xD7, 0xDF, 0xEA)), 1),
                new Point(plot.Left, top),
                new Point(plot.Right, top));

            foreach (ChartStateSegment state in states)
            {
                double start = Math.Max(state.Start, x0);
                double end = Math.Min(state.End, x1);
                if (end <= start) continue;

                double px0 = plot.Left + (start - x0) / xSpan * plot.Width;
                double px1 = plot.Left + (end - x0) / xSpan * plot.Width;
                double boxWidth = Math.Max(1, px1 - px0);

                dc.DrawRectangle(state.Fill, null, new Rect(px0, top, boxWidth, StateTrackHeight));

                // 段之间的分界：细竖线，便于看出状态切换点
                dc.DrawLine(
                    new Pen(state.Stroke, 1),
                    new Point(px0, top),
                    new Point(px0, top + StateTrackHeight));

                FormattedText label = MakeText(state.State, 9, state.Stroke, dpi);
                if (label.Width + 8 <= boxWidth)
                {
                    dc.DrawText(label, new Point(px0 + (boxWidth - label.Width) / 2, top + (StateTrackHeight - label.Height) / 2));
                }
            }
        }

        /// <summary>事件竖直虚线 + 顶部标签（测试失败 / 故障触发）。</summary>
        private static void DrawMarkers(
            DrawingContext dc,
            Rect plot,
            List<ChartMarker> markers,
            double x0,
            double xSpan,
            double dpi)
        {
            if (markers.Count == 0) return;

            List<Rect> placed = new List<Rect>(markers.Count);
            double x1 = x0 + xSpan;

            foreach (ChartMarker marker in markers.OrderBy(m => m.Time))
            {
                if (marker.Time < x0 || marker.Time > x1) continue;

                double x = plot.Left + (marker.Time - x0) / xSpan * plot.Width;

                Pen linePen = new Pen(marker.Stroke, 1.3)
                {
                    DashStyle = DashStyles.Dash
                };
                dc.DrawLine(linePen, new Point(x, plot.Top), new Point(x, plot.Bottom));

                FormattedText text = MakeText($"{marker.Label} · {marker.Time:0.##}s", 10.5, marker.Stroke, dpi);
                double boxWidth = text.Width + 10;
                double boxHeight = text.Height + 6;

                double boxX = x + 5;
                if (boxX + boxWidth > plot.Right - 2)
                {
                    boxX = x - boxWidth - 5;
                }

                boxX = Math.Max(plot.Left + 2, boxX);

                Rect box = new Rect(boxX, plot.Top + 3, boxWidth, boxHeight);
                int guard = 0;
                while (guard++ < 8 && placed.Any(p => p.IntersectsWith(box)))
                {
                    box = new Rect(box.X, box.Y + boxHeight + 2, boxWidth, boxHeight);
                    if (box.Bottom > plot.Bottom - 2)
                    {
                        box = new Rect(box.X, plot.Top + 3, boxWidth, boxHeight);
                    }
                }

                placed.Add(box);

                dc.DrawRoundedRectangle(
                    new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
                    new Pen(marker.Stroke, 1),
                    box,
                    3,
                    3);
                dc.DrawText(text, new Point(box.X + 5, box.Y + 2));
            }
        }

        /// <summary>画出右上角的操作提示，返回它的宽度（供图例避让）。</summary>
        private double DrawHint(DrawingContext dc, double width, double dpi)
        {
            FormattedText hint = MakeText("按住左键拖动平移 · 双击复位", 10, new SolidColorBrush(Color.FromRgb(0xA6, 0xB1, 0xC2)), dpi);
            dc.DrawText(hint, new Point(Math.Max(12, width - hint.Width - 12), 5));
            return hint.Width;
        }

        /// <summary>十字线 + 各曲线取样点 + 数值浮层。</summary>
        private void DrawCrosshair(
            DrawingContext dc,
            Rect plot,
            List<ChartSeries> list,
            List<ChartBand> bands,
            List<ChartStateSegment> states,
            double x0,
            double xSpan,
            double yMin,
            double yMax,
            Point cursor,
            double width,
            double height,
            double dpi)
        {
            double ySpan = yMax - yMin;
            double t = x0 + (cursor.X - plot.Left) / plot.Width * xSpan;

            Pen crossPen = new Pen(new SolidColorBrush(Color.FromRgb(0x9A, 0xA8, 0xBC)), 1)
            {
                DashStyle = DashStyles.Dash
            };
            dc.DrawLine(crossPen, new Point(cursor.X, plot.Top), new Point(cursor.X, plot.Bottom));

            List<(ChartSeries Series, double Value)> samples = new List<(ChartSeries, double)>(list.Count);

            foreach (ChartSeries series in list)
            {
                int index = FindNearestIndex(series.X, t);
                if (index < 0) continue;

                double value = series.Y[index];
                double px = plot.Left + (series.X[index] - x0) / xSpan * plot.Width;
                double py = plot.Bottom - (value - yMin) / ySpan * plot.Height;

                if (px >= plot.Left - 1 && px <= plot.Right + 1 && py >= plot.Top - 1 && py <= plot.Bottom + 1)
                {
                    dc.DrawEllipse(series.Stroke, new Pen(new SolidColorBrush(Colors.White), 1.2), new Point(px, py), 3.2, 3.2);
                }

                samples.Add((series, value));
            }

            if (samples.Count == 0) return;

            Brush labelBrush = new SolidColorBrush(Color.FromRgb(0x1B, 0x25, 0x33));
            Brush valueBrush = new SolidColorBrush(Color.FromRgb(0x2F, 0x6F, 0xD0));

            FormattedText header = MakeText($"t = {t:0.###} s", 11, new SolidColorBrush(Color.FromRgb(0x5A, 0x66, 0x77)), dpi);

            // 鼠标落在哪个任务区间里：一并显示，便于对照曲线看是哪个 Job 的时段
            ChartBand? hoverBand = null;
            foreach (ChartBand band in bands)
            {
                if (t >= band.Start && t <= band.End)
                {
                    hoverBand = band;
                    break;
                }
            }

            FormattedText? bandText = hoverBand != null
                ? MakeText(hoverBand.Detail, 10.5, hoverBand.Stroke, dpi)
                : null;

            // 当前时刻落在哪个电机状态段：显示状态名与持续时长，回看时段时不用再去数色块
            ChartStateSegment? hoverState = null;
            foreach (ChartStateSegment state in states)
            {
                if (t >= state.Start && t <= state.End)
                {
                    hoverState = state;
                    break;
                }
            }

            FormattedText? stateText = hoverState != null
                ? MakeText($"电机状态 {hoverState.State} · {hoverState.Duration:0.0}s", 10.5, hoverState.Stroke, dpi)
                : null;

            List<(FormattedText Name, FormattedText Value, Brush Color)> rows =
                new List<(FormattedText, FormattedText, Brush)>();

            foreach (var sample in samples)
            {
                string shortName = sample.Series.Name;
                int sep = shortName.LastIndexOf(" · ", StringComparison.Ordinal);
                if (sep >= 0) shortName = shortName.Substring(sep + 3);

                FormattedText name = MakeText(shortName, 11, labelBrush, dpi);
                FormattedText val = MakeText(FormatValue(sample.Value, ySpan), 11.5, valueBrush, dpi);
                rows.Add((name, val, sample.Series.Stroke));
            }

            double contentWidth = header.Width;
            if (bandText != null)
            {
                contentWidth = Math.Max(contentWidth, bandText.Width);
            }

            if (stateText != null)
            {
                contentWidth = Math.Max(contentWidth, stateText.Width);
            }

            foreach (var row in rows)
            {
                contentWidth = Math.Max(contentWidth, 10 + row.Name.Width + 18 + row.Value.Width);
            }

            const double pad = 9;
            const double headerHeight = 17;
            const double bandHeight = 15;
            const double rowHeight = 17;
            double infoHeight = (bandText != null ? bandHeight : 0) + (stateText != null ? bandHeight : 0);
            double boxWidth = Math.Min(contentWidth + pad * 2, width - 12);
            double boxHeight = headerHeight + infoHeight + rows.Count * rowHeight + pad;

            double bx = cursor.X + 14;
            double by = cursor.Y + 14;
            if (bx + boxWidth > width - 6) bx = cursor.X - boxWidth - 14;
            if (by + boxHeight > height - 6) by = cursor.Y - boxHeight - 14;
            bx = Math.Max(6, bx);
            by = Math.Max(6, by);

            Rect box = new Rect(bx, by, boxWidth, boxHeight);
            dc.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
                new Pen(new SolidColorBrush(Color.FromRgb(0xC8, 0xD2, 0xDF)), 1),
                box,
                5,
                5);

            dc.DrawText(header, new Point(bx + pad, by + 5));

            double infoY = by + 5 + headerHeight - 3;
            if (bandText != null)
            {
                dc.DrawText(bandText, new Point(bx + pad, infoY));
                infoY += bandHeight;
            }

            if (stateText != null)
            {
                dc.DrawText(stateText, new Point(bx + pad, infoY));
            }

            dc.DrawLine(
                new Pen(new SolidColorBrush(Color.FromRgb(0xE2, 0xE7, 0xEF)), 1),
                new Point(bx + pad, by + headerHeight + infoHeight),
                new Point(bx + boxWidth - pad, by + headerHeight + infoHeight));

            double y = by + headerHeight + infoHeight + 2;
            foreach (var row in rows)
            {
                dc.DrawRectangle(row.Color, null, new Rect(bx + pad, y + 5, 7, 7));
                dc.DrawText(row.Name, new Point(bx + pad + 11, y));

                double vx = bx + boxWidth - pad - row.Value.Width;
                dc.DrawText(row.Value, new Point(vx, y));
                y += rowHeight;
            }
        }

        private static void DrawLegend(DrawingContext dc, List<ChartSeries> list, double width, double dpi, double hintWidth = 0)
        {
            double x = 12;
            double y = 4;
            const double rowHeight = 15;
            int shown = 0;
            bool firstRow = true;

            foreach (ChartSeries series in list)
            {
                FormattedText text = MakeText(series.Name, 10.5, new SolidColorBrush(Color.FromRgb(0x5A, 0x66, 0x77)), dpi);
                double itemWidth = 18 + text.Width;

                // 首行右侧有操作提示，可用宽度要减去它；换行后提示已在下方向上让开，可用整行
                double rowLimit = firstRow
                    ? Math.Max(180, width - 10 - hintWidth - 16)
                    : width - 10;

                if (x + itemWidth > rowLimit)
                {
                    x = 12;
                    y += rowHeight;
                    firstRow = false;
                    if (y > 44)
                    {
                        break;
                    }
                }

                dc.DrawRectangle(series.Stroke, null, new Rect(x, y + text.Height / 2 - 1.5, 14, 3));
                dc.DrawText(text, new Point(x + 18, y));
                x += itemWidth + 12;
                shown++;
            }

            if (shown < list.Count)
            {
                FormattedText more = MakeText($"+{list.Count - shown} 条", 10.5, new SolidColorBrush(Color.FromRgb(0x98, 0xA5, 0xB6)), dpi);
                dc.DrawText(more, new Point(x, y));
            }
        }

        private static string FormatValue(double value, double span)
        {
            if (span >= 100) return value.ToString("F0", CultureInfo.InvariantCulture);
            if (span >= 10) return value.ToString("F1", CultureInfo.InvariantCulture);
            if (span >= 1) return value.ToString("F2", CultureInfo.InvariantCulture);
            if (span >= 0.1) return value.ToString("F3", CultureInfo.InvariantCulture);
            return value.ToString("F4", CultureInfo.InvariantCulture);
        }

        private static FormattedText MakeText(string text, double size, Brush brush, double dpi)
        {
            return new FormattedText(
                text,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface("Segoe UI"),
                size,
                brush,
                dpi);
        }

        /// <summary>在升序 x 数组里找与目标最接近的下标。</summary>
        private static int FindNearestIndex(double[] xs, double target)
        {
            int count = xs.Length;
            if (count == 0) return -1;
            if (count == 1) return 0;

            int lo = 0;
            int hi = count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (xs[mid] < target) lo = mid + 1;
                else hi = mid;
            }

            if (lo > 0 && Math.Abs(xs[lo - 1] - target) <= Math.Abs(xs[lo] - target)) return lo - 1;
            return lo;
        }
    }
}
