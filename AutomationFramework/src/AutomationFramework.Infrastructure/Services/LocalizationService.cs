using System.Globalization;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Services;

/// <summary>
/// 内置中英文词条的多语言服务，支持运行时切换、格式化与重新加载。
/// </summary>
public sealed class LocalizationService : ILocalizationService
{
    private static readonly AppLanguage[] Languages = { AppLanguage.Chinese, AppLanguage.English };

    private static readonly IReadOnlyDictionary<AppLanguage, Dictionary<string, string>> BuiltInResources =
        new Dictionary<AppLanguage, Dictionary<string, string>>
        {
            [AppLanguage.Chinese] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["App.Title"] = "通用自动化设备上位机框架",
                ["Ok"] = "确定",
                ["Cancel"] = "取消",
                ["Yes"] = "是",
                ["No"] = "否",
                ["Save"] = "保存",
                ["Delete"] = "删除",
                ["Add"] = "新增",
                ["Edit"] = "编辑",
                ["Close"] = "关闭",
                ["Apply"] = "应用",
                ["Refresh"] = "刷新",
                ["Search"] = "搜索",
                ["Export"] = "导出",
                ["Import"] = "导入",
                ["Start"] = "启动",
                ["Stop"] = "停止",
                ["Pause"] = "暂停",
                ["Reset"] = "复位",
                ["Connect"] = "连接",
                ["Disconnect"] = "断开",
                ["Settings"] = "设置",
                ["Devices"] = "设备",
                ["Device"] = "设备",
                ["Alarms"] = "报警",
                ["Alarm"] = "报警",
                ["Recipes"] = "配方",
                ["Recipe"] = "配方",
                ["Logs"] = "日志",
                ["Data"] = "数据",
                ["Users"] = "用户",
                ["User"] = "用户",
                ["Report"] = "报表",
                ["Monitoring"] = "监控",
                ["Maintenance"] = "维护",
                ["Dashboard"] = "总览",
                ["History"] = "历史",
                ["Current"] = "当前",
                ["Language"] = "语言",
                ["Theme"] = "主题",
                ["Login"] = "登录",
                ["Logout"] = "退出登录",
                ["SignIn"] = "登录",
                ["SignOut"] = "退出",
                ["UserName"] = "用户名",
                ["Password"] = "密码",
                ["Permission"] = "权限",
                ["Status"] = "状态",
                ["Time"] = "时间",
                ["Value"] = "数值",
                ["Name"] = "名称",
                ["Description"] = "描述",
                ["Administrator"] = "管理员",
                ["Engineer"] = "工程师",
                ["Operator"] = "操作员",
                ["Simulation"] = "模拟",
                ["Real"] = "实机",
                ["Active"] = "激活",
                ["Inactive"] = "未激活",
                ["Idle"] = "空闲",
                ["Running"] = "运行中",
                ["Fault"] = "故障",
                ["Ready"] = "就绪",
                ["NotReady"] = "未就绪",
                ["EmergencyStop"] = "急停",
                ["Warning"] = "警告",
                ["Error"] = "错误",
                ["Information"] = "信息",
                ["Success"] = "成功",
                ["Failed"] = "失败",
                ["NoData"] = "暂无数据",
                ["ConfirmDelete"] = "确定要删除“{0}”吗？",
                ["Welcome"] = "欢迎，{0}！",
                ["ItemsCount"] = "共 {0} 条记录",
                ["InvalidCredential"] = "用户名或密码错误。",
                ["LanguageChanged"] = "语言已切换为{0}。",
                ["ThemeChanged"] = "主题已切换为{0}。"
            },
            [AppLanguage.English] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["App.Title"] = "Automation Framework",
                ["Ok"] = "OK",
                ["Cancel"] = "Cancel",
                ["Yes"] = "Yes",
                ["No"] = "No",
                ["Save"] = "Save",
                ["Delete"] = "Delete",
                ["Add"] = "Add",
                ["Edit"] = "Edit",
                ["Close"] = "Close",
                ["Apply"] = "Apply",
                ["Refresh"] = "Refresh",
                ["Search"] = "Search",
                ["Export"] = "Export",
                ["Import"] = "Import",
                ["Start"] = "Start",
                ["Stop"] = "Stop",
                ["Pause"] = "Pause",
                ["Reset"] = "Reset",
                ["Connect"] = "Connect",
                ["Disconnect"] = "Disconnect",
                ["Settings"] = "Settings",
                ["Devices"] = "Devices",
                ["Device"] = "Device",
                ["Alarms"] = "Alarms",
                ["Alarm"] = "Alarm",
                ["Recipes"] = "Recipes",
                ["Recipe"] = "Recipe",
                ["Logs"] = "Logs",
                ["Data"] = "Data",
                ["Users"] = "Users",
                ["User"] = "User",
                ["Report"] = "Report",
                ["Monitoring"] = "Monitoring",
                ["Maintenance"] = "Maintenance",
                ["Dashboard"] = "Dashboard",
                ["History"] = "History",
                ["Current"] = "Current",
                ["Language"] = "Language",
                ["Theme"] = "Theme",
                ["Login"] = "Login",
                ["Logout"] = "Logout",
                ["SignIn"] = "Sign in",
                ["SignOut"] = "Sign out",
                ["UserName"] = "User name",
                ["Password"] = "Password",
                ["Permission"] = "Permission",
                ["Status"] = "Status",
                ["Time"] = "Time",
                ["Value"] = "Value",
                ["Name"] = "Name",
                ["Description"] = "Description",
                ["Administrator"] = "Administrator",
                ["Engineer"] = "Engineer",
                ["Operator"] = "Operator",
                ["Simulation"] = "Simulation",
                ["Real"] = "Real",
                ["Active"] = "Active",
                ["Inactive"] = "Inactive",
                ["Idle"] = "Idle",
                ["Running"] = "Running",
                ["Fault"] = "Fault",
                ["Ready"] = "Ready",
                ["NotReady"] = "Not ready",
                ["EmergencyStop"] = "Emergency stop",
                ["Warning"] = "Warning",
                ["Error"] = "Error",
                ["Information"] = "Information",
                ["Success"] = "Success",
                ["Failed"] = "Failed",
                ["NoData"] = "No data",
                ["ConfirmDelete"] = "Are you sure to delete \"{0}\"?",
                ["Welcome"] = "Welcome, {0}!",
                ["ItemsCount"] = "{0} records in total",
                ["InvalidCredential"] = "Invalid user name or password.",
                ["LanguageChanged"] = "Language changed to {0}.",
                ["ThemeChanged"] = "Theme changed to {0}."
            }
        };

    private readonly object _gate = new();
    private readonly IFrameworkLogger? _logger;
    private Dictionary<AppLanguage, Dictionary<string, string>> _resources;
    private AppLanguage _currentLanguage;

    /// <summary>初始化多语言服务。</summary>
    /// <param name="configuration">应用配置，用于设置初始语言。</param>
    /// <param name="logger">可选框架日志。</param>
    public LocalizationService(AppConfiguration configuration, IFrameworkLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _logger = logger;
        _currentLanguage = configuration.Language;
        _resources = CloneResources();
    }

    /// <summary>判断词条是否已定义；与 <see cref="GetString"/> 的回退规则一致（当前语言 → 英文）。</summary>
    public bool Contains(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        lock (_gate)
        {
            return _resources.TryGetValue(_currentLanguage, out var current) && current.ContainsKey(key)
                || _resources.TryGetValue(AppLanguage.English, out var english) && english.ContainsKey(key);
        }
    }

    /// <summary>语言切换事件。</summary>
    public event EventHandler<AppLanguage>? LanguageChanged;

    /// <summary>当前语言。</summary>
    public AppLanguage CurrentLanguage
    {
        get
        {
            lock (_gate)
            {
                return _currentLanguage;
            }
        }
    }

    /// <summary>支持的语言集合。</summary>
    public IReadOnlyCollection<AppLanguage> SupportedLanguages => Languages;

    /// <summary>获取词条并按参数格式化；缺少词条时返回键名。</summary>
    public string GetString(string key, params object?[] arguments)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        string? template;
        lock (_gate)
        {
            if (!_resources.TryGetValue(_currentLanguage, out var current) ||
                !current.TryGetValue(key, out template))
            {
                template = _resources.TryGetValue(AppLanguage.English, out var english) &&
                           english.TryGetValue(key, out var englishValue)
                    ? englishValue
                    : key;
            }
        }

        template ??= key;
        if (arguments is null || arguments.Length == 0)
        {
            return template;
        }

        try
        {
            return string.Format(CultureInfo.CurrentCulture, template, arguments);
        }
        catch (FormatException exception)
        {
            _logger?.Log(LogLevel.Warning, $"本地化格式字符串无效：{key}", exception, source: nameof(LocalizationService));
            return template;
        }
    }

    /// <summary>切换运行时语言。</summary>
    public void ChangeLanguage(AppLanguage language)
    {
        lock (_gate)
        {
            if (_currentLanguage == language)
            {
                return;
            }

            _currentLanguage = language;
        }

        _logger?.Log(LogLevel.Information, $"语言已切换：{language}", source: nameof(LocalizationService));
        LanguageChanged?.Invoke(this, language);
    }

    /// <summary>重新加载内置词条并通知界面刷新。</summary>
    public void Reload()
    {
        AppLanguage language;
        lock (_gate)
        {
            _resources = CloneResources();
            language = _currentLanguage;
        }

        _logger?.Log(LogLevel.Information, "本地化资源已重新加载。", source: nameof(LocalizationService));
        LanguageChanged?.Invoke(this, language);
    }

    private static Dictionary<AppLanguage, Dictionary<string, string>> CloneResources()
    {
        var clone = new Dictionary<AppLanguage, Dictionary<string, string>>();
        foreach (var pair in BuiltInResources)
        {
            clone[pair.Key] = new Dictionary<string, string>(pair.Value, StringComparer.OrdinalIgnoreCase);
        }

        // 叠加主外壳与页面视图词条。
        foreach (var pair in ShellLocalization.Resources)
        {
            if (!clone.TryGetValue(pair.Key, out var target))
            {
                target = clone[pair.Key] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }

            foreach (var entry in pair.Value)
            {
                target[entry.Key] = entry.Value;
            }
        }

        return clone;
    }
}
