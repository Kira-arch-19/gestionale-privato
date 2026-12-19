using Codebook.Application;
using Codebook.Infrastructure;
using Codebook.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Codebook.Web.Controllers;

[Authorize(Roles = Roles.Owner)]
[Route("dipendenti")]
public sealed class EmployeesController(UserManager<ApplicationUser> users, CodebookDbContext db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var current = await users.GetUserAsync(User);
        if (current is null) return Challenge();
        ViewData["CurrentEmail"] = current.Email;
        ViewData["CurrentName"] = current.DisplayName;
        var employees = await users.GetUsersInRoleAsync(Roles.Employee);
        var rows = new List<EmployeeRow>();
        foreach (var employee in employees.OrderBy(x => x.DisplayName ?? x.Email))
        {
            if (await users.IsInRoleAsync(employee,Roles.Owner)) continue;
            rows.Add(new EmployeeRow(employee.Id,employee.Email ?? "",employee.DisplayName,
                employee.IsActive,employee.MustChangePassword,await users.IsLockedOutAsync(employee)));
        }
        return View(rows);
    }

    [HttpGet("nuovo")]
    public IActionResult Create() => View(new EmployeeInput());

    [HttpPost("nuovo")]
    public async Task<IActionResult> Create(EmployeeInput input)
    {
        if (string.IsNullOrWhiteSpace(input.DisplayName))
            ModelState.AddModelError(nameof(input.DisplayName),"Inserisci il nome del dipendente.");
        if (!ModelState.IsValid) return View(input);

        var email = input.Email.Trim();
        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            EmailConfirmed = true,
            DisplayName = input.DisplayName.Trim(),
            IsActive = true,
            MustChangePassword = true
        };
        // Creation and assignment are atomic: a failed role assignment leaves no orphaned account.
        await using var tx = await db.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        var created = await users.CreateAsync(user,input.Password);
        if (!created.Succeeded)
        {
            AddErrors(created);
            return View(input);
        }
        var assigned = await users.AddToRoleAsync(user,Roles.Employee);
        if (!assigned.Succeeded)
        {
            AddErrors(assigned);
            return View(input);
        }
        await tx.CommitAsync(HttpContext.RequestAborted);

        TempData["Notice"] = "Dipendente creato. Comunica la password temporanea in modo sicuro.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("{id:guid}/modifica")]
    public async Task<IActionResult> Edit(Guid id)
    {
        var employee = await FindManageableEmployee(id);
        if (employee is null) return NotFound();
        ViewData["EmployeeEmail"] = employee.Email;
        return View(new EmployeeEditInput { DisplayName = employee.DisplayName ?? "" });
    }

    [HttpPost("{id:guid}/modifica")]
    public async Task<IActionResult> Edit(Guid id, EmployeeEditInput input)
    {
        var employee = await FindManageableEmployee(id);
        if (employee is null) return NotFound();
        ViewData["EmployeeEmail"] = employee.Email;
        if (string.IsNullOrWhiteSpace(input.DisplayName))
            ModelState.AddModelError(nameof(input.DisplayName),"Inserisci il nome del dipendente.");
        if (!ModelState.IsValid) return View(input);
        employee.DisplayName = input.DisplayName.Trim();
        var result = await users.UpdateAsync(employee);
        if (!result.Succeeded)
        {
            AddErrors(result);
            return View(input);
        }
        TempData["Notice"] = "Dipendente aggiornato.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:guid}/disattiva")]
    public async Task<IActionResult> Deactivate(Guid id) => await SetActive(id,false);

    [HttpPost("{id:guid}/attiva")]
    public async Task<IActionResult> Activate(Guid id) => await SetActive(id,true);

    private async Task<IActionResult> SetActive(Guid id, bool active)
    {
        var employee = await FindManageableEmployee(id);
        if (employee is null) return NotFound();
        // Updates account state and invalidates previous authentication cookies together.
        employee.IsActive = active;
        var result = await users.UpdateSecurityStampAsync(employee);
        TempData["Notice"] = result.Succeeded
            ? (active ? "Account attivato." : "Account disattivato. Le sessioni precedenti non sono più valide.")
            : "Non è stato possibile aggiornare l'account. Aggiorna la pagina e riprova.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:guid}/sblocca")]
    public async Task<IActionResult> Unlock(Guid id)
    {
        var employee = await FindManageableEmployee(id);
        if (employee is null) return NotFound();
        // This only clears the failed-login lockout. It does not reactivate an inactive account.
        employee.LockoutEnd = null;
        employee.AccessFailedCount = 0;
        var result = await users.UpdateAsync(employee);
        TempData["Notice"] = result.Succeeded
            ? "Blocco per tentativi di accesso rimosso."
            : "Sblocco non riuscito.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("{id:guid}/password")]
    public async Task<IActionResult> ResetPassword(Guid id)
    {
        var employee = await FindManageableEmployee(id);
        if (employee is null) return NotFound();
        ViewData["EmployeeEmail"] = employee.Email;
        return View(new EmployeeResetInput());
    }

    [HttpPost("{id:guid}/password")]
    public async Task<IActionResult> ResetPassword(Guid id, EmployeeResetInput input)
    {
        var employee = await FindManageableEmployee(id);
        if (employee is null) return NotFound();
        ViewData["EmployeeEmail"] = employee.Email;
        if (!ModelState.IsValid) return View(input);

        if (await users.CheckPasswordAsync(employee,input.Password))
        {
            ModelState.AddModelError(nameof(input.Password),"Usa una password temporanea nuova.");
            return View(input);
        }

        var token = await users.GeneratePasswordResetTokenAsync(employee);
        employee.MustChangePassword = true;
        employee.AccessFailedCount = 0;
        employee.LockoutEnd = null;
        // Identity persists the new hash and security stamp; the same user update persists the flag.
        var result = await users.ResetPasswordAsync(employee,token,input.Password);
        if (!result.Succeeded)
        {
            AddErrors(result);
            return View(input);
        }
        TempData["Notice"] = "Password temporanea impostata. Il dipendente dovrà cambiarla al prossimo accesso.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("{id:guid}/elimina")]
    public async Task<IActionResult> ConfirmDelete([FromRoute] Guid id)
    {
        var employee = await FindManageableEmployee(id);
        if (employee is null) return NotFound();
        return View("Delete", new EmployeeRow(employee.Id, employee.Email ?? "", employee.DisplayName,
            employee.IsActive, employee.MustChangePassword, await users.IsLockedOutAsync(employee)));
    }

    [HttpPost("{id:guid}/elimina")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete([FromRoute] Guid id, [FromForm] string? confirmEmail)
    {
        var employee = await FindManageableEmployee(id);
        if (employee is null) return NotFound();
        if (string.IsNullOrWhiteSpace(confirmEmail) ||
            !string.Equals(confirmEmail.Trim(), employee.Email, StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError("", "L'email inserita non corrisponde. Nessun account eliminato.");
            return await ConfirmDelete(id);
        }
        if (await db.PersonalEntries.AnyAsync(x => x.OwnerId == id))
        {
            TempData["Notice"] = "Account con dati personali collegati. Puoi disattivarlo.";
            return RedirectToAction(nameof(Index));
        }
        var result = await users.DeleteAsync(employee);
        TempData["Notice"] = result.Succeeded
            ? "Account dipendente eliminato."
            : "Eliminazione non riuscita. Controlla lo stato dell'account e riprova.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<ApplicationUser?> FindManageableEmployee(Guid id)
    {
        if (Guid.TryParse(users.GetUserId(User), out var currentId) && id == currentId) return null;
        var target = await users.FindByIdAsync(id.ToString());
        if (target is null || await users.IsInRoleAsync(target,Roles.Owner)
            || !await users.IsInRoleAsync(target,Roles.Employee)) return null;
        return target;
    }

    private void AddErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
            ModelState.AddModelError("",error.Description);
    }
}
