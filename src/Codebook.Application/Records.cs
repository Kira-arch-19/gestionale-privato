using System.ComponentModel.DataAnnotations;
using Codebook.Domain;

namespace Codebook.Application;

public static class Roles
{
    public const string Owner = "Owner";
    public const string Employee = "Employee";
}

public sealed class EntryDraft
{
    [StringLength(150)] public string? ExpenseCategory {get;set;}
    [StringLength(120)] public string? ContactName { get; set; }
    [StringLength(254), EmailAddress] public string? ContactEmail { get; set; }
    [StringLength(40), Phone] public string? ContactPhone { get; set; }
    [StringLength(250)] public string? Address { get; set; }
    [StringLength(30)] public string? VatNumber { get; set; }
    [StringLength(30)] public string? TaxCode { get; set; }
    [StringLength(254), EmailAddress] public string? Pec { get; set; }
    [StringLength(16)] public string? Sdi { get; set; }

    [Required(ErrorMessage = "Inserisci un titolo."), StringLength(150)]
    public string Title { get; set; } = "";
    [StringLength(2000)] public string? Notes { get; set; }
    [StringLength(40)] public string? Status { get; set; }
    [DataType(DataType.Date)] public DateOnly? Date { get; set; }
    [DataType(DataType.Date)] public DateOnly? EndDate { get; set; }
    [DataType(DataType.Time)] public TimeOnly? Time { get; set; }
    [Range(typeof(decimal), "0", "99999999.99", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)] public decimal? Amount { get; set; }
    [Range(typeof(decimal), "0", "99999999.99", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)] public decimal? Progress { get; set; }
}

public sealed record EntryRow(Guid Id, string Title, string? Notes, string? Status,
    DateOnly? Date, DateOnly? EndDate, TimeOnly? Time, decimal? Amount, decimal? Progress,
    DateTimeOffset UpdatedAt,
    string? ContactName = null, string? ContactEmail = null, string? ContactPhone = null, string? Address = null, string? VatNumber = null, string? TaxCode = null, string? Pec = null, string? Sdi = null, string? ExpenseCategory = null)
{
    public EntryDraft ToDraft() => new()
    {
        ExpenseCategory = ExpenseCategory, ContactName = ContactName, ContactEmail = ContactEmail, ContactPhone = ContactPhone, Address = Address, VatNumber = VatNumber, TaxCode = TaxCode, Pec = Pec, Sdi = Sdi,
        Title = Title, Notes = Notes, Status = Status, Date = Date, EndDate = EndDate,
        Time = Time, Amount = Amount, Progress = Progress
    };
}

public sealed record ModuleDefinition(
    Workspace Workspace, string Slug, string Name, string Singular, string Description,
    string[]? Statuses = null, string? DateLabel = null, bool DateRequired = false,
    bool HasTime = false, bool HasEndDate = false, string? AmountLabel = null,
    bool AmountRequired = false, string? ProgressLabel = null);

public static class Modules
{
    public static IReadOnlyList<ModuleDefinition> All { get; } = new ModuleDefinition[]
    {
        new(Workspace.Business, "clienti", "Clienti", "Cliente", "Anagrafica e contatti dei clienti.", new[] { "Attivo", "Potenziale", "Archiviato" }),
        new(Workspace.Business, "progetti", "Progetti", "Progetto", "Lavori, avanzamento, ore e allegati.", new[] { "Da iniziare", "In corso", "In attesa", "Completato" }, AmountLabel: "Valore concordato (€)"),
        new(Workspace.Business, "attivita", "Attività", "Attività", "Attività operative e scadenze.", new[] { "Da fare", "In corso", "Completato" }, "Scadenza"),
        new(Workspace.Business, "agenda", "Agenda aziendale", "Evento", "Impegni e appuntamenti di lavoro.", new[] { "Appuntamento", "Riunione", "Consegna", "Altro" }, "Data", true, true, true),
        new(Workspace.Personal, "movimenti", "Finanze", "Movimento", "Entrate e spese con saldo complessivo. Nessun collegamento bancario.", new[] { "Entrata", "Uscita" }, "Data movimento", true, AmountLabel: "Importo (€)", AmountRequired: true),
        new(Workspace.Personal, "budget", "Budget", "Budget", "Limite mensile, categorie e spese effettive.", DateLabel: "Mese di riferimento", DateRequired: true, AmountLabel: "Spese variabili previste (€)", AmountRequired: true),
        new(Workspace.Personal, "risparmi", "Risparmi", "Obiettivo di risparmio", "Risparmio netto del mese e proiezioni annuali.", DateLabel: "Data obiettivo", AmountLabel: "Obiettivo (€)", AmountRequired: true, ProgressLabel: "Accantonato (€)"),
        new(Workspace.Personal, "agenda", "Agenda personale", "Evento", "Impegni, giorni liberi e ferie.", new[] { "Impegno", "Giorno libero", "Ferie", "Altro" }, "Data inizio", true, true, true),
        new(Workspace.Personal, "promemoria", "Promemoria", "Promemoria", "Promemoria manuali consultabili nel gestionale.", new[] { "Da fare", "Fatto" }, "Data", true, true),
        new(Workspace.Personal, "idee", "Diario CEO", "Pagina", "Riflessioni personali, decisioni e idee.", new[] { "Riflessione", "Idea", "Decisione", "Risultato", "Lezione", "Prossimo passo", "Da valutare", "Validata", "Archiviata" },"Data della pagina",true)
    };

    public static string Area(Workspace workspace) => workspace == Workspace.Business ? "azienda" : "personale";
    public static Workspace? ParseArea(string area) => area.ToLowerInvariant() switch
    {
        "azienda" => Workspace.Business, "personale" => Workspace.Personal, _ => null
    };
    public static ModuleDefinition? Find(Workspace workspace, string slug) =>
        All.FirstOrDefault(x => x.Workspace == workspace && x.Slug == slug);

    public static IReadOnlyDictionary<string,string> Validate(ModuleDefinition module, EntryDraft draft)
    {
        var errors = new Dictionary<string,string>();
        if (string.IsNullOrWhiteSpace(draft.Title)) errors[nameof(draft.Title)] = "Inserisci un titolo.";
        if (module.Statuses is not null && !module.Statuses.Contains(draft.Status))
            errors[nameof(draft.Status)] = "Seleziona un valore valido.";
        if (module.DateRequired && draft.Date is null)
            errors[nameof(draft.Date)] = "Inserisci una data.";
        if (module.HasEndDate && draft.EndDate is not null && (draft.Date is null || draft.EndDate < draft.Date))
            errors[nameof(draft.EndDate)] = "La fine non può precedere l'inizio.";
        if (module.AmountRequired && (draft.Amount is null || draft.Amount <= 0))
            errors[nameof(draft.Amount)] = "Inserisci un importo positivo.";
        if (module.AmountLabel is not null && draft.Amount is decimal amount &&
            (amount < 0 || amount > 99999999.99m || decimal.Round(amount,2) != amount))
            errors[nameof(draft.Amount)] = "Importo non valido: massimo due decimali.";
        if (module.ProgressLabel is not null && draft.Progress is decimal progress &&
            (progress < 0 || progress > 99999999.99m || decimal.Round(progress,2) != progress))
            errors[nameof(draft.Progress)] = "Importo non valido: massimo due decimali.";
        return errors;
    }

    public static void Apply(ModuleDefinition module, EntryDraft draft, IEntry entry)
    {
        entry.Module = module.Slug;
        if(entry is PersonalEntry cash && module.Slug=="movimenti")
            cash.ExpenseCategory=draft.Status=="Uscita" && !string.IsNullOrWhiteSpace(draft.ExpenseCategory)?draft.ExpenseCategory.Trim():null;
        if (entry is BusinessEntry client && module.Slug == "clienti" && module.Workspace == Workspace.Business)
        {
            client.ContactName = draft.ContactName?.Trim();
            client.ContactEmail = draft.ContactEmail?.Trim();
            client.ContactPhone = draft.ContactPhone?.Trim();
            client.Address = draft.Address?.Trim();
            client.VatNumber = draft.VatNumber?.Trim();
            client.TaxCode = draft.TaxCode?.Trim();
            client.Pec = draft.Pec?.Trim();
            client.Sdi = draft.Sdi?.Trim();
        }
        entry.Title = draft.Title.Trim();
        entry.Notes = draft.Notes?.Trim();
        entry.Status = module.Statuses is null ? null : draft.Status;
        entry.Date = module.DateLabel is null ? null : draft.Date;
        entry.EndDate = module.HasEndDate ? draft.EndDate : null;
        entry.Time = module.HasTime ? draft.Time : null;
        entry.Amount = module.AmountLabel is null ? null : draft.Amount;
        entry.Progress = module.ProgressLabel is null ? null : draft.Progress;
        entry.UpdatedAt = DateTimeOffset.UtcNow;
    }
}

public interface IEntryStore
{
    Task<IReadOnlyList<EntryRow>> ListAsync(Workspace workspace, Guid userId, string module, CancellationToken ct);
    Task<EntryRow?> GetAsync(Workspace workspace, Guid userId, string module, Guid id, CancellationToken ct);
    Task AddAsync(ModuleDefinition module, Guid userId, EntryDraft draft, CancellationToken ct);
    Task<bool> UpdateAsync(ModuleDefinition module, Guid userId, Guid id, EntryDraft draft, CancellationToken ct);
    Task<bool> DeleteAsync(Workspace workspace, Guid userId, string module, Guid id, CancellationToken ct);
}
