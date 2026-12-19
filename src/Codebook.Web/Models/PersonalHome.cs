using Codebook.Application;
namespace Codebook.Web.Models;

public record PersonalHome(SavingsPlan Plan,List<EntryRow> Reminders,List<EntryRow> Events,List<EntryRow> Pages,TimeOnly Clock);
public record Notebook(bool Journal,List<EntryRow> Rows,DateOnly Today,TimeOnly Now,string? Search,string Filter);
