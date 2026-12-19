using Codebook.Domain;
namespace Codebook.Application;

public record BillDue(PersonalEntry Bill,DateOnly Due,PersonalEntry? Payment);
public record PlanMonth(DateOnly Month,decimal Income,decimal Fixed,decimal Variable,decimal Actual,decimal Pending,List<BillDue> Bills)
{
    public decimal Net=>Income-Fixed-Variable;
}
public sealed partial class SavingsPlan
{
    public DateOnly Today {get;}
    public DateOnly Current=>Start(Today);
    public decimal Balance {get;}
    public decimal Income {get;}
    public decimal Variable {get;}
    public int Samples {get;}
    public PersonalEntry? Settings {get;}
    public List<PersonalEntry> Goals {get;}
    public List<PersonalEntry> Limits {get;}
    public List<PersonalEntry> Bills {get;}
    private readonly ILookup<DateOnly,PersonalEntry> cash;
    public static DateOnly Start(DateOnly d)=>new(d.Year,d.Month,1);
    public static DateOnly Last(DateOnly d)=>new(d.Year,d.Month,DateTime.DaysInMonth(d.Year,d.Month));
    static decimal Signed(PersonalEntry e)=>e.Status=="Entrata"?e.Amount??0:-(e.Amount??0);
    public SavingsPlan(List<PersonalEntry> data,DateOnly today)
    {
        Today=today;
        monthlyGoals=data.Where(e=>e.Module is "target-base" or "target-una").ToList();
        allocations=data.Where(x=>x.Module is "tetto" or "ripartizione").ToList();
        Settings=data.Where(e=>e.Module=="piano").OrderByDescending(e=>e.UpdatedAt).FirstOrDefault();
        Goals=data.Where(e=>e.Module=="risparmi").OrderBy(e=>e.Date).ToList();
        Limits=data.Where(e=>e.Module=="budget").OrderByDescending(e=>e.Date).ToList();
        Bills=data.Where(e=>e.Module=="fisse" && e.Date.HasValue).OrderBy(e=>e.Title).ToList();
        var rows=data.Where(e=>e.Module=="movimenti" && e.Date.HasValue).ToList();
        cash=rows.ToLookup(e=>Start(e.Date!.Value));
        Balance=rows.Where(e=>e.Date<=today).Sum(Signed);
        var first=rows.Where(e=>e.Date<Current).Select(e=>Start(e.Date!.Value)).DefaultIfEmpty(Current).Min();
        Samples=Math.Min(3,(Current.Year-first.Year)*12+Current.Month-first.Month);
        var sample=Samples==0?cash[Current].Where(e=>e.Date<=today).ToList():
            rows.Where(e=>e.Date>=Current.AddMonths(-Samples) && e.Date<Current).ToList();
        decimal Average(string kind)=>decimal.Round(sample.Where(e=>e.Status==kind && e.FixedId==null).Sum(e=>e.Amount??0m)/Math.Max(1,Samples),2);
        Income=Settings?.Amount??Average("Entrata");
        Variable=Settings?.Progress??Average("Uscita");
    }
    public IEnumerable<PersonalEntry> Available(DateOnly day)=>cash[Start(day)].Where(e=>e.Status=="Uscita" && e.FixedId==null).OrderByDescending(e=>e.Date);
    public List<BillDue> Occurrences(DateOnly day)
    {
        var m=Start(day);
        var end=Last(m);
        var booked=cash[m].Where(e=>e.FixedId.HasValue).ToDictionary(e=>e.FixedId!.Value);
        var result=new List<BillDue>();
        foreach(var b in Bills)
        {
            var due=m.AddDays(Math.Min(b.Date!.Value.Day,end.Day)-1);
            if(b.Date>due || b.EndDate<due) continue;
            result.Add(new(b,due,booked.GetValueOrDefault(b.Id)));
        }
        return result.OrderBy(x=>x.Due).ToList();
    }
    public PlanMonth For(DateOnly day)
    {
        var m=Start(day);
        var rows=cash[m];
        var bills=Occurrences(m);
        var pending=bills.Where(b=>b.Payment==null).Sum(b=>b.Bill.Amount??0);
        var fixedPaid=rows.Where(e=>e.FixedId!=null).Sum(e=>e.Amount??0);
        var inc=rows.Where(e=>e.Status=="Entrata").Sum(e=>e.Amount??0);
        var other=rows.Where(e=>e.Status=="Uscita" && e.FixedId==null).Sum(e=>e.Amount??0);
        var limits=Limits.Where(e=>e.Date>=m && e.Date<=Last(m)).ToList();
        var variable=limits.Count==0?Variable:limits.Sum(e=>e.Amount??0);
        return new(m,Math.Max(inc,Income),fixedPaid+pending,Math.Max(other,variable),
            rows.Where(e=>e.Date<=Today).Sum(Signed),pending,bills);
    }
    public decimal Forecast(DateOnly target)
    {
        if(target<=Today) return Balance;
        decimal total=Balance;
        for(var m=Current;m<=target;m=m.AddMonths(1))
        {
            var end=Last(m);
            var until=target<end?target:end;
            var plan=For(m);
            if(until==end) total+=plan.Net-plan.Actual;
            else
            {
                var rows=cash[m];
                total+=rows.Where(e=>e.Date>Today && e.Date<=until).Sum(Signed);
                total-=plan.Bills.Where(b=>b.Payment==null && b.Due<=until).Sum(b=>b.Bill.Amount??0);
                int salaryDay=Settings?.Date?.Day??31;
                if(until.Day>=Math.Min(salaryDay,end.Day))
                    total+=plan.Income-rows.Where(e=>e.Status=="Entrata").Sum(e=>e.Amount??0);
                var left=plan.Variable-rows.Where(e=>e.Status=="Uscita" && e.FixedId==null).Sum(e=>e.Amount??0);
                var elapsed=m==Current?Today.Day:0;
                total-=decimal.Round(left*(until.Day-elapsed)/(end.Day-elapsed),2);
            }
            if(until==target) break;
        }
        return total;
    }
}
