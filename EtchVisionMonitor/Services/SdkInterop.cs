using System.Runtime.InteropServices;

namespace EtchVisionMonitor.Services;

/// <summary>
/// 海康威视 HCNetSDK V6.1.x P/Invoke 声明。
/// 结构体布局按 SDK 头文件 / 官方 C# Demo 逐字段对齐，勿随意调整字段顺序。
/// </summary>
internal static class Sdk
{
    private const string DllName = "HCNetSDK.dll";

    public const int NET_DVR_SYSHEAD = 1;
    public const int NET_DVR_STREAMDATA = 2;

    // NET_SDK_INIT_CFG_TYPE
    public const int NET_SDK_INIT_CFG_SDK_PATH = 2;

    public const int STREAM_ID_LEN = 32;
    public const int SERIALNO_LEN = 48;
    public const int NET_SDK_MAX_FILE_PATH = 256;

    #region 结构体

    [StructLayout(LayoutKind.Sequential)]
    public struct NET_DVR_LOCAL_SDK_PATH
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = NET_SDK_MAX_FILE_PATH, ArraySubType = UnmanagedType.I1)]
        public byte[] sPath;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128, ArraySubType = UnmanagedType.I1)]
        public byte[] byRes;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NET_DVR_USER_LOGIN_INFO
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 129, ArraySubType = UnmanagedType.I1)]
        public byte[] sDeviceAddress;
        public byte byUseTransport;
        public ushort wPort;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64, ArraySubType = UnmanagedType.I1)]
        public byte[] sUserName;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64, ArraySubType = UnmanagedType.I1)]
        public byte[] sPassword;
        public IntPtr cbLoginResult;
        public IntPtr pUser;
        public bool bUseAsynLogin;
        public byte byProxyType;
        public byte byUseUTCTime;
        public byte byLoginMode;
        public byte byHttps;
        public int iProxyID;
        public byte byVerifyMode;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 119, ArraySubType = UnmanagedType.I1)]
        public byte[] byRes3;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NET_DVR_DEVICEINFO_V30
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = SERIALNO_LEN, ArraySubType = UnmanagedType.I1)]
        public byte[] sSerialNumber;
        public byte byAlarmInPortNum;
        public byte byAlarmOutPortNum;
        public byte byDiskNum;
        public byte byDVRType;
        public byte byChanNum;
        public byte byStartChan;
        public byte byAudioChanNum;
        public byte byIPChanNum;
        public byte byZeroChanNum;
        public byte byMainProto;
        public byte bySubProto;
        public byte bySupport;
        public byte bySupport1;
        public byte bySupport2;
        public ushort wDevType;
        public byte bySupport3;
        public byte byMultiStreamProto;
        public byte byStartDChan;
        public byte byStartDTalkChan;
        public byte byHighDChanNum;
        public byte bySupport4;
        public byte byLanguageType;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 9, ArraySubType = UnmanagedType.I1)]
        public byte[] byRes2;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NET_DVR_DEVICEINFO_V40
    {
        public NET_DVR_DEVICEINFO_V30 struDeviceV30;
        public byte bySupportLock;
        public byte byRetryLoginTime;
        public byte byPasswordLevel;
        public byte byProxyType;
        public uint dwSurplusLockTime;
        public byte byCharEncodeType;
        public byte bySupportDev5;
        public byte bySupport;
        public byte byLoginMode;
        public int dwOEMCode;
        public int iResidualValidity;
        public byte byResidualValidity;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 243, ArraySubType = UnmanagedType.I1)]
        public byte[] byRes2;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NET_DVR_PREVIEWINFO
    {
        public int lChannel;
        public uint dwStreamType;
        public uint dwLinkMode;
        public IntPtr hPlayWnd;
        public bool bBlocked;
        public bool bPassbackRecord;
        public byte byPreviewMode;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = STREAM_ID_LEN, ArraySubType = UnmanagedType.I1)]
        public byte[] byStreamID;
        public byte byProtoType;
        public byte byRes1;
        public byte byVideoCodingType;
        public uint dwDisplayBufNum;
        public byte byNPQMode;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 215, ArraySubType = UnmanagedType.I1)]
        public byte[] byRes;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NET_DVR_JPEGPARA
    {
        public ushort wPicSize;     // 0xff = 使用当前码流分辨率
        public ushort wPicQuality;  // 0-最好 1-较好 2-一般
    }

    #endregion

    #region 初始化 / 日志

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern bool NET_DVR_Init();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern bool NET_DVR_Cleanup();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern bool NET_DVR_SetSDKInitCfg(int enumType, IntPtr lpInBuff);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    public static extern bool NET_DVR_SetLogToFile(int bLogEnable, string strLogDir, bool bAutoDel);

    #endregion

    #region 登录 / 预览 / 抓图 / 录像

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern int NET_DVR_Login_V40(ref NET_DVR_USER_LOGIN_INFO pLoginInfo, ref NET_DVR_DEVICEINFO_V40 lpDeviceInfo);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern bool NET_DVR_Logout(int iUserID);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern int NET_DVR_RealPlay_V40(int iUserID, ref NET_DVR_PREVIEWINFO lpPreviewInfo, IntPtr fRealDataCallBack, IntPtr pUser);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern bool NET_DVR_StopRealPlay(int iRealHandle);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    public static extern bool NET_DVR_CaptureJPEGPicture(int lUserID, int lChannel, ref NET_DVR_JPEGPARA lpJpegPara, string sPicFileName);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern bool NET_DVR_CaptureJPEGPicture_NEW(int lUserID, int lChannel, ref NET_DVR_JPEGPARA lpJpegPara, byte[] sJpegPicBuffer, uint dwPicSize, ref uint lpSizeReturned);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    public static extern bool NET_DVR_SaveRealData(int lRealHandle, string sFileName);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern bool NET_DVR_StopSaveRealData(int lRealHandle);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern uint NET_DVR_GetLastError();

    #endregion

    /// <summary>常用错误码说明，未列出的错误码请查阅 HCNetSDK 开发文档。</summary>
    public static string DescribeError(uint code) => code switch
    {
        1 => "用户名或密码错误",
        3 => "SDK 尚未初始化",
        5 => "连接数超过设备上限",
        7 => "连接设备失败（检查 IP/端口/网线）",
        10 => "接收数据超时（检查网络带宽）",
        43 => "缓冲区不足",
        _ => "SDK 错误码"
    };
}
