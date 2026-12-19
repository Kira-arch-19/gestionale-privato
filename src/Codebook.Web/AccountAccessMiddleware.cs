using Codebook.Infrastructure;
using Microsoft.AspNetCore.Identity;
using System.Security.Claims;

namespace Codebook.Web;

/// <summary>
/// Validates account status and the current security stamp at each authenticated request.
/// Forced password changes are enforced server-side, including POST requests and direct URLs.
/// </summary>
public sealed class AccountAccessMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, SignInManager<ApplicationUser> signIn)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        context.Response.Headers["Cache-Control"] = "no-store";
        var user = await signIn.ValidateSecurityStampAsync(context.User);
        if (user is null || !user.IsActive)
        {
            await signIn.SignOutAsync();
            context.User = new ClaimsPrincipal(new ClaimsIdentity());
            if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            {
                context.Response.Redirect(context.Request.PathBase.Add(new PathString("/account/login")).Value!);
            }
            else
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            }
            return;
        }

        context.Items["Codebook.DisplayName"] = user.DisplayName;
        context.Items["Codebook.MustChangePassword"] = user.MustChangePassword;
        if (user.MustChangePassword)
        {
            var controller = context.Request.RouteValues["controller"]?.ToString();
            var action = context.Request.RouteValues["action"]?.ToString();
            var isAllowed = string.Equals(controller,"Account",StringComparison.OrdinalIgnoreCase)
                && (string.Equals(action,"Password",StringComparison.OrdinalIgnoreCase)
                    || string.Equals(action,"Logout",StringComparison.OrdinalIgnoreCase));
            if (!isAllowed)
            {
                if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
                    context.Response.Redirect(context.Request.PathBase.Add(new PathString("/account/password")).Value!);
                else
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
        }

        await next(context);
    }
}
