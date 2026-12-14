using System.Windows.Threading;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Results;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>页面提示消息类型。</summary>
public enum MessageType
{
    Info,
    Success,
    Warning,
    Error
}

/// <summary>页面生命周期：进入页面时激活并加载数据，离开时停用并释放订阅。</summary>
public interface IPageLifecycle
{
    Task ActivateAsync();

    Task DeactivateAsync();
}

/// <summary>
/// 页面视图模型基类：统一提供标题、提示消息、忙碌状态、Dispatcher 调度与定时刷新。
/// 页面一打开就加载首次数据，激活期间按 <see cref="RefreshInterval"/> 周期刷新。
/// </summary>
public abstract partial class PageViewModelBase : ObservableObject, IPageLifecycle, IDisposable
{
    private readonly Dispatcher _dispatcher;
    private DispatcherTimer? _timer;
    private int _refreshGate;
    private bool _isActive;
    private bool _disposed;

    protected PageViewModelBase()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
    }

    /// <summary>页面标题词条键。</summary>
    public abstract string TitleKey { get; }

    /// <summary>页面副标题词条键。</summary>
    public virtual string SubtitleKey => TitleKey + ".Subtitle";

    public string Title => Loc.Instance[TitleKey];

    public string Subtitle => Loc.Instance[SubtitleKey];

    /// <summary>页面刷新周期。</summary>
    public TimeSpan RefreshInterval { get; protected set; } = TimeSpan.FromSeconds(1);

    /// <summary>创建该视图模型的 Dispatcher。</summary>
    protected Dispatcher UiDispatcher => _dispatcher;

    /// <summary>页面当前是否处于激活状态。</summary>
    protected bool IsActive => _isActive;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string message = string.Empty;

    [ObservableProperty]
    private MessageType messageType = MessageType.Info;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool isBusy;

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    public bool IsIdle => !IsBusy;

    public virtual Task ActivateAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _isActive = true;

        _timer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = RefreshInterval
        };
        _timer.Tick += OnTimerTick;
        _timer.Start();

        return RefreshAsync();
    }

    public virtual Task DeactivateAsync()
    {
        _isActive = false;
        StopTimer();
        return Task.CompletedTask;
    }

    /// <summary>立即刷新一次（重入保护）。</summary>
    public async Task RefreshAsync()
    {
        if (Interlocked.CompareExchange(ref _refreshGate, 1, 0) != 0)
        {
            return;
        }

        try
        {
            await RefreshCoreAsync();
        }
        catch (OperationCanceledException)
        {
            // 页面切换或关闭导致的取消，无需提示。
        }
        catch (Exception exception)
        {
            SetMessage(exception.Message, MessageType.Error);
        }
        finally
        {
            Interlocked.Exchange(ref _refreshGate, 0);
        }
    }

    /// <summary>页面数据加载逻辑，由派生类实现；在激活时与每个刷新周期调用。</summary>
    protected abstract Task RefreshCoreAsync();

    /// <summary>执行用户命令并在执行期间置为忙碌。</summary>
    protected async Task RunBusyAsync(Func<Task> action)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            SetMessage(exception.Message, MessageType.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    protected void SetMessage(string? text, MessageType type = MessageType.Info)
    {
        Message = text ?? string.Empty;
        MessageType = type;
    }

    protected void Report(Result result)
    {
        if (string.IsNullOrWhiteSpace(result.Message))
        {
            return;
        }

        SetMessage(result.Message, result.IsSuccess ? MessageType.Success : MessageType.Warning);
    }

    /// <summary>把动作调度回创建该视图模型的 UI 线程。</summary>
    protected void RunOnUi(Action action, DispatcherPriority priority = DispatcherPriority.Background)
    {
        if (_dispatcher.CheckAccess())
        {
            action();
            return;
        }

        if (!_dispatcher.HasShutdownStarted)
        {
            _dispatcher.InvokeAsync(action, priority);
        }
    }

    private async void OnTimerTick(object? sender, EventArgs e)
    {
        if (_isActive)
        {
            await RefreshAsync();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _isActive = false;
        StopTimer();
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    private void StopTimer()
    {
        if (_timer is not null)
        {
            _timer.Stop();
            _timer.Tick -= OnTimerTick;
            _timer = null;
        }
    }

    protected virtual void Dispose(bool disposing)
    {
    }
}
