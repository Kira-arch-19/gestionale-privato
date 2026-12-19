using Codebook.Domain;
namespace Codebook.Application;

public record GoalResult(DateOnly Month,decimal? Target,decimal Saved,bool Open,bool HasData)
{
    public decimal Delta=>Saved-Target.GetValueOrDefault();
    public bool Counted=>Target.HasValue && !Open && HasData;
    public bool Met=>Counted && Delta>=0;
    public int Percent=>Target is >0m?(int)Math.Clamp(decimal.Floor(100m*Saved/Target.Value),0m,100m):0;
    public string Status=>Target==null?"Senza obiettivo":!HasData?"Nessun movimento":
        Open?(Delta>=0?"Raggiunto finora":"In corso"):Met?"Raggiunto":"Non raggiunto";
    public string Difference=>Target==null || !HasData?"—":Delta==0?"In linea":Delta>0?"+"+Delta.ToString("C"):"−"+Math.Abs(Delta).ToString("C");
}
public sealed partial class SavingsPlan
{
    private readonly List<PersonalEntry> monthlyGoals;
    public GoalResult Result(DateOnly day)
    {
        var period=Start(day);
        var rule=monthlyGoals.Where(e=>e.Date<=period && (e.Module=="target-base" || e.Date==period))
            .OrderByDescending(e=>e.Date).ThenByDescending(e=>e.Module=="target-una").ThenByDescending(e=>e.UpdatedAt).FirstOrDefault();
        var rows=cash[period].Where(e=>e.Date<=Today && e.Status is ("Entrata" or "Uscita")).ToList();
        return new(period,rule?.Amount is >0m?rule.Amount:null,rows.Sum(Signed),period>=Current,rows.Count>0);
    }
}
