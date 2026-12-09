using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace EtchVisionMonitor.Services;

/// <summary>
/// 海康网络相机封装：SDK 初始化、登录、窗口句柄预览、抓图、录像。
/// 所有方法由 UI 线程在 Task 中调用；P/Invoke 返回 < 0 / false 时读取 NET_DVR_GetLastError。
/// </summary>
internal sealed class HikvisionCamera : IDisposable
{
    private const int JpegBufferSize = 12 * 1024 * 1024; // 800 万像素 JPEG 上限预留

    private readonly Action<string> _log;
    private bool _sdkInitialized;
    private bool _disposed;
    private int _channel;

    public HikvisionCamera(Action<string> log)
    {
        _log = log;
    }

    public int UserId { get; private set; } = -1;
    public int RealHandle { get; private set; } = -1;
    public string DeviceSerial { get; private set; } = "-";
    public bool IsLoggedIn => UserId >= 0;
    public bool IsPreviewing => RealHandle >= 0;
    public bool IsSdkInitialized => _sdkInitialized;
    public bool IsRecording => _recording;

    private string Error(string operation)
    {
        uint code = Sdk.NET_DVR_GetLastError();
        return $"{operation} 失败，错误码 {code}（{Sdk.DescribeError(code)}）";
    }

    /// <summary>设置 SDK 组件目录并初始化，必须在任何登录/预览之前调用。</summary>
    public void Initialize(string sdkDirectory)
    {
        if (_sdkInitialized) return;

        if (!string.IsNullOrWhiteSpace(sdkDirectory) && Directory.Exists(sdkDirectory))
        {
            var cfg = new Sdk.NET_DVR_LOCAL_SDK_PATH
            {
                sPath = new byte[Sdk.NET_SDK_MAX_FILE_PATH],
                byRes = new byte[128]
            };
            byte[] pathBytes = Encoding.Default.GetBytes(sdkDirectory.TrimEnd('\\', '/'));
            if (pathBytes.Length >= cfg.sPath.Length)
                Array.Resize(ref pathBytes, cfg.sPath.Length - 1);
            pathBytes.CopyTo(cfg.sPath, 0);

            IntPtr ptr = Marshal.AllocHGlobal(Marshal.SizeOf(cfg));
            try
            {
                Marshal.StructureToPtr(cfg, ptr, false);
                if (!Sdk.NET_DVR_SetSDKInitCfg(Sdk.NET_SDK_INIT_CFG_SDK_PATH, ptr))
                    _log("警告：NET_DVR_SetSDKInitCfg 设置组件目录未成功，将使用默认加载路径");
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        if (!Sdk.NET_DVR_Init())
            throw new InvalidOperationException(Error("NET_DVR_Init"));

        _sdkInitialized = true;
        string logDir = Path.Combine(AppContext.BaseDirectory, "SdkLog");
        Sdk.NET_DVR_SetLogToFile(3, logDir, true);
        _log("SDK 初始化完成");
    }

    public void Login(string ip, ushort port, string userName, string password)
    {
        if (!_sdkInitialized)
            throw new InvalidOperationException("SDK 尚未初始化");
        if (IsLoggedIn)
            throw new InvalidOperationException("相机已经登录");

        var login = new Sdk.NET_DVR_USER_LOGIN_INFO
        {
            sDeviceAddress = new byte[129],
            sUserName = new byte[64],
            sPassword = new byte[64],
            byRes3 = new byte[119],
            wPort = port,
            bUseAsynLogin = false,
            byUseTransport = 0,
            byLoginMode = 0,
            byHttps = 0,
            cbLoginResult = IntPtr.Zero,
            pUser = IntPtr.Zero
        };

        CopyToFixed(Encoding.Default.GetBytes(ip ?? string.Empty), login.sDeviceAddress);
        CopyToFixed(Encoding.Default.GetBytes(userName ?? string.Empty), login.sUserName);
        CopyToFixed(Encoding.Default.GetBytes(password ?? string.Empty), login.sPassword);

        var deviceInfo = new Sdk.NET_DVR_DEVICEINFO_V40
        {
            byRes2 = new byte[243],
            struDeviceV30 = new Sdk.NET_DVR_DEVICEINFO_V30
            {
                sSerialNumber = new byte[Sdk.SERIALNO_LEN],
                byRes2 = new byte[9]
            }
        };

        UserId = Sdk.NET_DVR_Login_V40(ref login, ref deviceInfo);
        if (UserId < 0)
            throw new InvalidOperationException(Error("NET_DVR_Login_V40"));

        DeviceSerial = Encoding.Default.GetString(deviceInfo.struDeviceV30.sSerialNumber).TrimEnd('\0');
        if (string.IsNullOrWhiteSpace(DeviceSerial)) DeviceSerial = "-";
        _log($"登录成功，UserID={UserId}，序列号={DeviceSerial}");
    }

    /// <summary>以窗口句柄模式开启实时预览（800 万像素主码流推荐方式，CPU 占用最低）。</summary>
    public void StartPreview(IntPtr hPlayWnd, int channel, uint streamType, uint linkMode = 0)
    {
        if (!IsLoggedIn)
            throw new InvalidOperationException("相机尚未登录");
        if (IsPreviewing) return;

        var info = new Sdk.NET_DVR_PREVIEWINFO
        {
            lChannel = channel,
            dwStreamType = streamType,
            dwLinkMode = linkMode,
            hPlayWnd = hPlayWnd,
            bBlocked = true,
            bPassbackRecord = false,
            byPreviewMode = 0,
            byStreamID = new byte[Sdk.STREAM_ID_LEN],
            byProtoType = 0,
            byVideoCodingType = 0,
            dwDisplayBufNum = 2,
            byNPQMode = 0,
            byRes = new byte[215]
        };

        RealHandle = Sdk.NET_DVR_RealPlay_V40(UserId, ref info, IntPtr.Zero, IntPtr.Zero);
        if (RealHandle < 0)
            throw new InvalidOperationException(Error("NET_DVR_RealPlay_V40"));

        _channel = channel;
        _log($"实时预览已启动，通道={channel}，码流={(streamType == 0 ? "主码流" : "子码流")}，RealHandle={RealHandle}");
    }

    public void StopPreview()
    {
        if (!IsPreviewing) return;
        StopRecordInternal();
        bool ok = Sdk.NET_DVR_StopRealPlay(RealHandle);
        if (!ok) _log("警告：" + Error("NET_DVR_StopRealPlay"));
        RealHandle = -1;
        _log("实时预览已停止");
    }

    public void CaptureJpeg(string filePath)
    {
        if (!IsLoggedIn) throw new InvalidOperationException("相机尚未登录");

        string dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var para = new Sdk.NET_DVR_JPEGPARA { wPicSize = 0xff, wPicQuality = 1 };
        if (!Sdk.NET_DVR_CaptureJPEGPicture(UserId, _channel, ref para, filePath))
            throw new InvalidOperationException(Error("NET_DVR_CaptureJPEGPicture"));
    }

    /// <summary>抓图到内存，用于亮度采样；返回 JPEG 字节。</summary>
    public byte[] CaptureJpegBytes()
    {
        if (!IsLoggedIn) return Array.Empty<byte>();

        var para = new Sdk.NET_DVR_JPEGPARA { wPicSize = 0xff, wPicQuality = 2 };
        byte[] buffer = new byte[JpegBufferSize];
        uint returned = 0;
        if (!Sdk.NET_DVR_CaptureJPEGPicture_NEW(UserId, _channel, ref para, buffer, (uint)buffer.Length, ref returned))
            throw new InvalidOperationException(Error("NET_DVR_CaptureJPEGPicture_NEW"));

        if (returned == 0 || returned > buffer.Length) return Array.Empty<byte>();
        var result = new byte[returned];
        Buffer.BlockCopy(buffer, 0, result, 0, (int)returned);
        return result;
    }

    public void StartRecord(string filePath)
    {
        if (!IsPreviewing) throw new InvalidOperationException("请先开启实时预览");
        string dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        if (!Sdk.NET_DVR_SaveRealData(RealHandle, filePath))
            throw new InvalidOperationException(Error("NET_DVR_SaveRealData"));
        _recording = true;
        _log($"开始录像：{filePath}");
    }

    public void StopRecord()
    {
        StopRecordInternal();
    }

    private bool _recording;

    private void StopRecordInternal()
    {
        if (!_recording || !IsPreviewing) return;
        if (!Sdk.NET_DVR_StopSaveRealData(RealHandle))
            _log("警告：" + Error("NET_DVR_StopSaveRealData"));
        _recording = false;
        _log("录像已停止");
    }

    public void Logout()
    {
        StopPreview();
        if (!IsLoggedIn) return;
        if (!Sdk.NET_DVR_Logout(UserId))
            _log("警告：" + Error("NET_DVR_Logout"));
        UserId = -1;
        DeviceSerial = "-";
        _log("相机已断开");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { Logout(); } catch { /* 退出时忽略清理异常 */ }
        if (_sdkInitialized)
        {
            Sdk.NET_DVR_Cleanup();
            _sdkInitialized = false;
            _log("SDK 已释放");
        }
    }

    private static void CopyToFixed(byte[] source, byte[] destination)
    {
        int length = Math.Min(source.Length, destination.Length - 1);
        Buffer.BlockCopy(source, 0, destination, 0, length);
    }
}
