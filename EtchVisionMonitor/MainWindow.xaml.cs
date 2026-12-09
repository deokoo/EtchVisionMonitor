using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using EtchVisionMonitor.Models;
using EtchVisionMonitor.Services;

namespace EtchVisionMonitor;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly AppLogger _logger;
    private readonly HikvisionCamera _camera;

    private DispatcherTimer _clockTimer;
    private DispatcherTimer _brightnessTimer;
    private bool _busy;
    private bool _brightnessBusy;
    private bool _fullScreen;
    private IntPtr _videoHandle;

    public MainWindow()
    {
        InitializeComponent();

        // 根据当前屏幕工作区自适应窗口大小并居中，避免高分辨率/低分辨率下被截断
        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(1420, workArea.Width - 40);
        Height = Math.Min(760, workArea.Height - 40);
        Left = (workArea.Width - Width) / 2;
        Top = (workArea.Height - Height) / 2;

        _settings = AppSettings.Load();
        _logger = new AppLogger(Dispatcher);
        _camera = new HikvisionCamera(msg => _logger.Log(msg));
        LogList.ItemsSource = _logger.Entries;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        ApplySettingsToUi();
        EnsureVideoHandle();

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => ClockText.Text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        _clockTimer.Start();

        SetupBrightnessTimer();

        if (!CheckSdkRuntimePresent()) return;

        _logger.Info("软件启动，正在初始化海康 SDK...");
        InitializeSdk();
    }

    /// <summary>启动自检：确认运行目录里有 HCNetSDK.dll，避免出现含糊的“找不到 DLL”。</summary>
    private bool CheckSdkRuntimePresent()
    {
        string dll = Path.Combine(AppContext.BaseDirectory, "HCNetSDK.dll");
        if (File.Exists(dll)) return true;

        string message =
            "未找到海康 SDK 运行库：\n" + dll + "\n\n" +
            "请确认：\n" +
            "1. 已将程序压缩包完整解压到本地文件夹后再运行，不要直接在压缩包内双击 exe；\n" +
            "2. HCNetSDK.dll、HCCore.dll 和 HCNetSDKCom 文件夹必须与 EtchVisionMonitor.exe 在同一目录；\n" +
            "3. 若是自行编译，请把 local.props.example 复制为 local.props，配置 HikSdkDir 后重新生成。";

        _logger.Error("未找到 HCNetSDK.dll，运行目录：" + AppContext.BaseDirectory);
        StatusMessageText.Text = "缺少海康 SDK 运行库，无法初始化";
        System.Windows.MessageBox.Show(this, message, "缺少海康 SDK 运行库", MessageBoxButton.OK, MessageBoxImage.Error);
        return false;
    }

    private async void InitializeSdk()
    {
        try
        {
            await Task.Run(() => _camera.Initialize(_settings.SdkDirectory));
            _logger.Success("海康 SDK 初始化完成");
        }
        catch (Exception ex)
        {
            if (ex is DllNotFoundException || ex.InnerException is DllNotFoundException)
            {
                _logger.Error("加载 HCNetSDK.dll 失败：" + ex.Message);
                StatusMessageText.Text = "SDK DLL 加载失败";
                System.Windows.MessageBox.Show(this,
                    "无法加载 HCNetSDK.dll 或其依赖项。\n\n运行目录：\n" + AppContext.BaseDirectory +
                    "\n\n请确认该目录中存在 HCNetSDK.dll、HCCore.dll 和 HCNetSDKCom 文件夹。\n" +
                    "如果是从压缩包直接双击运行，请先完整解压。",
                    "SDK 加载失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            else
            {
                _logger.Error(ex.Message);
                StatusMessageText.Text = "SDK 初始化失败，请检查 SDK 目录后重启软件";
            }
        }
        finally
        {
            UpdateStatus();
        }
    }

    private void EnsureVideoHandle()
    {
        if (!VideoPanel.IsHandleCreated) VideoPanel.CreateControl();
        _videoHandle = VideoPanel.Handle;
    }

    #region 连接 / 断开

    private async void BtnConnect_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (_camera.IsLoggedIn) await DisconnectAsync();
        else await ConnectAsync();
    }

    private async Task ConnectAsync()
    {
        if (!_camera.IsSdkInitialized)
        {
            _logger.Error("SDK 未初始化，无法连接相机");
            return;
        }

        ReadUiToSettings();
        EnsureVideoHandle();
        SetBusy(true);
        StatusMessageText.Text = "正在连接相机并开启预览...";
        try
        {
            await Task.Run(() =>
            {
                ushort port = (ushort)Math.Clamp(_settings.Port, 1, 65535);
                _camera.Login(_settings.Ip, port, _settings.UserName, _settings.Password);
                uint streamType = _settings.StreamType == 0 ? 0u : 1u;
                uint linkMode = _settings.LinkMode == 0 ? 0u : 1u;
                _camera.StartPreview(_videoHandle, _settings.Channel, streamType, linkMode);
            });
            _logger.Success("相机连接成功，实时预览已开启");
            StatusMessageText.Text = "预览中";
            SetupBrightnessTimer();
        }
        catch (Exception ex)
        {
            _logger.Error(ex.Message);
            StatusMessageText.Text = "连接 / 预览失败";
        }
        finally
        {
            SetBusy(false);
            UpdateStatus();
        }
    }

    private async Task DisconnectAsync()
    {
        SetBusy(true);
        try
        {
            await Task.Run(() => _camera.Logout());
            _logger.Info("相机已断开");
            StatusMessageText.Text = "已断开";
            SetupBrightnessTimer();
        }
        catch (Exception ex)
        {
            _logger.Error(ex.Message);
        }
        finally
        {
            SetBusy(false);
            UpdateStatus();
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        BtnConnect.IsEnabled = !busy;
        BtnSnapshot.IsEnabled = !busy && _camera.IsPreviewing;
        BtnRecord.IsEnabled = !busy && _camera.IsPreviewing;
    }

    #endregion

    #region 抓图 / 录像 / 目录

    private async void BtnSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (!_camera.IsPreviewing) return;
        ReadUiToSettings();
        string file = Path.Combine(_settings.CaptureDirectory, $"Etch_{DateTime.Now:yyyyMMdd_HHmmss_fff}.jpg");
        try
        {
            await Task.Run(() => _camera.CaptureJpeg(file));
            _logger.Success($"抓图已保存：{Path.GetFileName(file)}");
        }
        catch (Exception ex)
        {
            _logger.Error(ex.Message);
        }
    }

    private async void BtnRecord_Click(object sender, RoutedEventArgs e)
    {
        if (!_camera.IsPreviewing) return;
        ReadUiToSettings();
        if (_camera.IsRecording)
        {
            try
            {
                await Task.Run(() => _camera.StopRecord());
                BtnRecord.Content = "开始录像";
            }
            catch (Exception ex)
            {
                _logger.Error(ex.Message);
            }
            return;
        }

        string file = Path.Combine(_settings.CaptureDirectory, $"Etch_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");
        try
        {
            await Task.Run(() => _camera.StartRecord(file));
            BtnRecord.Content = "停止录像";
        }
        catch (Exception ex)
        {
            _logger.Error(ex.Message);
        }
    }

    private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        ReadUiToSettings();
        string dir = _settings.CaptureDirectory;
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
    }

    private void BtnBrowseSdk_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "选择包含 HCNetSDK.dll 的 SDK 库文件目录",
            SelectedPath = SdkPathBox.Text
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            SdkPathBox.Text = dialog.SelectedPath;
    }

    private void BtnBrowseCapture_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "选择抓图与录像保存目录",
            SelectedPath = CapturePathBox.Text
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            CapturePathBox.Text = dialog.SelectedPath;
    }

    #endregion

    #region 亮度采样

    private void BrightnessOptions_Changed(object sender, RoutedEventArgs e)
    {
        ReadUiToSettings();
        SetupBrightnessTimer();
        UpdateStatus();
    }

    private void SetupBrightnessTimer()
    {
        _brightnessTimer?.Stop();
        _brightnessTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(Math.Max(1000, _settings.BrightnessIntervalMs))
        };
        _brightnessTimer.Tick += BrightnessTimer_Tick;
        if (_settings.BrightnessEnabled && _camera.IsPreviewing) _brightnessTimer.Start();
    }

    private async void BrightnessTimer_Tick(object sender, EventArgs e)
    {
        if (_brightnessBusy || !_camera.IsPreviewing) return;
        _brightnessBusy = true;
        try
        {
            byte[] jpeg = await Task.Run(() => _camera.CaptureJpegBytes());
            if (jpeg.Length == 0) return;

            double brightness = await Task.Run(() => ComputeCenterBrightness(jpeg));
            BrightnessBar.Value = Math.Min(255, brightness);
            BrightnessText.Text = $"平均亮度：{brightness:F1} / 255";

            bool beamOn = brightness >= _settings.BeamOnThreshold;
            BeamStateText.Text = beamOn ? "离子束状态：发光" : "离子束状态：未发光";
            BeamStateText.Foreground = new SolidColorBrush(beamOn
                ? System.Windows.Media.Color.FromRgb(0x5E, 0xD6, 0x8C)
                : System.Windows.Media.Color.FromRgb(0x8F, 0xA6, 0xBC));
        }
        catch (Exception ex)
        {
            _logger.Warn("亮度采样失败：" + ex.Message);
        }
        finally
        {
            _brightnessBusy = false;
        }
    }

    /// <summary>取画面中心 60% 区域的平均灰度，步长采样以保证 800 万像素下实时性。</summary>
    private static double ComputeCenterBrightness(byte[] jpeg)
    {
        using var stream = new MemoryStream(jpeg);
        using var bitmap = new Bitmap(stream);

        int x0 = bitmap.Width / 5;
        int y0 = bitmap.Height / 5;
        int width = bitmap.Width * 3 / 5;
        int height = bitmap.Height * 3 / 5;
        int step = Math.Max(1, Math.Min(width, height) / 80);

        long sum = 0;
        int count = 0;
        for (int y = y0; y < y0 + height; y += step)
        {
            for (int x = x0; x < x0 + width; x += step)
            {
                System.Drawing.Color pixel = bitmap.GetPixel(x, y);
                sum += (int)(0.299 * pixel.R + 0.587 * pixel.G + 0.114 * pixel.B);
                count++;
            }
        }
        return count == 0 ? 0 : (double)sum / count;
    }

    #endregion

    #region 显示与配置

    private void UpdateStatus()
    {
        StatusDot.Fill = new SolidColorBrush(_camera.IsPreviewing
            ? System.Windows.Media.Color.FromRgb(0x5E, 0xD6, 0x8C)
            : _camera.IsLoggedIn
                ? System.Windows.Media.Color.FromRgb(0xF5, 0xC1, 0x8A)
                : System.Windows.Media.Color.FromRgb(0x6B, 0x77, 0x85));

        ConnectionStatusText.Text = _camera.IsPreviewing ? "预览中" : _camera.IsLoggedIn ? "已连接" : "未连接";
        SdkStatusText.Text = _camera.IsSdkInitialized ? "已初始化" : "未初始化";
        LoginStatusText.Text = _camera.IsLoggedIn ? $"已登录（UserID={_camera.UserId}）" : "未登录";
        PreviewStatusText.Text = _camera.IsPreviewing ? $"预览中（RealHandle={_camera.RealHandle}）" : "未开启";
        SerialText.Text = _camera.DeviceSerial;
        HandleText.Text = $"User={_camera.UserId} / Real={_camera.RealHandle}";
        BtnConnect.Content = _camera.IsLoggedIn ? "断开相机并停止预览" : "连接相机并开始预览";
        BtnSnapshot.IsEnabled = _camera.IsPreviewing && !_busy;
        BtnRecord.IsEnabled = _camera.IsPreviewing && !_busy;
        if (!_camera.IsPreviewing) BtnRecord.Content = "开始录像";
    }

    private void ApplySettingsToUi()
    {
        IpBox.Text = _settings.Ip;
        PortBox.Text = _settings.Port.ToString();
        UserBox.Text = _settings.UserName;
        PwdBox.Password = _settings.Password;
        ChannelBox.Text = _settings.Channel.ToString();
        StreamCombo.SelectedIndex = _settings.StreamType == 0 ? 0 : 1;
        LinkCombo.SelectedIndex = _settings.LinkMode == 0 ? 0 : 1;
        SdkPathBox.Text = _settings.SdkDirectory;
        CapturePathBox.Text = _settings.CaptureDirectory;
        ChkBrightness.IsChecked = _settings.BrightnessEnabled;
        IntervalBox.Text = _settings.BrightnessIntervalMs.ToString();
        ThresholdBox.Text = _settings.BeamOnThreshold.ToString("0");
    }

    private void ReadUiToSettings()
    {
        _settings.Ip = IpBox.Text.Trim();
        _settings.Port = int.TryParse(PortBox.Text.Trim(), out int port) ? port : 8000;
        _settings.UserName = UserBox.Text.Trim();
        _settings.Password = PwdBox.Password;
        _settings.Channel = int.TryParse(ChannelBox.Text.Trim(), out int channel) ? channel : 1;
        _settings.StreamType = StreamCombo.SelectedIndex == 1 ? 1 : 0;
        _settings.LinkMode = LinkCombo.SelectedIndex == 1 ? 1 : 0;
        _settings.SdkDirectory = SdkPathBox.Text.Trim();
        _settings.CaptureDirectory = CapturePathBox.Text.Trim();
        _settings.BrightnessEnabled = ChkBrightness.IsChecked == true;
        _settings.BrightnessIntervalMs = int.TryParse(IntervalBox.Text.Trim(), out int interval) ? Math.Max(1000, interval) : 5000;
        _settings.BeamOnThreshold = double.TryParse(ThresholdBox.Text.Trim(), out double threshold) ? threshold : 80;
        _settings.Save();
    }

    private void VideoBorder_PreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2) return;
        if (!_fullScreen)
        {
            _fullScreen = true;
            SidebarPanel.Visibility = Visibility.Collapsed;
            WindowState = System.Windows.WindowState.Maximized;
        }
        else
        {
            _fullScreen = false;
            SidebarPanel.Visibility = Visibility.Visible;
            WindowState = System.Windows.WindowState.Normal;
        }
    }

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        _clockTimer?.Stop();
        _brightnessTimer?.Stop();
        try { ReadUiToSettings(); } catch { /* 关闭时忽略配置写入异常 */ }
        try { _camera.Dispose(); } catch { /* 关闭时忽略 SDK 清理异常 */ }
    }

    #endregion

    #region 自绘标题栏：拖动 / 控制按钮

    private bool _dragging;
    private System.Windows.Point _dragStart;

    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is System.Windows.Controls.Button) return;
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        _dragging = true;
        _dragStart = e.GetPosition(this);
        TitleBar.CaptureMouse();
    }

    private void TitleBar_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _dragging = false;
        TitleBar.ReleaseMouseCapture();
    }

    private void TitleBar_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_dragging) return;
        if (WindowState == System.Windows.WindowState.Maximized)
        {
            WindowState = System.Windows.WindowState.Normal;
        }
        var pos = e.GetPosition(this);
        Left += pos.X - _dragStart.X;
        Top += pos.Y - _dragStart.Y;
    }

    private void BtnMinimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = System.Windows.WindowState.Minimized;
    }

    private void BtnMaximize_Click(object sender, RoutedEventArgs e)
    {
        ToggleMaximize();
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == System.Windows.WindowState.Maximized
            ? System.Windows.WindowState.Normal
            : System.Windows.WindowState.Maximized;
    }

    private void Window_StateChanged(object sender, EventArgs e)
    {
        if (MaximizeIcon == null) return;
        MaximizeIcon.Data = WindowState == System.Windows.WindowState.Maximized
            ? System.Windows.Media.Geometry.Parse("M0,2 L7,2 L7,9 L0,9 Z M3,0 L10,0 L10,7 L3,7 Z")
            : System.Windows.Media.Geometry.Parse("M1,1 L10,1 L10,9 L1,9 Z");
    }

    #endregion
}
