using System.Windows.Input;

namespace CsvSignalViewer.Services
{
    /// <summary>Ctrl 连按 5 次的按键计数（主窗口开说明页、说明页关自己都用它）。</summary>
    public sealed class CtrlHotkey
    {
        private const int RequiredHits = 5;
        private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(1.6);

        private int _hits;
        private DateTime _lastAt = DateTime.MinValue;

        /// <summary>喂入一次按键事件；累计到 5 次时返回 true 并把计数清零。</summary>
        public bool TryTrigger(KeyEventArgs e)
        {
            if (e.Key != Key.LeftCtrl && e.Key != Key.RightCtrl)
            {
                return false;
            }

            if (e.IsRepeat)
            {
                return false;
            }

            DateTime now = DateTime.Now;
            _hits = now - _lastAt <= MaxGap ? _hits + 1 : 1;
            _lastAt = now;

            if (_hits < RequiredHits)
            {
                return false;
            }

            _hits = 0;
            return true;
        }
    }
}
