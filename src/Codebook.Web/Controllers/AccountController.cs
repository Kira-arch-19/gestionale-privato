using Codebook.Infrastructure;
using Codebook.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Codebook.Web.Controllers;

[Route("account")]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountController(SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users) : Controller
{
    [AllowAnonymous, HttpGet("login")]
    public IActionResult Login(string? returnUrl = null)
        => User.Identity?.IsAuthenticated == true
            ? RedirectToAction("Index","Home")
            : View(new LoginInput { ReturnUrl = returnUrl });

    [AllowAnonymous, HttpPost("login")]
    public async Task<IActionResult> Login(LoginInput input)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index","Home");
        if (!ModelState.IsValid) return View(input);
        var user = await users.FindByEmailAsync(input.Email.Trim());
        if (user is null || !user.IsActive)
            return FailedLogin(input);

        var result = await signIn.PasswordSignInAsync(user,input.Password,false,lockoutOnFailure:true);
        if (!result.Succeeded) return FailedLogin(input);

        if (user.MustChangePassword) return RedirectToAction(nameof(Password));
        return !string.IsNullOrEmpty(input.ReturnUrl) && Url.IsLocalUrl(input.ReturnUrl)
            ? LocalRedirect(input.ReturnUrl) : RedirectToAction("Index","Home");
    }

    private IActionResult FailedLogin(LoginInput input)
    {
        ModelState.AddModelError("", "Accesso non riuscito. Verifica le credenziali oppure contatta l’amministratore.");
        return View("Login",input);
    }

    [HttpGet("profilo")]
    public async Task<IActionResult> Profile()
    {
        var current = await users.GetUserAsync(User);
        if (current is null) return Challenge();
        return View(new EmployeeEditInput { DisplayName = current.DisplayName ?? "" });
    }

    [HttpPost("profilo")]
    public async Task<IActionResult> Profile(EmployeeEditInput input)
    {
        if (!ModelState.IsValid) return View(input);
        var current = await users.GetUserAsync(User);
        if (current is null) return Challenge();
        current.DisplayName = input.DisplayName.Trim();
        var result = await users.UpdateAsync(current);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError("",error.Description);
            return View(input);
        }
        TempData["Notice"] = "Nome aggiornato.";
        return RedirectToAction(nameof(Profile));
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [HttpGet("password")]
    public IActionResult Password() => View(new PasswordInput());

    [HttpPost("password")]
    public async Task<IActionResult> Password(PasswordInput input)
    {
        if (!ModelState.IsValid) return View(input);
        if (input.CurrentPassword == input.NewPassword)
        {
            ModelState.AddModelError(nameof(input.NewPassword),"Scegli una password diversa da quella attuale.");
            return View(input);
        }

        var user = await users.GetUserAsync(User);
        if (user is null || !user.IsActive) return Challenge();
        // Keep the flag and password change in the same Identity update.
        // On failed validation or concurrency failure the flag is not persisted.
        user.MustChangePassword = false;
        var result = await users.ChangePasswordAsync(user,input.CurrentPassword,input.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError("",error.Description);
            return View(input);
        }
        await signIn.RefreshSignInAsync(user);
        TempData["Notice"] = "Password aggiornata.";
        return RedirectToAction("Index","Home");
    }

    [HttpGet("denied")]
    public IActionResult Denied()
    {
        Response.StatusCode = 403;
        return View();
    }
}
