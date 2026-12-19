namespace Codebook.Application;
public static class PersonalRules
{
    public static bool Late(EntryRow x,DateOnly date,TimeOnly now)=>x.Status!="Fatto" &&
        (x.Date<date || (x.Date==date && x.Time.HasValue && x.Time.Value<new TimeOnly(now.Hour,now.Minute)));
    public static IEnumerable<EntryRow> Sorted(IEnumerable<EntryRow> rows)=>rows.OrderBy(x=>x.Status=="Fatto")
        .ThenBy(x=>x.Date??DateOnly.MaxValue).ThenBy(x=>x.Time??TimeOnly.MaxValue);
    public static DateOnly PageDate(EntryRow row)=>row.Date??DateOnly.FromDateTime(
        TimeZoneInfo.ConvertTimeBySystemTimeZoneId(row.UpdatedAt,"Europe/Rome").DateTime);
}
