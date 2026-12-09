using System.Collections.ObjectModel;
using System.Windows.Threading;

namespace EtchVisionMonitor.Services;

internal enum LogLevel { Info, Success, Warning, Error }

internal sealed class LogItem
{
    public string Time { get; init; } = string.Empty;
    public string Level { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public System.Windows.Media.Brush Foreground { get; init; } = System.Windows.Media.Brushes.LightGray;
}

internal sealed class AppLogger
{
    private const int MaxEntries = 300;
    private readonly ObservableCollection<LogItem> _entries = new();
    private readonly Dispatcher _dispatcher;

    public ObservableCollection<LogItem> Entries => _entries;

    public AppLogger(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    public void Info(string message) => Log(message, LogLevel.Info);
    public void Success(string message) => Log(message, LogLevel.Success);
    public void Warn(string message) => Log(message, LogLevel.Warning);
    public void Error(string message) => Log(message, LogLevel.Error);

    public void Log(string message, LogLevel level = LogLevel.Info)
    {
        void Add()
        {
            var item = new LogItem
            {
                Time = DateTime.Now.ToString("HH:mm:ss"),
                Level = level switch
                {
                    LogLevel.Success => "OK",
                    LogLevel.Warning => "警告",
                    LogLevel.Error => "错误",
                    _ => "信息"
                },
                Message = message,
                Foreground = level switch
                {
                    LogLevel.Success => new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x5E, 0xD6, 0x8C)),
                    LogLevel.Warning => new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF5, 0xC1, 0x8A)),
                    LogLevel.Error => new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0x7B, 0x7B)),
                    _ => new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xB8, 0xC6, 0xD4))
                }
            };
            _entries.Add(item);
            while (_entries.Count > MaxEntries) _entries.RemoveAt(0);
        }

        if (_dispatcher.CheckAccess()) Add();
        else _dispatcher.BeginInvoke(Add);
    }
}
