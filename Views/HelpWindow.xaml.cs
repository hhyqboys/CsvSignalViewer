using CsvSignalViewer.Services;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;

namespace CsvSignalViewer.Views
{
    /// <summary>Ctrl 连按 5 次弹出的使用说明页，内容来自随程序打包的 Markdown。</summary>
    public partial class HelpWindow : Window
    {
        private readonly CtrlHotkey _ctrlHotkey = new CtrlHotkey();

        public HelpWindow()
        {
            InitializeComponent();
            Viewer.Document = MarkdownView.Build(LoadMarkdown());
            PreviewKeyDown += OnPreviewKeyDown;
        }

        /// <summary>说明页自己也认 Ctrl×5 和 Esc，方便直接关掉。</summary>
        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape || _ctrlHotkey.TryTrigger(e))
            {
                e.Handled = true;
                Close();
            }
        }

        private static string LoadMarkdown()
        {
            try
            {
                using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("usage.md");
                if (stream is not null)
                {
                    using StreamReader reader = new StreamReader(stream);
                    return reader.ReadToEnd();
                }
            }
            catch
            {
                // 读取失败时退回到磁盘文件
            }

            try
            {
                string beside = Path.Combine(AppContext.BaseDirectory, "Docs", "使用说明.md");
                if (File.Exists(beside))
                {
                    return File.ReadAllText(beside);
                }
            }
            catch
            {
                // 忽略，用内置兜底文案
            }

            return "# 使用说明\n\n说明文件缺失，请重新解压完整程序包后重试。";
        }
    }
}
