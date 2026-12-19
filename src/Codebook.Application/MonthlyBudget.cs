using Codebook.Domain;
namespace Codebook.Application;

public record BudgetSlice(string Name,decimal Assigned,decimal Spent);
public record MonthlyBudget(DateOnly Month,DateOnly? Source,decimal Limit,decimal Income,decimal Expenses,
    List<BudgetSlice> Categories,List<PersonalEntry> Outflows)
{
    public decimal Assigned=>Categories.Sum(x=>x.Assigned);
    public decimal Unassigned=>Limit-Assigned;
    public decimal Remaining=>Limit-Expenses;
    public decimal Saved=>Income-Expenses;
    public decimal Growth(int years)=>Saved*12*years;
    public decimal At(DateOnly today,DateOnly target)=>target<=today?0m:
        Saved*((target.Year-today.Year)*12+target.Month-today.Month-(target.Day<Math.Min(today.Day,DateTime.DaysInMonth(target.Year,target.Month))?1:0));
}

public sealed partial class SavingsPlan
{
    private readonly List<PersonalEntry> allocations;
    public MonthlyBudget Budget(DateOnly date)
    {
        var m=Start(date);
        var cap=allocations.Where(x=>x.Module=="tetto" && x.Date<=m).OrderByDescending(x=>x.Date).FirstOrDefault();
        var legacy=Limits.Where(x=>x.Date>=m && x.Date<=Last(m)).ToList();
        var useOld=legacy.Count>0 && cap?.Date!=m;
        var rows=useOld?legacy:allocations.Where(x=>x.Module=="ripartizione" && x.Date==cap?.Date).ToList();
        var actual=cash[m].Where(x=>x.Date<=Today).ToList();
        var expenses=actual.Where(x=>x.Status=="Uscita").OrderByDescending(x=>x.Date).ToList();
        var comparer=StringComparer.OrdinalIgnoreCase;
        var items=rows.GroupBy(x=>x.Title.Trim(),comparer).ToDictionary(x=>x.Key,x=>x.Sum(y=>y.Amount??0m),comparer);
        var spent=expenses.GroupBy(x=>x.ExpenseCategory?.Trim()??"",comparer).ToDictionary(x=>x.Key,x=>x.Sum(y=>y.Amount??0m),comparer);
        var slices=items.Keys.Union(spent.Keys,comparer).OrderBy(x=>x.Length==0).ThenBy(x=>x)
            .Select(k=>new BudgetSlice(k,items.GetValueOrDefault(k),spent.GetValueOrDefault(k))).ToList();
        return new(m,useOld?m:cap?.Date,useOld?items.Values.Sum():cap?.Amount??0m,
            actual.Where(x=>x.Status=="Entrata").Sum(x=>x.Amount??0m),expenses.Sum(x=>x.Amount??0m),slices,expenses);
    }
}
