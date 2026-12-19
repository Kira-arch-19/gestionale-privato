using Codebook.Domain;
namespace Codebook.Application;

public record PeriodFigures(string Label,decimal Received,decimal Spent)
{
    public decimal Margin=>Received-Spent;
}
public record DatedCost(DateOnly Date,decimal Amount);
public static class OverviewRules
{
    public static DateOnly Month(DateOnly date)=>new(date.Year,date.Month,1);
    public static bool Due(BusinessEntry plan,DateOnly period)
    {
        var m=Month(period);
        if(plan.EndDate<m || (plan.Date.HasValue && Month(plan.Date.Value)>m)) return false;
        int step=plan.Status switch {"Trimestrale"=>3,"Semestrale"=>6,"Annuale"=>12,_=>1};
        if(plan.Date is not DateOnly first) return step==1;
        return ((m.Year-first.Year)*12+m.Month-first.Month)%step==0;
    }
    public static PeriodFigures[] Figures(DateOnly today,IEnumerable<BusinessEntry> payments,IEnumerable<DatedCost> costs)
    {
        PeriodFigures Sum(string label,DateOnly start)=>new(label,
            payments.Where(x=>x.Module=="incassi" && x.Date>=start && x.Date<=today).Sum(x=>x.Amount??0m),
            costs.Where(x=>x.Date>=start && x.Date<=today).Sum(x=>x.Amount));
        return [Sum("Oggi",today),Sum("Questo mese",Month(today)),Sum("Quest’anno",new DateOnly(today.Year,1,1))];
    }
}
