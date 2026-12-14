using System.Collections.ObjectModel;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>SECS/GEM 视图模型：通信状态、控制状态、常用报文收发与报文日志。</summary>
public partial class SecsGemViewModel : PageViewModelBase
{
    private const int MaxLogEntries = 200;
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(5);

    private readonly IDeviceRegistry _registry;
    private readonly HashSet<SecsMessage> _recentlySent = new(ReferenceEqualityComparer.Instance);
    private ISecsGemHost? _subscribed;

    public SecsGemViewModel(IDeviceRegistry devices)
    {
        _registry = devices;
    }

    public override string TitleKey => "Page.Secs";

    public ObservableCollection<SecsLogItemViewModel> Log { get; } = new();

    [ObservableProperty]
    private string hostName = string.Empty;

    [ObservableProperty]
    private string stateText = string.Empty;

    [ObservableProperty]
    private bool isLinked;

    [ObservableProperty]
    private bool isOnline;

    [ObservableProperty]
    private bool hasHost;

    [ObservableProperty]
    private string deviceIdText = string.Empty;

    [ObservableProperty]
    private string terminalMessage = string.Empty;

    protected override async Task RefreshCoreAsync()
    {
        var host = _registry.Devices.OfType<ISecsGemHost>().FirstOrDefault();
        if (!ReferenceEquals(host, _subscribed))
        {
            Detach();
            _subscribed = host;
            if (host is not null)
            {
                host.CommunicationStateChanged += OnCommunicationStateChanged;
                host.MessageReceived += OnMessageReceived;
                host.AlarmReported += OnAlarmReported;
                host.TerminalMessageReceived += OnTerminalMessage;
            }
        }

        if (host is null)
        {
            HasHost = false;
            IsLinked = false;
            IsOnline = false;
            HostName = Loc.Instance["Secs.NotConfigured"];
            StateText = Loc.Instance.EnumText("SecsGemState.", SecsGemState.Disabled);
            return;
        }

        HasHost = true;
        HostName = host.Name;
        DeviceIdText = host.Configuration.GetInt("DeviceId", 1).ToString();
        ApplyState(host.CommunicationState);
    }

    public override async Task DeactivateAsync()
    {
        await base.DeactivateAsync();
        Detach();
    }

    private void Detach()
    {
        if (_subscribed is not null)
        {
            _subscribed.CommunicationStateChanged -= OnCommunicationStateChanged;
            _subscribed.MessageReceived -= OnMessageReceived;
            _subscribed.AlarmReported -= OnAlarmReported;
            _subscribed.TerminalMessageReceived -= OnTerminalMessage;
            _subscribed = null;
        }
    }

    private void ApplyState(SecsGemState state)
    {
        StateText = Loc.Instance.EnumText("SecsGemState.", state);
        IsLinked = state is SecsGemState.CommunicationEstablished or SecsGemState.ControlOnline or SecsGemState.ControlOffline;
        IsOnline = state == SecsGemState.ControlOnline;
    }

    private void OnCommunicationStateChanged(object? sender, SecsGemState state) =>
        RunOnUi(() =>
        {
            if (IsActive)
            {
                ApplyState(state);
            }
        });

    private void OnMessageReceived(object? sender, SecsMessage message)
    {
        // 模拟主机对已发送的主消息也会触发该事件，这里按引用去重，避免把发送误记为接收。
        lock (_recentlySent)
        {
            if (_recentlySent.Remove(message))
            {
                return;
            }
        }

        RunOnUi(() => Append(message, isSent: false));
    }

    private void OnAlarmReported(object? sender, AlarmEvent alarm) =>
        RunOnUi(() => AppendNote(Loc.Instance.Format("Secs.AlarmReported", alarm.Code, alarm.Message)));

    private void OnTerminalMessage(object? sender, string message) =>
        RunOnUi(() => AppendNote(Loc.Instance.Format("Secs.TerminalReceived", message)));

    private void Append(SecsMessage message, bool isSent)
    {
        var body = string.Join(", ", message.Body.Select(pair => $"{pair.Key}={pair.Value}"));
        Insert(new SecsLogItemViewModel
        {
            TimeText = DateTime.Now.ToString("HH:mm:ss.fff"),
            DirectionText = isSent ? "TX" : "RX",
            StreamFunction = $"{message.Stream}F{message.Function}",
            BodyText = string.IsNullOrWhiteSpace(body) ? "—" : body,
            IsReceived = !isSent
        });
    }

    private void AppendNote(string text) => Insert(new SecsLogItemViewModel
    {
        TimeText = DateTime.Now.ToString("HH:mm:ss.fff"),
        DirectionText = "--",
        StreamFunction = "SxFy",
        BodyText = text
    });

    private void Insert(SecsLogItemViewModel entry)
    {
        if (!IsActive)
        {
            return;
        }

        Log.Insert(0, entry);
        while (Log.Count > MaxLogEntries)
        {
            Log.RemoveAt(Log.Count - 1);
        }
    }

    [RelayCommand]
    private Task ConnectAsync() => RunAsync(host => host.ConnectAsync());

    [RelayCommand]
    private Task DisconnectAsync() => RunAsync(host => host.DisconnectAsync());

    [RelayCommand]
    private Task SetOnlineAsync() => RunAsync(host => host.SetControlStateAsync(true));

    [RelayCommand]
    private Task SetOfflineAsync() => RunAsync(host => host.SetControlStateAsync(false));

    [RelayCommand]
    private Task SendS1F1Async() => SendMessageAsync(1, 1);

    [RelayCommand]
    private Task SendS1F13Async() => SendMessageAsync(1, 13);

    [RelayCommand]
    private Task SendS2F13Async() => SendMessageAsync(2, 13);

    [RelayCommand]
    private Task SendTerminalAsync() => RunBusyAsync(async () =>
    {
        if (_subscribed is null)
        {
            SetMessage(Loc.Instance["Secs.NotConfigured"], MessageType.Warning);
            return;
        }

        var text = string.IsNullOrWhiteSpace(TerminalMessage) ? "Hello from host" : TerminalMessage.Trim();
        var result = await _subscribed.SendTerminalMessageAsync(text);
        Report(result);
        if (result.IsSuccess)
        {
            var deviceId = (ushort)Math.Clamp(_subscribed.Configuration.GetInt("DeviceId", 1), 0, ushort.MaxValue);
            Append(new SecsMessage
            {
                Stream = 10,
                Function = 1,
                DeviceId = deviceId,
                Body = new Dictionary<string, object?> { ["TEXT"] = text }
            }, isSent: true);
        }
    });

    [RelayCommand]
    private void ClearLog() => Log.Clear();

    private Task RunAsync(Func<ISecsGemHost, Task<Core.Results.Result>> operation) => RunBusyAsync(async () =>
    {
        if (_subscribed is null)
        {
            SetMessage(Loc.Instance["Secs.NotConfigured"], MessageType.Warning);
            return;
        }

        Report(await operation(_subscribed));
    });

    private Task SendMessageAsync(byte stream, byte function) => RunBusyAsync(async () =>
    {
        if (_subscribed is null)
        {
            SetMessage(Loc.Instance["Secs.NotConfigured"], MessageType.Warning);
            return;
        }

        var deviceId = (ushort)Math.Clamp(_subscribed.Configuration.GetInt("DeviceId", 1), 0, ushort.MaxValue);
        var request = new SecsMessage
        {
            Stream = stream,
            Function = function,
            ReplyExpected = true,
            DeviceId = deviceId,
            Body = new Dictionary<string, object?>()
        };

        lock (_recentlySent)
        {
            _recentlySent.Add(request);
        }

        Append(request, isSent: true);
        var result = await _subscribed.SendAndWaitReplyAsync(request, ReplyTimeout);
        Report(result);
        if (result.IsSuccess && result.Value is not null)
        {
            Append(result.Value, isSent: false);
        }
    });

    protected override void Dispose(bool disposing) => Detach();

    private sealed class ReferenceEqualityComparer : IEqualityComparer<SecsMessage>
    {
        public static readonly ReferenceEqualityComparer Instance = new();

        public bool Equals(SecsMessage? x, SecsMessage? y) => ReferenceEquals(x, y);

        public int GetHashCode(SecsMessage obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
    }
}
