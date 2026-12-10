using CsvSignalViewer.Services;
using CsvSignalViewer.ViewModels;
using CsvSignalViewer.Views;
using Microsoft.Win32;
using System.Windows;

namespace CsvSignalViewer
{
    public partial class MainWindow : Window
    {
        private readonly CtrlHotkey _ctrlHotkey = new CtrlHotkey();
        private HelpWindow? _helpWindow;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = new MainViewModel(new FolderPickerService(this));
            PreviewKeyDown += OnPreviewKeyDown;
        }

        /// <summary>Ctrl 连按 5 次打开使用说明页。</summary>
        private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (!_ctrlHotkey.TryTrigger(e))
            {
                return;
            }

            ShowHelp();
        }

        private void ShowHelp()
        {
            if (_helpWindow is not null)
            {
                _helpWindow.Activate();
                return;
            }

            _helpWindow = new HelpWindow { Owner = this };
            _helpWindow.Closed += (_, _) => _helpWindow = null;
            _helpWindow.Show();
            _helpWindow.Activate();
        }

        /// <summary>文件夹选择对话框实现（ViewModel 只依赖 IFolderPicker 接口）。</summary>
        private sealed class FolderPickerService : IFolderPicker
        {
            private readonly Window _owner;

            public FolderPickerService(Window owner)
            {
                _owner = owner;
            }

            public string? PickFolder(string initialFolder)
            {
                OpenFolderDialog dialog = new OpenFolderDialog
                {
                    Title = "选择包含 CSV 的目录",
                    Multiselect = false
                };

                if (!string.IsNullOrEmpty(initialFolder))
                {
                    dialog.InitialDirectory = initialFolder;
                }

                return dialog.ShowDialog(_owner) == true ? dialog.FolderName : null;
            }
        }
    }
}
