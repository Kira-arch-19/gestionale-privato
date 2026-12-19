namespace Codebook.Application;

public static class CalendarRules
{
    public static DateOnly Monday(DateOnly date)=>date.AddDays(-(((int)date.DayOfWeek+6)%7));
    public static (DateOnly Start,DateOnly End) Span(DateOnly day,string mode)
    {
        if(mode=="giorno") return (day,day);
        if(mode=="settimana") return (Monday(day),Monday(day).AddDays(6));
        var first=new DateOnly(day.Year,day.Month,1);
        return (Monday(first),Monday(first.AddMonths(1).AddDays(-1)).AddDays(6));
    }
    public static bool Valid(DateOnly day, DateOnly? end,TimeOnly? from,TimeOnly? until)
        => (end??day)>=day && (until==null || (from!=null && (end>day || until>from)));
    public static bool Includes(DateOnly day,DateOnly start,DateOnly? end)=>day>=start && day<=(end??start);
}
