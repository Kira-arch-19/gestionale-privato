using Codebook.Application;
using Codebook.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Codebook.Infrastructure;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string? DisplayName { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
}

public sealed class CodebookDbContext(DbContextOptions<CodebookDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<ProjectPart> ProjectParts => Set<ProjectPart>();
    public DbSet<BusinessEntry> BusinessEntries => Set<BusinessEntry>();
    public DbSet<PersonalEntry> PersonalEntries => Set<PersonalEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        var user = builder.Entity<ApplicationUser>();
        user.Property(x => x.DisplayName).HasMaxLength(120);
        user.Property(x => x.IsActive).HasDefaultValue(true);
        user.Property(x => x.MustChangePassword).HasDefaultValue(false);
        var part=builder.Entity<ProjectPart>();
        part.ToTable("ProjectParts");
        part.Property(x=>x.Quantity).HasPrecision(12,2);
        part.HasOne<BusinessEntry>().WithMany().HasForeignKey(x=>x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        part.HasOne<ProjectPart>().WithMany().HasForeignKey(x=>x.ParentId).OnDelete(DeleteBehavior.Restrict);
        var business = builder.Entity<BusinessEntry>();
        business.ToTable("BusinessEntries");
        business.HasOne<BusinessEntry>().WithMany().HasForeignKey(x=>x.PlanId).OnDelete(DeleteBehavior.Restrict);
        business.HasIndex(x=>new{x.PlanId,x.PaidMonth}).IsUnique();
        business.HasOne<BusinessEntry>().WithMany().HasForeignKey(x=>x.AgendaClientId).OnDelete(DeleteBehavior.SetNull);
        business.HasOne<BusinessEntry>().WithMany().HasForeignKey(x=>x.AgendaProjectId).OnDelete(DeleteBehavior.SetNull);
        business.HasOne<BusinessEntry>().WithMany().HasForeignKey(x=>x.JobId).OnDelete(DeleteBehavior.Restrict);
        business.HasOne<BusinessEntry>().WithMany().HasForeignKey(x=>x.ClientId).OnDelete(DeleteBehavior.Restrict);
        business.Property(x => x.ContactName).HasMaxLength(120);
        business.Property(x => x.ContactEmail).HasMaxLength(254);
        business.Property(x => x.ContactPhone).HasMaxLength(40);
        business.Property(x => x.Address).HasMaxLength(250);
        business.Property(x => x.VatNumber).HasMaxLength(30);
        business.Property(x => x.TaxCode).HasMaxLength(30);
        business.Property(x => x.Pec).HasMaxLength(254);
        business.Property(x => x.Sdi).HasMaxLength(16);

        business.HasIndex(x => x.Module);
        var personal = builder.Entity<PersonalEntry>();
        personal.ToTable("PersonalEntries");
        personal.HasIndex(x=>new{x.OwnerId,x.Date}).HasDatabaseName("IX_PersonalEntries_BudgetMonth").HasFilter("\"Module\"='tetto'").IsUnique();
        personal.HasIndex(x=>new{x.OwnerId,x.FixedId,x.FixedMonth}).IsUnique();
        personal.HasIndex(x => new { x.OwnerId, x.Module });
        personal.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        ConfigureEntry(business);
        ConfigureEntry(personal);
    }

    private static void ConfigureEntry<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> entity)
        where T : class, IEntry
    {
        entity.HasKey("Id");
        entity.Property<string>("Module").HasMaxLength(40).IsRequired();
        entity.Property<string>("Title").HasMaxLength(150).IsRequired();
        entity.Property<string?>("Notes").HasMaxLength(2000);
        entity.Property<string?>("Status").HasMaxLength(40);
        entity.Property<decimal?>("Amount").HasPrecision(12,2);
        entity.Property<decimal?>("Progress").HasPrecision(12,2);
    }
}

public sealed class EntryStore(CodebookDbContext db) : IEntryStore
{
    // Private reads, edits and deletes always include OwnerId. Never query a private row by ID alone.
    private IQueryable<PersonalEntry> PrivateQuery(Guid userId, string module)
    {
        if (userId == Guid.Empty) throw new ArgumentException("Owner required.", nameof(userId));
        return db.PersonalEntries.Where(x => x.OwnerId == userId && x.Module == module);
    }
    private IQueryable<BusinessEntry> BusinessQuery(string module) =>
        db.BusinessEntries.Where(x => x.Module == module);
    private static EntryRow Row(IEntry x) => new(x.Id, x.Title, x.Notes, x.Status, x.Date,
        x.EndDate, x.Time, x.Amount, x.Progress, x.UpdatedAt,
        (x as BusinessEntry)?.ContactName, (x as BusinessEntry)?.ContactEmail, (x as BusinessEntry)?.ContactPhone, (x as BusinessEntry)?.Address, (x as BusinessEntry)?.VatNumber, (x as BusinessEntry)?.TaxCode, (x as BusinessEntry)?.Pec, (x as BusinessEntry)?.Sdi,(x as PersonalEntry)?.ExpenseCategory);

    public async Task<IReadOnlyList<EntryRow>> ListAsync(Workspace workspace, Guid userId, string module, CancellationToken ct)
    {
        if (workspace == Workspace.Personal)
            return (await PrivateQuery(userId,module).AsNoTracking().OrderByDescending(x => x.Date).ThenByDescending(x => x.UpdatedAt).ToListAsync(ct)).Select(x => Row(x)).ToList();
        return (await BusinessQuery(module).AsNoTracking().OrderByDescending(x => x.UpdatedAt).ToListAsync(ct)).Select(x => Row(x)).ToList();
    }

    private async Task<IEntry?> FindAsync(Workspace workspace, Guid userId, string module, Guid id, CancellationToken ct)
    {
        if (workspace == Workspace.Personal)
            return await PrivateQuery(userId,module).FirstOrDefaultAsync(x => x.Id == id, ct);
        return await BusinessQuery(module).FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<EntryRow?> GetAsync(Workspace workspace, Guid userId, string module, Guid id, CancellationToken ct)
    {
        var item = await FindAsync(workspace,userId,module,id,ct);
        return item is null ? null : Row(item);
    }

    public async Task AddAsync(ModuleDefinition module, Guid userId, EntryDraft draft, CancellationToken ct)
    {
        if (userId == Guid.Empty) throw new ArgumentException("User required.", nameof(userId));
        IEntry item;
        if (module.Workspace == Workspace.Personal)
        {
            var personal = new PersonalEntry { OwnerId = userId };
            db.PersonalEntries.Add(personal);
            item = personal;
        }
        else
        {
            var business = new BusinessEntry();
            db.BusinessEntries.Add(business);
            item = business;
        }
        item.CreatedAt = DateTimeOffset.UtcNow;
        Modules.Apply(module,draft,item);
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> UpdateAsync(ModuleDefinition module, Guid userId, Guid id, EntryDraft draft, CancellationToken ct)
    {
        var item = await FindAsync(module.Workspace,userId,module.Slug,id,ct);
        if (item is null) return false;
        Modules.Apply(module,draft,item);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> DeleteAsync(Workspace workspace, Guid userId, string module, Guid id, CancellationToken ct)
    {
        var item = await FindAsync(workspace,userId,module,id,ct);
        if (item is null) return false;
        db.Remove(item);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
