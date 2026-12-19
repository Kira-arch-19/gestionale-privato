namespace Codebook.Domain;

public enum Workspace { Business, Personal }

public interface IEntry
{
    Guid Id { get; set; }
    string Module { get; set; }
    string Title { get; set; }
    string? Notes { get; set; }
    string? Status { get; set; }
    DateOnly? Date { get; set; }
    DateOnly? EndDate { get; set; }
    TimeOnly? Time { get; set; }
    TimeOnly? EndTime { get; set; }
    string? Place { get; set; }
    decimal? Amount { get; set; }
    decimal? Progress { get; set; }
    DateTimeOffset CreatedAt { get; set; }
    DateTimeOffset UpdatedAt { get; set; }
}

// Separate tables by design: business records are shared; private records belong to one user.
public sealed class BusinessEntry : IEntry
{
    public Guid? PlanId { get; set; }
    public DateOnly? PaidMonth { get; set; }
    public Guid? AgendaClientId { get; set; }
    public Guid? AgendaProjectId { get; set; }
    public string? Category { get; set; }
    public string? Priority { get; set; }
    public Guid? JobId { get; set; }
    public Guid? ClientId { get; set; }
    public string? ClientKind { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? CompanyName { get; set; }
    public string? ContactName { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string? Address { get; set; }
    public string? VatNumber { get; set; }
    public string? TaxCode { get; set; }
    public string? Pec { get; set; }
    public string? Sdi { get; set; }

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Module { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Notes { get; set; }
    public string? Status { get; set; }
    public DateOnly? Date { get; set; }
    public DateOnly? EndDate { get; set; }
    public TimeOnly? Time { get; set; }
    public TimeOnly? EndTime { get; set; }
    public string? Place { get; set; }
    public decimal? Amount { get; set; }
    public decimal? Progress { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class PersonalEntry : IEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public string? ExpenseCategory { get; set; }
    public Guid? FixedId { get; set; }
    public DateOnly? FixedMonth { get; set; }
    public string Module { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Notes { get; set; }
    public string? Status { get; set; }
    public DateOnly? Date { get; set; }
    public DateOnly? EndDate { get; set; }
    public TimeOnly? Time { get; set; }
    public TimeOnly? EndTime { get; set; }
    public string? Place { get; set; }
    public decimal? Amount { get; set; }
    public decimal? Progress { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
