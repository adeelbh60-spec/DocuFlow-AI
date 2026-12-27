using System.Security.Claims;
using DocuFlow.Application.Abstractions;

namespace DocuFlow.Api.Security;

public sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public bool IsAuthenticated =>
        httpContextAccessor.HttpContext?.User?.Identity?.IsAuthenticated == true;

    public string UserId
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated == true)
            {
                return user.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? user.FindFirstValue("sub")
                    ?? user.Identity.Name
                    ?? "authenticated-user";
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
