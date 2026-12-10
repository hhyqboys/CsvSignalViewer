using System.Windows.Input;

namespace CsvSignalViewer.Mvvm
{
    /// <summary>轻量命令实现（同步 / 异步均可）。</summary>
    public sealed class RelayCommand : ICommand
    {
        private readonly Func<object?, Task> _executeAsync;
        private readonly Func<object?, bool>? _canExecute;
        private bool _running;

        public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
        {
            _executeAsync = _ =>
            {
                execute(_);
                return Task.CompletedTask;
            };
            _canExecute = canExecute;
        }

        public RelayCommand(Func<object?, Task> executeAsync, Func<object?, bool>? canExecute = null)
        {
            _executeAsync = executeAsync;
            _canExecute = canExecute;
        }

        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter)
        {
            if (_running) return false;
            return _canExecute?.Invoke(parameter) ?? true;
        }

        public async void Execute(object? parameter)
        {
            if (_running) return;
            _running = true;
            RaiseCanExecuteChanged();
            try
            {
                await _executeAsync(parameter);
            }
            finally
            {
                _running = false;
                RaiseCanExecuteChanged();
            }
        }

        public void RaiseCanExecuteChanged()
        {
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
