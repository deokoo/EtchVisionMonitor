using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Services;
using AutomationFramework.Infrastructure.Devices;
using AutomationFramework.Infrastructure.Services;
using Xunit;

namespace AutomationFramework.Tests.Tests;

/// <summary>模拟 SECS/GEM 主机的请求-应答等待逻辑。</summary>
public class SimulatedSecsGemHostTests
{
    [Theory]
    [InlineData(1, 1, 2)]
    [InlineData(1, 13, 14)]
    [InlineData(2, 13, 14)]
    public async Task SendAndWaitReply_ShouldMatchReplyFunction(byte stream, byte function, byte expectedReplyFunction)
    {
        var host = new SimulatedSecsGemHost(new DeviceConfiguration
        {
            Id = "secs.test",
            Name = "测试 SECS/GEM",
            Category = DeviceCategory.SecsGem,
            Mode = DeviceMode.Simulation
        });
        await host.InitializeAsync();
        await host.ConnectAsync();

        var result = await host.SendAndWaitReplyAsync(
            new SecsMessage { Stream = stream, Function = function, ReplyExpected = true, DeviceId = 1 },
            TimeSpan.FromSeconds(3));

        Assert.True(result.IsSuccess, result.Message);
        Assert.NotNull(result.Value);
        Assert.Equal(stream, result.Value!.Stream);
        Assert.Equal(expectedReplyFunction, result.Value.Function);
    }
}

/// <summary>主外壳词条完整性：界面用到的每个枚举值在两种语言下都必须有本地化文本。</summary>
public class ShellLocalizationTests
{
    [Theory]
    [InlineData(AppLanguage.Chinese)]
    [InlineData(AppLanguage.English)]
    public void EnumTexts_ShouldCoverEveryEnumMember(AppLanguage language)
    {
        var service = CreateService(language);
        var prefixes = new (string Prefix, Type EnumType)[]
        {
            ("DeviceState.", typeof(DeviceState)),
            ("DeviceConnectionState.", typeof(DeviceConnectionState)),
            ("DeviceCategory.", typeof(DeviceCategory)),
            ("DeviceMode.", typeof(DeviceMode)),
            ("AppTheme.", typeof(AppTheme)),
            ("AppLanguage.", typeof(AppLanguage)),
            ("RecipeStatus.", typeof(RecipeStatus)),
            ("AlarmLevel.", typeof(AlarmLevel)),
            ("AlarmState.", typeof(AlarmState)),
            ("IoPointType.", typeof(IoPointType)),
            ("CameraBackend.", typeof(CameraBackend)),
            ("MotionControllerBackend.", typeof(MotionControllerBackend)),
            ("ProcessSubsystemType.", typeof(ProcessSubsystemType)),
            ("SecsGemState.", typeof(SecsGemState)),
            ("E84PortState.", typeof(E84PortState)),
            ("E84TransferState.", typeof(E84TransferState)),
            ("PermissionLevel.", typeof(PermissionLevel))
        };

        var missing = new List<string>();
        foreach (var (prefix, enumType) in prefixes)
        {
            foreach (var value in Enum.GetValues(enumType))
            {
                var text = service.GetString(prefix + value);
                if (string.IsNullOrWhiteSpace(text) || text == prefix + value)
                {
                    missing.Add(prefix + value);
                }
            }
        }

        Assert.True(missing.Count == 0, $"{language} 缺少枚举词条：{string.Join(", ", missing)}");
    }

    [Theory]
    [InlineData(AppLanguage.Chinese)]
    [InlineData(AppLanguage.English)]
    public void ShellKeys_ShouldExistInBothLanguages(AppLanguage language)
    {
        var service = CreateService(language);
        string[] keys =
        {
            "App.Title", "Nav.Title", "Nav.Settings", "Page.Dashboard", "Page.Dashboard.Subtitle", "Page.Settings.Subtitle",
            "Common.New", "Common.Save", "Common.Activate", "Common.Delete", "Common.ConnectAll", "Common.StartAll", "Common.StopAll",
            "Theme", "Language",
            "Alarm.Acknowledge", "Alarm.Clear", "Alarm.ActiveCount", "Alarm.DemoWarning", "Alarm.DemoCritical", "Alarm.DemoSource",
            "Motion.Home", "Motion.NotConfigured", "Motion.SelectAxis", "Axis.Moving", "AxisEnabled.True", "AxisHomed.False",
            "Recipe.List", "Recipe.Name", "Recipe.Version", "Recipe.Parameters", "Recipe.Steps", "Recipe.DefaultName",
            "Recipe.Step.Load", "Recipe.NewHint", "Recipe.NameRequired", "Recipe.SelectFirst", "Recipe.NoActive",
            "Io.Output", "Io.NotConfigured", "Io.NoAnalogOutput", "Io.Summary",
            "Device.Healthy", "Device.Unhealthy", "Device.ModeTip", "Devices.Summary", "Devices.SelectHint",
            "Dash.Total", "Dash.Connected", "Dash.Running", "Dash.Alarms", "Dash.Devices", "Dash.Process", "Dash.NoProcess",
            "Camera.Waiting", "Camera.NotConfigured", "Trend.LiveTitle", "Trend.Waiting", "Trend.Stats",
            "Secs.NotConfigured", "Secs.AlarmReported", "Secs.TerminalReceived",
            "E84.NotConfigured", "E84.Input", "E84.Output", "E84.Signal.LoadRequest", "E84.Signal.Valid",
            "E84.TransferLog", "E84.RequestLog", "E84.AbortLog",
            "Settings.DeviceCount", "Settings.PluginCount", "Status.Ready",
            "Mode.Global", "Mode.GlobalTip", "Mode.Switching", "Mode.Switched", "Mode.FromShell", "Mode.FromSettings",
            "User.Anonymous", "Message.ThemeChanged"
        };

        // 英文译文可能与键名相同（如 Theme、Language），因此按词条是否定义判断，而不是比较译文与键名。
        var missing = keys
            .Where(key => !service.Contains(key) || string.IsNullOrWhiteSpace(service.GetString(key)))
            .ToList();

        Assert.True(missing.Count == 0, $"{language} 缺少词条：{string.Join(", ", missing)}");
    }

    [Fact]
    public void FormatKeys_ShouldProduceFormattedText()
    {
        var service = CreateService(AppLanguage.Chinese);
        Assert.Equal("活动报警 3 条", service.GetString("Alarm.ActiveCount", 3));
        Assert.Equal("已注册设备 7 台", service.GetString("Settings.DeviceCount", 7));
        Assert.Equal("全局模式已切换为：模拟", service.GetString("Mode.Switched", service.GetString("DeviceMode.Simulation")));

        var english = CreateService(AppLanguage.English);
        Assert.Equal("3 active alarm(s)", english.GetString("Alarm.ActiveCount", 3));
        Assert.Equal("{0} devices registered", english.GetString("Settings.DeviceCount"));
    }

    private static LocalizationService CreateService(AppLanguage language)
    {
        var service = new LocalizationService(new AppConfiguration { Language = language });
        if (service.CurrentLanguage != language)
        {
            service.ChangeLanguage(language);
        }

        return service;
    }
}
