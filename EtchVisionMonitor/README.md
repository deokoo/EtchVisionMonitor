# EtchVisionMonitor — 等离子刻蚀腔室过程监控软件

基于 **.NET 6.0 + WPF** 的独立上位机软件，通过海康威视 HCNetSDK V6.1.x 接入 800 万像素微距相机，用于实时观察刻蚀腔室内离子束发光及工艺台运动，并提供抓图、录像、亮度采样与事件日志。

## 功能

- 相机连接配置：IP、端口、用户名、密码、通道、主/子码流、TCP/UDP
- 实时预览：SDK 窗口句柄渲染模式（`NET_DVR_RealPlay_V40` + `hPlayWnd`），800 万像素下 CPU 占用低
- 抓图：`NET_DVR_CaptureJPEGPicture`，文件名带毫秒时间戳，自动建目录
- 录像：`NET_DVR_SaveRealData` 直存码流（`.mp4`），可随时停止
- 离子束发光监测：按设定周期抓内存 JPEG，计算画面中心 60% 区域平均灰度，超过阈值判定为“发光”
- 运行状态与事件日志：SDK/登录/预览状态、序列号、句柄、错误码提示
- 配置持久化：`%AppData%\EtchVisionMonitor\config.json`
- 双击视频区域切换全屏

## 工程结构

```
EtchVisionMonitor.sln
EtchVisionMonitor/
  App.xaml / App.xaml.cs              应用入口与主题资源
  MainWindow.xaml / .xaml.cs          监控主界面与交互逻辑
  Models/AppSettings.cs               配置读写
  Services/SdkInterop.cs              HCNetSDK P/Invoke 声明与结构体
  Services/HikvisionCamera.cs         SDK 初始化、登录、预览、抓图、录像封装
  Services/AppLogger.cs               线程安全事件日志
  EtchVisionMonitor.csproj            项目文件（含 SDK DLL 自动复制）
```

## 编译

用 Visual Studio 2022 打开 `EtchVisionMonitor.sln`，或命令行：

```bash
dotnet build EtchVisionMonitor/EtchVisionMonitor.csproj -c Release
```

输出目录：`EtchVisionMonitor\bin\Release\net6.0-windows\`

海康 SDK 库文件已**随工程一起放在 `EtchVisionMonitor/HikSdk/` 目录**（约 82 MB，含 `HCNetSDK.dll`、`HCCore.dll`、`HCNetSDKCom` 等全部组件）。

**无需任何本机配置**——直接编译即可，构建/发布时会自动把 `HikSdk` 下的全部 DLL 及 `HCNetSDKCom` 文件夹复制到输出目录（bin），并把 `ClientDemoDll` 下的 OpenSSL 1.1 DLL 也复制到根目录。换任何电脑克隆本仓库都能直接编译运行。

仅在需要使用其他版本 SDK 时才覆盖路径（命令行参数或环境变量）：

```bash
dotnet build EtchVisionMonitor/EtchVisionMonitor.csproj -c Release /p:HikSdkDir="D:\SDK\HCNetSDK\库文件"
set HIKVISION_SDK_DIR=D:\SDK\HCNetSDK\库文件
```

（`local.props` 方式仍然支持：在工程目录放一个 `local.props` 文件并设置 `HikSdkDir` 即可固定本机覆盖路径。）

## 部署到工控机

1. 目标机需为 **64 位 Windows**，并安装 **.NET 6 Desktop Runtime**（或改用自包含发布：`dotnet publish -c Release -r win-x64 --self-contained true`）。
2. 复制整个 `bin\Release\net6.0-windows` 文件夹到工控机；不要只复制 exe，海康 SDK 依赖同目录下的 DLL 和 `HCNetSDKCom` 文件夹（文件夹名不可改）。
3. 首次启动后在界面填入相机参数并点击“连接相机并开始预览”。配置自动保存到 `%AppData%\EtchVisionMonitor\config.json`。
4. 网络相机通道号通常为 `1`；若相机接在 NVR/DVR 后面，通道号按设备起始数字通道填写。
5. 800 万像素主码流建议走千兆有线网络并使用 TCP；只看状态可切“子码流”降低带宽。

## 亮度采样说明

- 默认关闭。勾选“启用周期性亮度采样”后按设定间隔（最小 1000 ms）抓图。
- 取画面中心 60% 区域，按约 80×80 网格采样计算加权灰度（0–255）。
- “阈值”默认 80，可按现场辉光强弱调整；亮度 ≥ 阈值显示“发光”。
- 该采样与预览相互独立，不会影响 SDK 的窗口渲染。

## 常见问题

| 现象 | 处理 |
| --- | --- |
| 启动弹窗“未找到海康 SDK 运行库 / 找不到 HCNetSDK.dll” | 先完整解压压缩包再运行，不要直接在压缩包内双击 exe；确认 `HCNetSDK.dll`、`HCCore.dll`、`HCNetSDKCom` 与 exe 同级；自行编译时确认工程内 `HikSdk` 目录完整后重新生成 |
| 日志出现错误码 3（SDK 未初始化） | 检查输出目录是否有 `HCNetSDK.dll`、`HCCore.dll` 及 `HCNetSDKCom` 文件夹 |
| 错误码 7（连接失败） | 核对 IP/端口、网线、相机是否已上线 |
| 错误码 1（用户名密码错误） | 核对设备用户名密码；注意设备是否被锁定 |
| 错误码 10（接收超时） | 降低码流或切子码流，检查网络带宽 |
| 画面黑屏但 SDK 无报错 | 确认通道号正确；确认 `dwStreamType` 与主/子码流选择一致 |
| 换了 SDK 版本后初始化异常 | 删除输出目录中旧的 `HCNetSDK*.dll` 后重新生成，避免加载到 `C:\Windows\System32` 下的旧版本 |

## 已知边界

- 海康 HCNetSDK 仅支持 Windows x64 原生库，本软件为 `net6.0-windows` 单目标框架。
- 预览采用 SDK 直接渲染到 WinForms 窗口句柄，视频区域不叠加 WPF 图形元素（WPF/WinForms 空气域限制）。
- 配置文件中的密码为明文存储，适合离线工控机环境；如需安全要求，可接入 Windows DPAPI 加密。
- 本次仅完成编译验证；实际相机连接、取流与抓图需在接入真实设备后现场确认。
