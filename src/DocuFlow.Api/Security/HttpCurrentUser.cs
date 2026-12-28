using System.Security.Claims;
using System.Text.RegularExpressions;
using DocuFlow.Application.Abstractions;

namespace DocuFlow.Api.Security;

public sealed partial class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public const string DemoSessionHeaderName = "X-Demo-Session-Id";

    [GeneratedRegex(@"^[a-zA-Z0-9\-_]{12,80}$")]
    private static partial Regex SafeSessionTokenRegex();

    public bool IsAuthenticated =>
        httpContextAccessor.HttpContext?.User?.Identity?.IsAuthenticated == true;

    public string UserId
    {
        get
        {
            var httpContext = httpContextAccessor.HttpContext;
            var user = httpContext?.User;
            if (user?.Identity?.IsAuthenticated == true)
            {
                return user.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? user.FindFirstValue("sub")
                    ?? user.Identity.Name
                    ?? "authenticated-user";
            }

            var rawSessionId = httpContext?.Request.Headers[DemoSessionHeaderName].FirstOrDefault()?.Trim();
            if (!string.IsNullOrEmpty(rawSessionId) && SafeSessionTokenRegex().IsMatch(rawSessionId))
            {
                return $"session:{rawSessionId}";
            }

            return "demo-visitor";
        }
    }

    public string DisplayName
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated == true)
            {
                return user.Identity.Name
                    ?? user.FindFirstValue(ClaimTypes.Email)
                    ?? UserId;
            }

            return "Demo Workspace User";
        }
    }

    public string IpAddress =>
        httpContextAccessor.HttpContext?.Connection?.RemoteIpAddress?.ToString() ?? "127.0.0.1";
}
