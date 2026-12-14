using System.Collections.ObjectModel;
using System.Windows.Threading;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>相机视图模型：进入页面自动开启实时取流，后台帧合并后调度到 UI 线程显示。</summary>
public partial class CameraViewModel : PageViewModelBase
{
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(8);

    private readonly IDeviceRegistry _registry;
    private ICamera? _subscribed;
    private bool _liveStartedHere;
    private bool _settingsLoaded;
    private CameraFrame? _pendingFrame;
    private int _frameDispatchPending;
    private int _frameCounter;
    private DateTime _fpsWindowStart = DateTime.UtcNow;

    public CameraViewModel(IDeviceRegistry devices)
    {
        _registry = devices;
        OverlayText = Loc.Instance["Camera.Waiting"];
    }

    public override string TitleKey => "Page.Camera";

    [ObservableProperty]
    private string cameraName = string.Empty;

    [ObservableProperty]
    private string backendText = string.Empty;

    [ObservableProperty]
    private string resolutionText = string.Empty;

    [ObservableProperty]
    private string pixelFormat = string.Empty;

    [ObservableProperty]
    private string frameRateText = string.Empty;

    [ObservableProperty]
    private CameraFrame? frame;

    [ObservableProperty]
    private bool isLive;

    [ObservableProperty]
    private string fpsText = "0 fps";

    [ObservableProperty]
    private string overlayText = string.Empty;

    [ObservableProperty]
    private bool hasCamera;

    [ObservableProperty]
    private double exposureUs = 1000;

    [ObservableProperty]
    private double gain;

    private ICamera? ResolveCamera() => _registry.Devices.OfType<ICamera>().FirstOrDefault();

    public override async Task ActivateAsync()
    {
        var camera = ResolveCamera();
        Attach(camera);
        await base.ActivateAsync();

        if (camera is not null && !camera.IsLive)
        {
            var result = await camera.StartLiveAsync().WaitAsync(OperationTimeout);
            if (result.IsSuccess)
            {
                IsLive = true;
                _liveStartedHere = true;
            }
            else
            {
                SetMessage(result.Message, MessageType.Warning);
            }
        }
    }

    private async Task DetachAsync()
    {
        if (_subscribed is { } camera)
        {
            camera.FrameCaptured -= OnFrameCaptured;
            if (_liveStartedHere && camera.IsLive)
            {
                try
                {
                    await camera.StopLiveAsync().WaitAsync(OperationTimeout);
                }
                catch (Exception)
                {
                    // 页面关闭时停止取流失败不影响退出。
                }
            }
        }

        _subscribed = null;
        _liveStartedHere = false;
        IsLive = false;
    }

    public override async Task DeactivateAsync()
    {
        await base.DeactivateAsync();
        await DetachAsync();
    }

    protected override async Task RefreshCoreAsync()
    {
        var camera = ResolveCamera();
        if (!ReferenceEquals(camera, _subscribed))
        {
            await DetachAsync();
            Attach(camera);
        }

        if (camera is null)
        {
            HasCamera = false;
            IsLive = false;
            CameraName = Loc.Instance["Camera.NotConfigured"];
            return;
        }

        HasCamera = true;
        CameraName = camera.Name;
        BackendText = Loc.Instance.EnumText("CameraBackend.", camera.Backend);
        ResolutionText = $"{camera.Settings.Width} × {camera.Settings.Height}";
        PixelFormat = camera.Settings.PixelFormat;
        FrameRateText = $"{camera.Settings.FrameRate:0.#} fps";
        if (!_settingsLoaded)
        {
            ExposureUs = camera.Settings.ExposureUs;
            Gain = camera.Settings.Gain;
            _settingsLoaded = true;
        }

        IsLive = camera.IsLive;
    }

    private void Attach(ICamera? camera)
    {
        if (camera is null)
        {
            return;
        }

        _subscribed = camera;
        _liveStartedHere = false;
        camera.FrameCaptured += OnFrameCaptured;
    }

    private void OnFrameCaptured(object? sender, CameraFrame frame)
    {
        Interlocked.Exchange(ref _pendingFrame, frame);
        Interlocked.Increment(ref _frameCounter);

        // 多帧合并：UI 线程繁忙时只显示最新的一帧。
        if (Interlocked.CompareExchange(ref _frameDispatchPending, 1, 0) != 0)
        {
            return;
        }

        RunOnUi(() =>
        {
            Interlocked.Exchange(ref _frameDispatchPending, 0);
            if (!IsActive)
            {
                return;
            }

            var latest = Interlocked.Exchange(ref _pendingFrame, null);
            if (latest is null)
            {
                return;
            }

            Frame = latest;

            var now = DateTime.UtcNow;
            var elapsed = now - _fpsWindowStart;
            if (elapsed.TotalSeconds >= 1)
            {
                FpsText = $"{Interlocked.Exchange(ref _frameCounter, 0) / elapsed.TotalSeconds:0} fps";
                _fpsWindowStart = now;
            }

            OverlayText = $"{latest.Width}×{latest.Height} {latest.PixelFormat}  #{latest.FrameId}  {latest.Timestamp:HH:mm:ss.fff}  {FpsText}";
        }, DispatcherPriority.Render);
    }

    [RelayCommand]
    private async Task ToggleLiveAsync()
    {
        var camera = ResolveCamera();
        if (camera is null)
        {
            SetMessage(Loc.Instance["Camera.NotConfigured"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () =>
        {
            var result = camera.IsLive
                ? await camera.StopLiveAsync().WaitAsync(OperationTimeout)
                : await camera.StartLiveAsync().WaitAsync(OperationTimeout);
            Report(result);
            if (result.IsSuccess)
            {
                IsLive = camera.IsLive;
                _liveStartedHere = IsLive;
            }
        });
    }

    [RelayCommand]
    private async Task CaptureAsync()
    {
        var camera = ResolveCamera();
        if (camera is null)
        {
            SetMessage(Loc.Instance["Camera.NotConfigured"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () =>
        {
            var result = await camera.CaptureAsync().WaitAsync(OperationTimeout);
            Report(result);
            if (result.IsSuccess && result.Value is not null)
            {
                Frame = result.Value;
            }
        });
    }

    [RelayCommand]
    private async Task TriggerAsync()
    {
        var camera = ResolveCamera();
        if (camera is null)
        {
            SetMessage(Loc.Instance["Camera.NotConfigured"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () => Report(await camera.TriggerAsync().WaitAsync(OperationTimeout)));
    }

    [RelayCommand]
    private async Task ApplySettingsAsync()
    {
        var camera = ResolveCamera();
        if (camera is null)
        {
            SetMessage(Loc.Instance["Camera.NotConfigured"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () =>
        {
            var settings = camera.Settings;
            var updated = new CameraSettings
            {
                Width = settings.Width,
                Height = settings.Height,
                PixelFormat = settings.PixelFormat,
                ExposureUs = (int)Math.Clamp(ExposureUs, 1, 10_000_000),
                Gain = Math.Clamp(Gain, 0, 100),
                FrameRate = settings.FrameRate,
                AutoExposure = false,
                VendorSettings = settings.VendorSettings
            };

            Report(await camera.ApplySettingsAsync(updated).WaitAsync(OperationTimeout));
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _subscribed is { } camera)
        {
            camera.FrameCaptured -= OnFrameCaptured;
            _subscribed = null;
        }
    }
}
