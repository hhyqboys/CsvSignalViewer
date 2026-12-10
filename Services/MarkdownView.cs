using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CsvSignalViewer.Services
{
    /// <summary>
    /// 极简 Markdown → FlowDocument 渲染：只支持说明文档用到的标题、列表、引用、分隔线和粗体。
    /// 不引入第三方库，保证离线还原、单文件可分发。
    /// </summary>
    public static class MarkdownView
    {
        private static readonly Brush TextBrush = new SolidColorBrush(Color.FromRgb(0x23, 0x2A, 0x38));
        private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(0x6B, 0x76, 0x88));
        private static readonly Brush AccentBrush = new SolidColorBrush(Color.FromRgb(0x2F, 0x6F, 0xD0));

        public static FlowDocument Build(string markdown)
        {
            FlowDocument doc = new FlowDocument
            {
                FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI"),
                FontSize = 13.5,
                Foreground = TextBrush,
                PagePadding = new Thickness(26, 22, 26, 26),
                LineHeight = 22,
                ColumnWidth = double.MaxValue
            };

            string[] lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int orderedIndex = 0;

            foreach (string raw in lines)
            {
                string line = raw.TrimEnd();
                string trimmed = line.TrimStart();

                if (trimmed.Length == 0)
                {
                    orderedIndex = 0;
                    continue;
                }

                if (trimmed == "---")
                {
                    doc.Blocks.Add(new Paragraph(new Run(" ")) { Margin = new Thickness(0, 2, 0, 2), BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE7, 0xEF)), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0) });
                    continue;
                }

                if (trimmed.StartsWith("# "))
                {
                    orderedIndex = 0;
                    doc.Blocks.Add(StyledParagraph(trimmed[2..], 22, FontWeights.Bold, TextBrush, new Thickness(0, 6, 0, 12)));
                    continue;
                }

                if (trimmed.StartsWith("## "))
                {
                    orderedIndex = 0;
                    doc.Blocks.Add(StyledParagraph(trimmed[3..], 16, FontWeights.Bold, AccentBrush, new Thickness(0, 16, 0, 8)));
                    continue;
                }

                if (trimmed.StartsWith("### "))
                {
                    orderedIndex = 0;
                    doc.Blocks.Add(StyledParagraph(trimmed[4..], 14, FontWeights.Bold, TextBrush, new Thickness(0, 12, 0, 6)));
                    continue;
                }

                if (trimmed.StartsWith("> "))
                {
                    orderedIndex = 0;
                    Paragraph quote = BuildParagraph(trimmed[2..], MutedBrush);
                    quote.Margin = new Thickness(14, 4, 0, 10);
                    quote.Padding = new Thickness(12, 6, 12, 6);
                    quote.BorderBrush = new SolidColorBrush(Color.FromRgb(0xD8, 0xE0, 0xEE));
                    quote.BorderThickness = new Thickness(3, 0, 0, 0);
                    quote.Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF9, 0xFD));
                    doc.Blocks.Add(quote);
                    continue;
                }

                if (trimmed.StartsWith("- ") || trimmed.StartsWith("* "))
                {
                    orderedIndex = 0;
                    Paragraph bullet = BuildParagraph(trimmed[2..], TextBrush);
                    bullet.Inlines.InsertBefore(bullet.Inlines.FirstInline, new Run("•  ") { Foreground = AccentBrush, FontWeight = FontWeights.Bold });
                    bullet.Margin = new Thickness(18, 2, 0, 6);
                    doc.Blocks.Add(bullet);
                    continue;
                }

                if (TryNumberedItem(trimmed, out string itemText))
                {
                    orderedIndex++;
                    Paragraph item = BuildParagraph(itemText, TextBrush);
                    item.Inlines.InsertBefore(item.Inlines.FirstInline, new Run($"{orderedIndex}.  ") { Foreground = AccentBrush, FontWeight = FontWeights.Bold });
                    item.Margin = new Thickness(18, 2, 0, 6);
                    doc.Blocks.Add(item);
                    continue;
                }

                orderedIndex = 0;
                Paragraph paragraph = BuildParagraph(trimmed, TextBrush);
                paragraph.Margin = new Thickness(0, 0, 0, 10);
                doc.Blocks.Add(paragraph);
            }

            return doc;
        }

        private static bool TryNumberedItem(string line, out string text)
        {
            text = string.Empty;
            int dot = line.IndexOf(' ');
            if (dot <= 0)
            {
                return false;
            }

            string head = line[..dot];
            if (head.Length < 2 || !head.EndsWith('.'))
            {
                return false;
            }

            for (int i = 0; i < head.Length - 1; i++)
            {
                if (!char.IsDigit(head[i]))
                {
                    return false;
                }
            }

            text = line[(dot + 1)..];
            return true;
        }

        private static Paragraph StyledParagraph(string text, double size, FontWeight weight, Brush brush, Thickness margin)
        {
            Paragraph p = BuildParagraph(text, brush);
            p.FontSize = size;
            p.FontWeight = weight;
            p.Margin = margin;
            return p;
        }

        /// <summary>把 **粗体** 拆成多个 Run，其余按原样。</summary>
        private static Paragraph BuildParagraph(string text, Brush brush)
        {
            Paragraph paragraph = new Paragraph { Foreground = brush };
            string[] parts = text.Split("**");

            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0)
                {
                    continue;
                }

                Run run = new Run(parts[i]);
                if (i % 2 == 1)
                {
                    run.FontWeight = FontWeights.Bold;
                }

                paragraph.Inlines.Add(run);
            }

            return paragraph;
        }
    }
}
