using System.ComponentModel.DataAnnotations;
using Codebook.Application;
namespace Codebook.Web.Models;

public sealed class ActivityInput
{
    public static readonly string[] States=["Da fare","In corso","Completato"];
    [StringLength(250)] public string? Title {get;set;}
    [StringLength(2000)] public string? Notes {get;set;}
    public string Priority {get;set;}="Normale";
    public string Status {get;set;}="Da fare";
    public Guid? ClientId {get;set;}
    public Guid? ProjectId {get;set;}
    public Guid? ParentId {get;set;}
    public DateOnly? Due {get;set;}
    public TimeOnly? At {get;set;}
}
public record ActivityChoice(Guid Id,string Title,Guid? Related=null);
public record ActivityRow(Guid Id,string Title,string? Notes,string State,string Priority,DateOnly? Due,TimeOnly? At,
    Guid? ClientId,string? Client,Guid? ProjectId,string? Project,string? Parent,string Bucket);
public sealed class ActivityFilter
{
    public string? Q {get;set;}
    public string? Period {get;set;}
    public string? Status {get;set;}
    public string? Priority {get;set;}
    public Guid? Client {get;set;}
    public Guid? Project {get;set;}
}
public record ActivityPage(ActivityFilter Filter,List<ActivityRow> Rows,List<ActivityChoice> Clients,List<ActivityChoice> Projects);
