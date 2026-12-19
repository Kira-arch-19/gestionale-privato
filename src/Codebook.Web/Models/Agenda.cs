using System.ComponentModel.DataAnnotations;
using Codebook.Application;
namespace Codebook.Web.Models;

public sealed class AgendaInput
{
    [StringLength(150)] public string? Title {get;set;}
    public string? Type {get;set;}
    [Required(ErrorMessage="Scegli una data.")] public DateOnly? Start {get;set;}
    public DateOnly? End {get;set;}
    public TimeOnly? From {get;set;}
    public TimeOnly? Until {get;set;}
    [StringLength(250)] public string? Place {get;set;}
    [StringLength(2000)] public string? Notes {get;set;}
    public Guid? Client {get;set;}
    public Guid? Project {get;set;}
}
public record CalendarLine(Guid Id,string Source,string Title,string Type,DateOnly Start,DateOnly? End,
    TimeOnly? From,TimeOnly? Until,string? Place,string? Notes,string? Client,string? Project,bool Closed,string? Priority)
{
    public string Clock(DateOnly day)
    {
        if(From==null) return "Tutto il giorno";
        if(End>Start && day>Start) return day==End && Until.HasValue?"Fino alle "+Until.Value.ToString("HH:mm"):"In corso";
        return From.Value.ToString("HH:mm")+((End==null || End==Start) && Until.HasValue?" – "+Until.Value.ToString("HH:mm"):"");
    }
}
public record CalendarPage(string Area,DateOnly Today,DateOnly Day,DateOnly Start,DateOnly End,string Mode,
    string? Query,string? Filter,bool ShowDone,List<CalendarLine> Items,string[] Categories)
{
    public List<CalendarLine> On(DateOnly day)=>Items.Where(x=>CalendarRules.Includes(day,x.Start,x.End))
        .OrderBy(x=>x.Start<day?null:x.From).ThenBy(x=>x.Title).ToList();
}
