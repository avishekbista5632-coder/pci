using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using PCI.Application.Interfaces;
using PCI.Infrastructure.Persistence;

namespace PCI.Api.Middleware;

public class TenantResolutionMiddleware
{
    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ITenantContext tenantContext, PciDbContext db)
    {
        Guid? userId = null;
        string? email = null;

        if (context.User.Identity?.IsAuthenticated == true)
        {
            var sub = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? context.User.FindFirstValue("sub");
            if (Guid.TryParse(sub, out var parsedUserId))
            {
                userId = parsedUserId;
                email = context.User.FindFirstValue(ClaimTypes.Email)
                        ?? context.User.FindFirstValue("email");
            }
        }

        Guid? orgId = null;
        if (context.Request.RouteValues.TryGetValue("orgId", out var rawOrgId)
            && rawOrgId != null
            && Guid.TryParse(rawOrgId.ToString(), out var parsedOrgId))
        {
            if (userId == null)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            var isMember = await db.OrganizationMembers
                .AsNoTracking()
                .AnyAsync(m => m.OrganizationId == parsedOrgId && m.UserId == userId.Value && m.IsActive);

            if (!isMember)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new
                {
                    title = "Forbidden",
                    status = 403,
                    detail = "You do not have access to this organization."
                });
                return;
            }

            orgId = parsedOrgId;
        }

        tenantContext.SetContext(orgId, userId, email);
        await _next(context);
    }
}
