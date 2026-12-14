using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Services;

/// <summary>
/// 基于内置演示账号的用户会话：admin/admin、operator/operator、engineer/engineer。
/// </summary>
public sealed class UserSession : IUserSession
{
    private static readonly (string UserName, string DisplayName, string Password, PermissionLevel Permission)[] DemoUsers =
    {
        ("admin", "系统管理员", "admin", PermissionLevel.Administrator),
        ("operator", "操作员", "operator", PermissionLevel.Operator),
        ("engineer", "工程师", "engineer", PermissionLevel.Engineer)
    };

    private readonly object _gate = new();
    private readonly IFrameworkLogger? _logger;
    private readonly IAuditLogger? _auditLogger;
    private UserInfo? _currentUser;

    /// <summary>初始化用户会话。</summary>
    /// <param name="logger">可选框架日志。</param>
    /// <param name="auditLogger">可选审计记录器，登录与退出会尽力写入审计。</param>
    public UserSession(IFrameworkLogger? logger = null, IAuditLogger? auditLogger = null)
    {
        _logger = logger;
        _auditLogger = auditLogger;
    }

    /// <summary>用户登录或退出时触发。</summary>
    public event EventHandler<UserInfo?>? UserChanged;

    /// <summary>当前登录用户。</summary>
    public UserInfo? CurrentUser
    {
        get
        {
            lock (_gate)
            {
                return _currentUser;
            }
        }
    }

    /// <summary>是否已登录。</summary>
    public bool IsAuthenticated => CurrentUser is not null;

    /// <summary>检查当前用户权限是否不低于要求级别。</summary>
    public bool HasPermission(PermissionLevel required)
    {
        var user = CurrentUser;
        return user is not null && (int)user.Permission >= (int)required;
    }

    /// <summary>使用内置演示账号登录。</summary>
    public async Task<bool> SignInAsync(string userName, string password, CancellationToken cancellationToken = default)
    {
        var name = userName?.Trim() ?? string.Empty;
        var demo = Array.Find(DemoUsers, item =>
            string.Equals(item.UserName, name, StringComparison.OrdinalIgnoreCase));

        if (demo.UserName is null || !string.Equals(demo.Password, password ?? string.Empty, StringComparison.Ordinal))
        {
            _logger?.Log(LogLevel.Warning, $"用户登录失败：{name}", source: nameof(UserSession));
            return false;
        }

        var user = new UserInfo
        {
            Id = $"demo-{demo.UserName}",
            UserName = demo.UserName,
            DisplayName = demo.DisplayName,
            Permission = demo.Permission
        };

        lock (_gate)
        {
            _currentUser = user;
        }

        await WriteAuditAsync(user.UserName, "SignIn", "System", cancellationToken).ConfigureAwait(false);
        _logger?.Log(LogLevel.Information, $"用户已登录：{user.UserName}", source: nameof(UserSession));
        UserChanged?.Invoke(this, user);
        return true;
    }

    /// <summary>退出登录并清除当前用户。</summary>
    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        UserInfo? previous;
        lock (_gate)
        {
            previous = _currentUser;
            _currentUser = null;
        }

        await WriteAuditAsync(previous?.UserName ?? "unknown", "SignOut", "System", cancellationToken)
            .ConfigureAwait(false);
        _logger?.Log(LogLevel.Information, "用户已退出登录。", source: nameof(UserSession));
        UserChanged?.Invoke(this, null);
    }

    private async Task WriteAuditAsync(string user, string action, string target, CancellationToken cancellationToken)
    {
        if (_auditLogger is null)
        {
            return;
        }

        try
        {
            await _auditLogger.WriteAsync(new AuditEntry
            {
                User = user,
                Action = action,
                Target = target,
                Details = $"权限会话事件：{action}",
                Timestamp = DateTimeOffset.UtcNow
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // 审计失败不能阻止登录/退出流程。
            _logger?.Log(LogLevel.Warning, $"写入审计失败：{exception.Message}", exception, source: nameof(UserSession));
        }
    }
}
