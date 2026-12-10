using CsvSignalViewer.ViewModels;
using Microsoft.Win32;
using System.Windows;

namespace CsvSignalViewer
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            DataContext = new MainViewModel(new FolderPickerService(this));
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
