using System.ComponentModel.DataAnnotations;
using Codebook.Application;
using Codebook.Domain;

namespace Codebook.Web.Models;

public sealed record ModulePage(ModuleDefinition Module, IReadOnlyList<EntryRow> Rows, string? Search,
    decimal? EntryTotal = null, decimal? ExitTotal = null, DateOnly? CalendarMonth = null)
{
    public string Area => Modules.Area(Module.Workspace);
}

public sealed record EntryForm(ModuleDefinition Module, EntryDraft Draft, Guid? Id)
{
    public string Area => Modules.Area(Module.Workspace);
}

public sealed record ModuleSummary(ModuleDefinition Module, int Count);
public sealed record DashboardPage(Workspace Workspace, IReadOnlyList<ModuleSummary> Modules,
    decimal Balance, decimal MonthlyIncome, decimal MonthlyExpenses, decimal MonthlyBudget, decimal Savings,
    IReadOnlyList<EntryRow> Upcoming)
{
    public string Area => Codebook.Application.Modules.Area(Workspace);
}

public sealed class LoginInput
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, DataType(DataType.Password)] public string Password { get; set; } = "";
    public string? ReturnUrl { get; set; }
}

public sealed class PasswordInput
{
    [Required, DataType(DataType.Password)] public string CurrentPassword { get; set; } = "";
    [Required, MinLength(12), DataType(DataType.Password)] public string NewPassword { get; set; } = "";
    [Required, Compare(nameof(NewPassword)), DataType(DataType.Password)] public string ConfirmPassword { get; set; } = "";
}

public sealed class EmployeeInput
{
    [Required, StringLength(120, ErrorMessage = "Massimo 120 caratteri.")]
    public string DisplayName { get; set; } = "";

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    [Required, MinLength(12), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required, Compare(nameof(Password), ErrorMessage = "Le password non coincidono."), DataType(DataType.Password)]
    public string ConfirmPassword { get; set; } = "";
}

public sealed class EmployeeEditInput
{
    [Required, StringLength(120, ErrorMessage = "Massimo 120 caratteri.")]
    public string DisplayName { get; set; } = "";
}

public sealed class EmployeeResetInput
{
    [Required, MinLength(12), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required, Compare(nameof(Password), ErrorMessage = "Le password non coincidono."), DataType(DataType.Password)]
    public string ConfirmPassword { get; set; } = "";
}

public sealed record EmployeeRow(Guid Id, string Email, string? DisplayName,
    bool IsActive, bool MustChangePassword, bool IsLocked);
