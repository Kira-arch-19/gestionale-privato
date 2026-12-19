namespace Codebook.Domain;

public sealed class ProjectPart
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Guid? ParentId { get; set; }
    public string Kind { get; set; } = "";
    public string Label { get; set; } = "";
    public bool Done { get; set; }
    public string? Priority { get; set; }
    public string? Notes { get; set; }
    public DateOnly? Due { get; set; }
    public TimeOnly? DueTime { get; set; }
    public bool? InProgress { get; set; }
    public decimal? Quantity { get; set; }
    public byte[]? Data { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
