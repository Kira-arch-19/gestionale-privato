using Codebook.Application;
using Codebook.Domain;
using Codebook.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Codebook.Web.Models;

public record BoardLine(Guid Id,string Title,string? Context,DateOnly? Due,TimeOnly? At,DateTimeOffset Created,bool Done,string Target);
public record BoardGroup(string Heading,string Empty,List<BoardLine> Rows,bool Recent=false);
public record BestClient(Guid Id,string Name,decimal Paid);
public record CompanySummary(DateTime Local,int Clients,int Completed,int Open,PeriodFigures[] Money,BestClient? Best,
    List<BoardGroup> Groups,int Outstanding,List<ActivityChoice> Options)
{
    public static async Task<CompanySummary> Load(CodebookDbContext db,bool admin,CancellationToken ct)
    {
        var zone=TimeZoneInfo.FindSystemTimeZoneById("Europe/Rome");
        var now=TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,zone).DateTime;
        var today=DateOnly.FromDateTime(now);
        var entries=db.BusinessEntries.AsNoTracking();
        var clients=await entries.Where(x=>x.Module=="clienti").ToDictionaryAsync(x=>x.Id,x=>x.Title,ct);
        var jobs=await entries.Where(x=>x.Module=="progetti").Select(x=>new{x.Id,x.Title,x.ClientId,x.Status}).ToDictionaryAsync(x=>x.Id,ct);
        var lines=(await entries.Where(x=>x.Module=="attivita").ToListAsync(ct))
            .Select(x=>new BoardLine(x.Id,x.Title,clients.GetValueOrDefault(x.ClientId??Guid.Empty),x.Date,x.Time,x.CreatedAt,x.Status=="Completato","Activities")).ToList();
        var reminders=lines.Where(x=>x.Context!=null).ToList();
        var milestones=new List<BoardLine>();
        foreach(var t in await db.ProjectParts.AsNoTracking().Where(x=>x.Kind=="attivita").ToListAsync(ct))
        {
            if(!jobs.TryGetValue(t.ProjectId,out var j)) continue;
            lines.Add(new(t.Id,t.Label,j.Title,t.Due,t.DueTime,t.CreatedAt,t.Done,"Activities"));
            if(!t.Done && t.Due!=null && j.Status!="Completato")
                milestones.Add(new(j.Id,j.Title,t.Label,t.Due,t.DueTime,t.CreatedAt,false,"Projects"));
        }
        var events=await entries.Where(x=>x.Module=="agenda" && x.Date!=null && ((x.EndDate??x.Date)>=today || x.Status=="Consegna")).ToListAsync(ct);
        foreach(var e in events.Where(x=>x.Status=="Consegna" && x.AgendaProjectId!=null))
        {
            if(jobs.TryGetValue(e.AgendaProjectId!.Value,out var j) && j.Status!="Completato" && (e.EndDate??e.Date)>=today)
                milestones.Add(new(j.Id,j.Title,"Consegna · "+e.Title,e.EndDate??e.Date,e.EndTime??e.Time,e.CreatedAt,false,"Projects"));
        }
        var upcoming=events.Where(x=>(x.EndDate??x.Date)>today || ((x.EndDate??x.Date)==today && (x.EndTime??x.Time??TimeOnly.MaxValue)>=TimeOnly.FromDateTime(now)))
            .Select(e=>new BoardLine(e.Id,e.Title,e.Place??e.Status,e.Date,e.Time,e.CreatedAt,false,"Agenda")).ToList();
        bool Late(BoardLine x)=>ActivityRules.Deadline(x.Due,x.At,"Da fare",now)=="scadute";
        IEnumerable<BoardLine> Ordered(IEnumerable<BoardLine> set)=>set.Where(x=>x.Due.HasValue && !x.Done)
            .OrderBy(x=>x.Due).ThenBy(x=>x.At??TimeOnly.MaxValue).ThenBy(x=>x.Title);
        List<BoardLine> Next(IEnumerable<BoardLine> set)=>Ordered(set).Where(x=>!Late(x)).Take(5).ToList();
        var projectRows=Ordered(milestones).OrderBy(Late).DistinctBy(x=>x.Id).ToList();
        var groups=new List<BoardGroup>{
            new("Promemoria clienti","Nessun promemoria in arrivo.",Next(reminders)),
            new("Attività in scadenza","Nessuna scadenza in arrivo.",Next(lines)),
            new("Progetti da completare","Nessun progetto aperto con scadenze.",projectRows.Take(5).ToList()),
            new("Attività recenti","Nessuna attività registrata.",lines.OrderByDescending(x=>x.Created).Take(5).ToList(),true),
            new("Attività scadute","Nessuna attività scaduta.",Ordered(lines).Where(Late).Reverse().Take(5).ToList()),
            new("Prossimi impegni","Agenda libera.",upcoming.OrderBy(x=>x.Due).ThenBy(x=>x.At).Take(5).ToList())
        };
        PeriodFigures[] money=[];
        BestClient? best=null;
        int outstanding=0;
        if(admin)
        {
            var paid=await entries.Where(x=>x.Module=="incassi" && x.Date<=today).ToListAsync(ct);
            var costs=await db.ProjectParts.AsNoTracking().Where(x=>x.Kind=="costo").Select(x=>new{x.CreatedAt,x.Quantity}).ToListAsync(ct);
            money=OverviewRules.Figures(today,paid,costs.Select(x=>new DatedCost(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(x.CreatedAt,zone).DateTime),x.Quantity??0m)));
            best=paid.Where(x=>x.ClientId.HasValue && clients.ContainsKey(x.ClientId.Value)).GroupBy(x=>x.ClientId!.Value)
                .Select(g=>new BestClient(g.Key,clients[g.Key],g.Sum(x=>x.Amount??0m))).Where(x=>x.Paid>0)
                .OrderByDescending(x=>x.Paid).ThenBy(x=>x.Name).FirstOrDefault();
            var settled=paid.Where(x=>x.PaidMonth==OverviewRules.Month(today)).Select(x=>x.PlanId).ToHashSet();
            outstanding=(await entries.Where(x=>x.Module=="canoni").ToListAsync(ct)).Count(x=>OverviewRules.Due(x,today)&&!settled.Contains(x.Id));
        }
        return new(now,clients.Count,jobs.Values.Count(x=>x.Status=="Completato"),jobs.Values.Count(x=>x.Status!="Completato"),money,best,groups,outstanding,clients.OrderBy(x=>x.Value).Select(x=>new ActivityChoice(x.Key,x.Value)).ToList());
    }
}

public record PlanLine(BusinessEntry Plan,string Client,BusinessEntry? Receipt,bool Due,List<BusinessEntry> Available);
public record PlanPage(DateOnly Month,DateOnly Today,Guid? Client,List<ActivityChoice> Clients,List<PlanLine> Rows);
