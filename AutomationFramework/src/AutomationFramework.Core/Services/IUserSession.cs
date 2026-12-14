using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;

namespace AutomationFramework.Core.Services;

/// <summary>当前登录用户与权限会话</summary>
public interface IUserSession
{
    UserInfo? CurrentUser { get; }
    bool IsAuthenticated { get; }
    bool HasPermission(PermissionLevel required);

    Task<bool> SignInAsync(string userName, string password, CancellationToken cancellationToken = default);
    Task SignOutAsync(CancellationToken cancellationToken = default);

    event EventHandler<UserInfo?>? UserChanged;
}
