namespace Codebook.Application;

public sealed record LedgerLine(EntryRow Row, decimal? Balance);
public sealed record PersonalLedger(DateOnly Today, DateOnly Month, decimal Balance, decimal Income,
    decimal Expenses, IReadOnlyList<LedgerLine> Lines, string? Search)
{
    public static PersonalLedger Build(IEnumerable<EntryRow> entries, DateOnly today, DateOnly month, string? search=null)
    {
        decimal balance=0, income=0, expenses=0;
        var lines=new List<LedgerLine>();
        search=search?.Trim();
        foreach(var row in entries.OrderBy(x=>x.Date).ThenBy(x=>x.UpdatedAt).ThenBy(x=>x.Id))
        {
            if(row.Date is not DateOnly day || row.Status is not ("Entrata" or "Uscita")) continue;
            bool incoming=row.Status=="Entrata";
            var value=row.Amount??0m;
            bool selected=day.Year==month.Year && day.Month==month.Month;
            if(day<=today)
            {
                balance+=incoming?value:-value;
                if(selected)
                {
                    if(incoming) income+=value;
                    else expenses+=value;
                }
            }
            if(selected && (string.IsNullOrEmpty(search) || row.Title.Contains(search,StringComparison.CurrentCultureIgnoreCase)
                || row.Notes?.Contains(search,StringComparison.CurrentCultureIgnoreCase)==true))
                lines.Add(new(row,day<=today?balance:null));
        }
        lines.Reverse();
        return new(today,new DateOnly(month.Year,month.Month,1),balance,income,expenses,lines,search);
    }
}
