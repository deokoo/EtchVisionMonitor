using System.Collections.ObjectModel;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>E84 视图模型：装载口信号 LED 阵列、端口/搬运状态、搬运历史与装载/卸载/中止操作。</summary>
public partial class E84ViewModel : PageViewModelBase
{
    private static readonly string[] SignalOrder =
    {
        "LoadRequest", "UnloadRequest", "Ready", "HoAvailable", "EmergencyStop",
        "TransferRequest", "Busy", "Complete", "Continue", "Valid"
    };

    private static readonly HashSet<string> OutputSignals = new(StringComparer.OrdinalIgnoreCase)
    {
        "TransferRequest", "Busy", "Complete", "Continue", "Valid"
    };

    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(5);

    private readonly IDeviceRegistry _registry;
    private IE84Interface? _subscribed;
    private E84TransferState _transferState = E84TransferState.Idle;

    public E84ViewModel(IDeviceRegistry devices)
    {
        _registry = devices;
        foreach (var name in SignalOrder)
        {
            Signals.Add(new E84SignalItemViewModel(name, OutputSignals.Contains(name), "E84.Signal." + name));
        }
    }

    public override string TitleKey => "Page.E84";

    public ObservableCollection<E84SignalItemViewModel> Signals { get; } = new();

    public ObservableCollection<string> History { get; } = new();

    [ObservableProperty]
    private string portName = string.Empty;

    [ObservableProperty]
    private string portStateText = string.Empty;

    [ObservableProperty]
    private string transferStateText = string.Empty;

    [ObservableProperty]
    private bool hasInterface;

    [ObservableProperty]
    private bool isTransferring;

    private IE84Interface? ResolveInterface() => _registry.Devices.OfType<IE84Interface>().FirstOrDefault();

    protected override async Task RefreshCoreAsync()
    {
        var api = ResolveInterface();
        if (!ReferenceEquals(api, _subscribed))
        {
            Detach();
            _subscribed = api;
            if (api is not null)
            {
                api.SignalChanged += OnSignalChanged;
                api.TransferStateChanged += OnTransferStateChanged;
            }
        }

        if (api is null)
        {
            HasInterface = false;
            PortName = Loc.Instance["E84.NotConfigured"];
            _transferState = E84TransferState.Idle;
            PortStateText = Loc.Instance.EnumText("E84PortState.", E84PortState.Unknown);
            TransferStateText = Loc.Instance.EnumText("E84TransferState.", E84TransferState.Idle);
            foreach (var signal in Signals)
            {
                signal.IsOn = false;
            }

            return;
        }

        HasInterface = true;
        PortName = api.Name;
        PortStateText = Loc.Instance.EnumText("E84PortState.", api.PortState);
        TransferStateText = Loc.Instance.EnumText("E84TransferState.", _transferState);
        IsTransferring = _transferState is E84TransferState.Requested or E84TransferState.Preparing or E84TransferState.Transferring;

        var result = await api.ReadSignalsAsync().WaitAsync(OperationTimeout);
        if (result.IsSuccess && result.Value is not null)
        {
            ApplySignals(result.Value);
        }
        else if (!result.IsSuccess)
        {
            SetMessage(result.Message, MessageType.Warning);
        }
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
            _subscribed.SignalChanged -= OnSignalChanged;
            _subscribed.TransferStateChanged -= OnTransferStateChanged;
            _subscribed = null;
        }
    }

    private void ApplySignals(E84SignalSet set)
    {
        foreach (var signal in Signals)
        {
            signal.IsOn = ReadSignal(set, signal.Name);
        }
    }

    private static bool ReadSignal(E84SignalSet set, string name) => name switch
    {
        "LoadRequest" => set.LoadRequest,
        "UnloadRequest" => set.UnloadRequest,
        "Ready" => set.Ready,
        "HoAvailable" => set.HoAvailable,
        "EmergencyStop" => set.EmergencyStop,
        "TransferRequest" => set.TransferRequest,
        "Busy" => set.Busy,
        "Complete" => set.Complete,
        "Continue" => set.Continue,
        "Valid" => set.Valid,
        _ => false
    };

    private void OnSignalChanged(object? sender, E84SignalChangedEventArgs args) =>
        RunOnUi(() =>
        {
            if (!IsActive)
            {
                return;
            }

            var signal = Signals.FirstOrDefault(item => string.Equals(item.Name, args.SignalName, StringComparison.OrdinalIgnoreCase));
            if (signal is not null)
            {
                signal.IsOn = args.Value;
            }
        });

    private void OnTransferStateChanged(object? sender, E84TransferStateChangedEventArgs args) =>
        RunOnUi(() =>
        {
            if (!IsActive)
            {
                return;
            }

            _transferState = args.Transfer.State;
            TransferStateText = Loc.Instance.EnumText("E84TransferState.", args.Transfer.State);
            PortStateText = Loc.Instance.EnumText("E84PortState.", _subscribed?.PortState ?? E84PortState.Unknown);
            IsTransferring = args.Transfer.State is E84TransferState.Requested or E84TransferState.Preparing or E84TransferState.Transferring;
            AppendHistory(Loc.Instance.Format(
                "E84.TransferLog",
                args.Transfer.CarrierId,
                TransferStateText));
        });

    private void AppendHistory(string text)
    {
        History.Insert(0, $"{DateTime.Now:HH:mm:ss.fff}  {text}");
        while (History.Count > 100)
        {
            History.RemoveAt(History.Count - 1);
        }
    }

    [RelayCommand]
    private Task ReadSignalsAsync() => RunBusyAsync(RefreshCoreAsync);

    [RelayCommand]
    private Task RequestLoadAsync() => RequestTransferAsync(E84TransferState.Requested);

    [RelayCommand]
    private Task RequestUnloadAsync() => RequestTransferAsync(E84TransferState.Requested);

    private async Task RequestTransferAsync(E84TransferState state)
    {
        await RunBusyAsync(async () =>
        {
            if (_subscribed is null)
            {
                SetMessage(Loc.Instance["E84.NotConfigured"], MessageType.Warning);
                return;
            }

            var carrierId = $"CARRIER-{DateTime.Now:HHmmss}";
            var result = await _subscribed.RequestTransferAsync(new E84TransferInfo
            {
                PortId = Math.Max(1, _subscribed.Configuration.GetInt("PortId", 1)),
                CarrierId = carrierId,
                State = state
            });
            Report(result);
            AppendHistory(Loc.Instance.Format("E84.RequestLog", carrierId));
        });
    }

    [RelayCommand]
    private Task AbortAsync() => RunBusyAsync(async () =>
    {
        if (_subscribed is null)
        {
            SetMessage(Loc.Instance["E84.NotConfigured"], MessageType.Warning);
            return;
        }

        Report(await _subscribed.AbortTransferAsync(Math.Max(1, _subscribed.Configuration.GetInt("PortId", 1))));
        AppendHistory(Loc.Instance["E84.AbortLog"]);
    });

    [RelayCommand]
    private async Task ToggleSignalAsync(E84SignalItemViewModel? signal)
    {
        if (signal is null || !signal.IsOutput)
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            if (_subscribed is null)
            {
                return;
            }

            var result = await _subscribed.SetSignalAsync(signal.Name, !signal.IsOn).WaitAsync(OperationTimeout);
            Report(result);
        });
    }

    protected override void Dispose(bool disposing) => Detach();
}
