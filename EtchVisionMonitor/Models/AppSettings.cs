using System.IO;
using System.Text.Json;

namespace EtchVisionMonitor.Models;

/// <summary>软件配置，保存于 %AppData%\EtchVisionMonitor\config.json</summary>
internal sealed class AppSettings
{
    public string Ip { get; set; } = "192.168.1.64";
    public int Port { get; set; } = 8000;
    public string UserName { get; set; } = "admin";
    public string Password { get; set; } = string.Empty;
    public int Channel { get; set; } = 1;
    public int StreamType { get; set; } = 0;
    public int LinkMode { get; set; } = 0;
    public string SdkDirectory { get; set; } = AppContext.BaseDirectory;
    public string CaptureDirectory { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "EtchVisionMonitor");
    public bool BrightnessEnabled { get; set; } = false;
    public int BrightnessIntervalMs { get; set; } = 5000;
    public double BeamOnThreshold { get; set; } = 80;

    private static string ConfigPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "EtchVisionMonitor", "config.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(ConfigPath)) return new AppSettings();
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(ConfigPath));
            return settings ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            string dir = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("保存配置失败：" + ex.Message);
        }
    }
}
