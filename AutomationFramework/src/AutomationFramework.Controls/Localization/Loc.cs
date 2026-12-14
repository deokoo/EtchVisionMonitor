using System.ComponentModel;
using System.Windows.Markup;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Controls.Localization;

/// <summary>
/// XAML 可绑定的本地化入口。通过 <c>{l:L 键名}</c> 取词，语言切换时自动刷新所有已绑定的文本。
/// 由组合根在启动时调用 <see cref="Initialize"/> 注入 <see cref="ILocalizationService"/>。
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    private ILocalizationService? _service;

    private Loc()
    {
    }

    /// <summary>全局单例。</summary>
    public static Loc Instance { get; } = new();

    /// <summary>当前语言是否为英文。</summary>
    public bool IsEnglish => _service?.CurrentLanguage == AppLanguage.English;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>注入本地化服务并订阅语言变化。</summary>
    public static void Initialize(ILocalizationService service)
    {
        ArgumentNullException.ThrowIfNull(service);

        lock (Instance)
        {
            if (ReferenceEquals(Instance._service, service))
            {
                return;
            }

            if (Instance._service is not null)
            {
                Instance._service.LanguageChanged -= Instance.OnLanguageChanged;
            }

            Instance._service = service;
            service.LanguageChanged += Instance.OnLanguageChanged;
        }

        Instance.RaiseChanged();
    }

    /// <summary>按键名取词；未注入服务或缺少词条时返回键名。</summary>
    public string this[string key]
    {
        get
        {
            var service = _service;
            if (service is null || string.IsNullOrEmpty(key))
            {
                return key ?? string.Empty;
            }

            return service.GetString(key);
        }
    }

    /// <summary>按键名取词并格式化。</summary>
    public string Format(string key, params object?[] arguments)
    {
        var service = _service;
        return service is null ? key : service.GetString(key, arguments);
    }

    /// <summary>枚举值本地化：<paramref name="prefix"/> + 枚举名。</summary>
    public string EnumText<TEnum>(string prefix, TEnum value) where TEnum : struct, Enum
    {
        var key = prefix + value;
        var text = this[key];
        return string.Equals(text, key, StringComparison.Ordinal) ? value.ToString() : text;
    }

    private void OnLanguageChanged(object? sender, AppLanguage language) => RaiseChanged();

    private void RaiseChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnglish)));
    }
}

/// <summary>
/// XAML 标记扩展：<c>{l:L 键名}</c>，等价于绑定到 <see cref="Loc.Instance"/> 的索引器。
/// </summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class L : MarkupExtension
{
    public L()
    {
    }

    public L(string key) => Key = key;

    /// <summary>词条键名。</summary>
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        // 词条键含点号（如 App.Title），必须走索引器路径 [键名]，否则会被解析成两级属性。
        var binding = new System.Windows.Data.Binding("[" + Key + "]")
        {
            Source = Loc.Instance,
            Mode = System.Windows.Data.BindingMode.OneWay,
            UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged
        };

        return binding.ProvideValue(serviceProvider);
    }
}
