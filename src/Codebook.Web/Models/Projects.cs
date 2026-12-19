using System.ComponentModel.DataAnnotations;
using Codebook.Application;
using Codebook.Domain;

namespace Codebook.Web.Models;
public sealed class ProjectInput
{
    public static readonly string[] Types=["Sito web","Gestionale","Assistenza","Grafica","Altro"];
    public static readonly string[] Levels=["Bassa","Normale","Alta","Urgente"];
    public static readonly string[] States=["Da iniziare","In corso","In attesa","Completato"];
    [StringLength(150)] public string? Title {get;set;}
    public Guid? ClientId {get;set;}
    public string Category {get;set;}="Altro";
    public string Priority {get;set;}="Normale";
    public string Status {get;set;}="Da iniziare";
    [Range(0,100)] public int Progress {get;set;}
    [StringLength(20)] public string? Amount {get;set;}
    [StringLength(2000)] public string? Notes {get;set;}
}
public record ProjectRow(BusinessEntry Job,string? Client,JobBalance Balance);
public record ProjectPage(ProjectRow Row,List<ProjectPart> Parts,List<BusinessEntry> Payments,ProjectMetrics Metrics);
