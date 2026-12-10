using System.Globalization;
using System.IO;
using System.Text;

namespace CsvSignalViewer.Services
{
    /// <summary>CSV 中一条可绘制的信号列。</summary>
    public sealed class CsvSeriesData
    {
        public CsvSeriesData(string name, string unit, double[] x, double[] y)
        {
            Name = name;
            Unit = unit;
            X = x;
            Y = y;
        }

        /// <summary>列名（去掉单位括号）。</summary>
        public string Name { get; }

        /// <summary>由列名括号解析出的单位。</summary>
        public string Unit { get; }

        /// <summary>相对时间（秒，以文件首帧为 0）。</summary>
        public double[] X { get; }

        public double[] Y { get; }
    }

    /// <summary>一个 CSV 文件的解析结果。</summary>
    public sealed class ParsedCsv
    {
        public ParsedCsv(string path)
        {
            Path = path;
        }

        public string Path { get; }

        public string Mac { get; set; } = string.Empty;

        public string Sn { get; set; } = string.Empty;

        public int FrameCount { get; set; }

        public List<CsvSeriesData> Series { get; } = new List<CsvSeriesData>();

        /// <summary>文件里的事件行（开始测试 / 测试成功 / 测试失败 / 测试手动停止），时间为相对首行的秒数。</summary>
        public List<CsvEvent> Events { get; } = new List<CsvEvent>();

        /// <summary>“测试失败”事件的时间（秒）；成功或未结束时为空。</summary>
        public double? FailureTime { get; set; }

        /// <summary>故障码首次变为非 0 的时间（秒）。</summary>
        public double? FaultTime { get; set; }

        /// <summary>故障触发时的故障码文本，例如 0x0004。</summary>
        public string FaultCode { get; set; } = string.Empty;
    }

    /// <summary>CSV 里的一条事件记录。</summary>
    public sealed class CsvEvent
    {
        public CsvEvent(double time, string name, string detail)
        {
            Time = time;
            Name = name;
            Detail = detail;
        }

        public double Time { get; }

        public string Name { get; }

        public string Detail { get; }
    }

    /// <summary>
    /// 解析实时数据 CSV（兼容 TestingSoftware 的实时记录格式，也兼容任意“首行表头 + 数值列”的 CSV）。
    /// 约定：列为 <c>名称(单位)</c>，按单位分组绘图；含“事件”列时跳过事件行。
    /// </summary>
    public static class CsvLogReader
    {
        /// <summary>不参与绘图的元数据列。</summary>
        private static readonly HashSet<string> MetaColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "时间", "时间戳(ms)", "时间戳", "蓝牙地址", "SN", "事件", "详情", "帧号"
        };

        public static ParsedCsv Load(string path)
        {
            ParsedCsv result = new ParsedCsv(path);

            using StreamReader reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            string? headerLine = reader.ReadLine();
            if (headerLine == null) return result;

            string[] headers = SplitLine(headerLine);
            int timeIndex = FindTimeColumn(headers);
            int eventIndex = FindIndex(headers, "事件");
            int detailIndex = FindIndex(headers, "详情");
            int faultIndex = FindIndex(headers, "故障码");
            int historyIndex = FindIndex(headers, "历史故障码");
            int macIndex = FindIndex(headers, "蓝牙地址");
            int snIndex = FindIndex(headers, "SN");

            List<ColumnInfo> columns = new List<ColumnInfo>();
            for (int i = 0; i < headers.Length; i++)
            {
                string raw = headers[i].Trim();
                if (raw.Length == 0) continue;
                if (MetaColumns.Contains(raw)) continue;

                string unit;
                string name;
                int open = raw.LastIndexOf('(');
                int close = raw.LastIndexOf(')');
                if (open > 0 && close == raw.Length - 1 && close > open)
                {
                    name = raw.Substring(0, open).Trim();
                    unit = raw.Substring(open + 1, close - open - 1).Trim();
                }
                else
                {
                    name = raw;
                    unit = string.Empty;
                }

                columns.Add(new ColumnInfo(i, name, unit));
            }

            Dictionary<int, List<double>> xs = new Dictionary<int, List<double>>();
            Dictionary<int, List<double>> ys = new Dictionary<int, List<double>>();
            foreach (ColumnInfo column in columns)
            {
                xs[column.Index] = new List<double>(4096);
                ys[column.Index] = new List<double>(4096);
            }

            long firstStamp = 0;
            bool firstStampSet = false;
            int rowCount = 0;

            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;

                string[] fields = SplitLine(line);
                if (fields.Length < 3) continue;

                double stamp = ParseDouble(fields, timeIndex);
                if (double.IsNaN(stamp)) continue;

                // 时间基准取文件第一行（含事件行），这样“开始测试”正好在 0s
                if (!firstStampSet)
                {
                    firstStamp = (long)stamp;
                    firstStampSet = true;
                }

                double t = (stamp - firstStamp) / 1000.0;

                if (eventIndex >= 0 && eventIndex < fields.Length && fields[eventIndex].Trim().Length > 0)
                {
                    string name = fields[eventIndex].Trim();
                    string detail = detailIndex >= 0 && detailIndex < fields.Length ? fields[detailIndex].Trim() : string.Empty;
                    result.Events.Add(new CsvEvent(t, name, detail));

                    if (name.Contains("测试失败"))
                    {
                        result.FailureTime = t;
                    }

                    continue; // 事件行不绘图
                }

                // 故障码 / 历史故障码首次非 0 的时刻，作为“故障触发点”
                if (result.FaultTime == null)
                {
                    double faultValue = ParseDouble(fields, faultIndex);
                    if (!double.IsNaN(faultValue) && faultValue > 0)
                    {
                        result.FaultTime = t;
                        result.FaultCode = fields[faultIndex].Trim();
                    }
                    else
                    {
                        double historyValue = ParseDouble(fields, historyIndex);
                        if (!double.IsNaN(historyValue) && historyValue > 0)
                        {
                            result.FaultTime = t;
                            result.FaultCode = fields[historyIndex].Trim();
                        }
                    }
                }

                bool anyValue = false;

                foreach (ColumnInfo column in columns)
                {
                    double value = ParseDouble(fields, column.Index);
                    if (double.IsNaN(value)) continue;

                    xs[column.Index].Add(t);
                    ys[column.Index].Add(value);
                    anyValue = true;
                }

                if (!anyValue) continue;
                rowCount++;

                if (result.Sn.Length == 0 && snIndex >= 0 && snIndex < fields.Length)
                {
                    result.Sn = fields[snIndex].Trim();
                }

                if (result.Mac.Length == 0 && macIndex >= 0 && macIndex < fields.Length)
                {
                    result.Mac = fields[macIndex].Trim();
                }
            }

            result.FrameCount = rowCount;

            foreach (ColumnInfo column in columns)
            {
                if (ys[column.Index].Count < 2) continue;
                result.Series.Add(new CsvSeriesData(
                    column.Name,
                    column.Unit,
                    xs[column.Index].ToArray(),
                    ys[column.Index].ToArray()));
            }

            return result;
        }

        private static int FindTimeColumn(string[] headers)
        {
            for (int i = 0; i < headers.Length; i++)
            {
                string text = headers[i].Trim();
                if (text.StartsWith("时间戳", StringComparison.OrdinalIgnoreCase)) return i;
            }

            return headers.Length > 1 ? 1 : 0;
        }

        private static int FindIndex(string[] headers, string name)
        {
            for (int i = 0; i < headers.Length; i++)
            {
                if (string.Equals(headers[i].Trim(), name, StringComparison.OrdinalIgnoreCase)) return i;
            }

            return -1;
        }

        private static double ParseDouble(string[] fields, int index)
        {
            if (index < 0 || index >= fields.Length) return double.NaN;
            string text = fields[index].Trim();
            if (text.Length == 0) return double.NaN;

            // 兼容 0x0004 这类十六进制故障码，便于把故障码也画成曲线
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                return long.TryParse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long hex)
                    ? hex
                    : double.NaN;
            }

            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                ? value
                : double.NaN;
        }

        /// <summary>按逗号拆分，支持双引号包裹与转义。</summary>
        private static string[] SplitLine(string line)
        {
            List<string> fields = new List<string>(16);
            StringBuilder current = new StringBuilder(32);
            bool inQuotes = false;

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            current.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        current.Append(c);
                    }
                }
                else if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == ',')
                {
                    fields.Add(current.ToString());
                    current.Clear();
                }
                else
                {
                    current.Append(c);
                }
            }

            fields.Add(current.ToString());
            return fields.ToArray();
        }

        private sealed class ColumnInfo
        {
            public ColumnInfo(int index, string name, string unit)
            {
                Index = index;
                Name = name;
                Unit = unit;
            }

            public int Index { get; }

            public string Name { get; }

            public string Unit { get; }
        }
    }
}
