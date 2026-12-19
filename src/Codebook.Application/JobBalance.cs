using Codebook.Domain;
namespace Codebook.Application;

public sealed record JobBalance(decimal Paid,decimal? Remaining)
{
    public string State => Remaining==0 ? "Saldato" : Paid==0 ? "Da incassare" :
        Remaining==null ? "Valore da definire" : "Parziale";
    public static JobBalance For(BusinessEntry job,IEnumerable<BusinessEntry> rows)
    {
        var paid=rows.Where(x=>x.Module=="incassi" && x.JobId==job.Id && x.ClientId==job.ClientId)
            .Sum(x=>x.Amount ?? 0m);
        return new(paid,job.Amount-paid);
    }
    public static bool CanLink(BusinessEntry job, Guid clientId, string? type)
        => job.Module=="progetti" && job.ClientId==clientId &&
           (type=="Acconto" || job.Status=="Completato");

    public static bool ValidChange(IEnumerable<BusinessEntry> payments,string? status,decimal? value)
    {
        var rows=payments.Where(x=>x.Module=="incassi").ToList();
        return (value==null || value>=rows.Sum(x=>x.Amount ?? 0m))
            && (status=="Completato" || rows.All(x=>x.Status=="Acconto"));
    }

    public static bool CanReceive(decimal? total,decimal paid,decimal? amount)
        => amount is > 0 && (total==null || paid+amount<=total);
}
