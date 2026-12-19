using Codebook.Domain;
namespace Codebook.Application;

public record ClientTotals(decimal Paid, decimal Monthly, int Completed, int OpenReminders, int ActivePlans)
{
    public static ClientTotals Calculate(IEnumerable<BusinessEntry> source, DateOnly today)
    {
        var items = source.ToArray();
        var plans = items.Where(x => x.Module == "canoni" &&
            (x.Date == null || x.Date <= today) && (x.EndDate == null || x.EndDate >= today)).ToArray();
        var monthly = plans.Sum(x => (x.Amount ?? 0m) / (x.Status switch
        { "Annuale" => 12m, "Semestrale" => 6m, "Trimestrale" => 3m, _ => 1m }));
        return new(items.Where(x => x.Module == "incassi" && (x.Date == null || x.Date <= today)).Sum(x => x.Amount ?? 0m),
            decimal.Round(monthly,2,MidpointRounding.AwayFromZero),
            items.Count(x=>x.Module=="progetti" && x.Status=="Completato"),
            items.Count(x=>x.Module=="attivita" && x.Status!="Completato"), plans.Length);
    }
}
