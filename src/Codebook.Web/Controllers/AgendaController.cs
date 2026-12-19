using System.Globalization;
using System.Security.Claims;
using Codebook.Application;
using Codebook.Domain;
using Codebook.Infrastructure;
using Codebook.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Codebook.Web.Controllers;

[Authorize(Roles=Roles.Owner+","+Roles.Employee)]
[Route("{areaKey:regex(^azienda$|^personale$)}/agenda",Order=-4)]
public sealed class AgendaController(CodebookDbContext db):Controller
{
    private bool Private=>string.Equals(RouteData.Values["areaKey"]?.ToString(),"personale",StringComparison.OrdinalIgnoreCase);
    private string Area=>Private?"personale":"azienda";
    private bool Access=>!Private || User.IsInRole(Roles.Owner);
    private Guid OwnerId=>Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private IQueryable<PersonalEntry> Mine=>db.PersonalEntries.Where(e=>e.OwnerId==OwnerId);
    private IQueryable<BusinessEntry> Clients=>db.BusinessEntries.Where(e=>e.Module=="clienti");
    private IQueryable<BusinessEntry> Jobs=>db.BusinessEntries.Where(e=>e.Module=="progetti");
    private static DateOnly Today=>DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow,"Europe/Rome").DateTime);
    private string[] Types=>Private ? new string[] {"Impegno","Giorno libero","Ferie","Visita","Altro"} : new string[] {"Appuntamento","Riunione","Consegna","Chiamata","Altro"};
    private static string Mode(string? mode)=>mode is "giorno" or "settimana" or "elenco"?mode:"mese";
    private static DateOnly ParseDay(string? text)=>DateOnly.TryParseExact(text,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var d) && d.Year is >= 1900 and <= 2199 ? d:Today;
    private async Task<IEntry?> Find(Guid id)
    {
        if(Private) return await Mine.SingleOrDefaultAsync(x=>x.Module=="agenda" && x.Id==id);
        return await db.BusinessEntries.SingleOrDefaultAsync(x=>x.Module=="agenda" && x.Id==id);
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(string? day,string? month,string? view,string? q,string? filter,bool done=false)
    {
        if(!Access) return Forbid();
        var selected=ParseDay(day??(month==null?null:month+"-01"));
        var mode=Mode(view);
        var (start,end)=CalendarRules.Span(selected,mode);
        if(mode=="elenco"){start=new DateOnly(selected.Year,selected.Month,1);end=start.AddMonths(1).AddDays(-1);}
        var lines=new List<CalendarLine>();
        if(Private)
        {
            var goalData=await Mine.AsNoTracking().Where(e=>e.Module=="target-base" || e.Module=="target-una" ||
                (e.Module=="movimenti" && e.Date>=SavingsPlan.Start(start) && e.Date<=end)).ToListAsync();
            var plan=new SavingsPlan(goalData,Today);
            for(var period=SavingsPlan.Start(start);period<=end;period=period.AddMonths(1))
            {
                var due=SavingsPlan.Last(period);
                var goal=plan.Result(period);
                if(due<start || due>end || goal.Target is not decimal amount) continue;
                var note=period>plan.Current?"Scadenza di fine mese":$"{goal.Status} · Risparmio netto {goal.Saved:C}";
                lines.Add(new(Guid.Empty,"risparmi",$"Risparmio · {amount:C}","Risparmio",due,null,null,null,null,note,null,null,false,null));
            }
            var rows=await Mine.AsNoTracking().Where(x=>(x.Module=="agenda" || x.Module=="promemoria") &&
                x.Date!=null && x.Date<=end && (x.EndDate??x.Date)>=start).ToListAsync();
            foreach(var e in rows)
                lines.Add(new(e.Id,e.Module,e.Title,e.Module=="agenda"?e.Status??"Altro":"Promemoria",
                    e.Date!.Value,e.EndDate,e.Time,e.EndTime,e.Place,e.Notes,null,null,e.Status=="Fatto",null));
        }
        else
        {
            var clients=await Clients.ToDictionaryAsync(x=>x.Id,x=>x.Title);
            var jobs=await Jobs.Select(x=>new {x.Id,x.Title,x.ClientId}).ToDictionaryAsync(x=>x.Id);
            var rows=await db.BusinessEntries.AsNoTracking().Where(x=>(x.Module=="agenda" || x.Module=="attivita") &&
                x.Date!=null && x.Date<=end && (x.EndDate??x.Date)>=start).ToListAsync();
            foreach(var e in rows)
            {
                var job=jobs.GetValueOrDefault(e.AgendaProjectId??Guid.Empty);
                var client=clients.GetValueOrDefault(job?.ClientId??e.AgendaClientId??e.ClientId??Guid.Empty);
                lines.Add(new(e.Id,e.Module,e.Title,e.Module=="agenda"?e.Status??"Altro":"Attività",
                    e.Date!.Value,e.EndDate,e.Time,e.EndTime,e.Place,e.Notes,client,job?.Title,e.Status=="Completato",e.Priority));
            }
            var tasks=await db.ProjectParts.AsNoTracking().Where(x=>x.Kind=="attivita" && x.Due>=start && x.Due<=end).ToListAsync();
            foreach(var t in tasks)
            {
                var job=jobs.GetValueOrDefault(t.ProjectId);
                lines.Add(new(t.Id,"attivita",t.Label,"Attività",t.Due!.Value,null,t.DueTime,null,null,t.Notes,
                    clients.GetValueOrDefault(job?.ClientId??Guid.Empty),job?.Title,t.Done,t.Priority));
            }
        }
        var categories=Private?Types.Concat(new[]{"Promemoria","Risparmio"}).ToArray():Types.Append("Attività").ToArray();
        if(!categories.Contains(filter)) filter=null;
        lines=lines.Where(x=>(done || !x.Closed) && (filter==null || x.Type==filter)
            && (string.IsNullOrWhiteSpace(q) || new[]{x.Title,x.Place,x.Notes,x.Client,x.Project}.Any(s=>s?.Contains(q.Trim(),StringComparison.CurrentCultureIgnoreCase)==true)))
            .OrderBy(x=>x.Start).ThenBy(x=>x.From).ToList();
        return View(new CalendarPage(Area,Today,selected,start,end,mode,q,filter,done,lines,categories));
    }

    private async Task<IActionResult> Form(AgendaInput input,string? view)
    {
        ViewData["Types"]=Types;
        ViewData["Mode"]=Mode(view);
        if(!Private)
        {
            ViewData["Clients"]=await Clients.OrderBy(x=>x.Title).Select(x=>new ActivityChoice(x.Id,x.Title,null)).ToListAsync();
            ViewData["Projects"]=await Jobs.OrderBy(x=>x.Title).Select(x=>new ActivityChoice(x.Id,x.Title,x.ClientId)).ToListAsync();
        }
        return View("Form",input);
    }

    [HttpGet("nuovo")]
    public async Task<IActionResult> New(string? day,string? view,Guid? client,Guid? project)
    {
        if(!Access) return Forbid();
        return await Form(new AgendaInput{Type=Types[0],Start=ParseDay(day),Client=Private?null:client,Project=Private?null:project},view);
    }

    [HttpGet("{id:guid}/modifica")]
    public async Task<IActionResult> Edit([FromRoute] Guid id,string? view)
    {
        if(!Access) return Forbid();
        var e=await Find(id);
        if(e==null) return NotFound();
        return await Form(new AgendaInput{Title=e.Title,Type=e.Status,Start=e.Date,End=e.EndDate,From=e.Time,Until=e.EndTime,
            Place=e.Place,Notes=e.Notes,Client=(e as BusinessEntry)?.AgendaClientId,Project=(e as BusinessEntry)?.AgendaProjectId},view);
    }

    [HttpPost("nuovo"),HttpPost("{id:guid}/modifica")]
    public async Task<IActionResult> Save([FromRoute] Guid? id,AgendaInput input,string? view)
    {
        if(!Access) return Forbid();
        if(!Types.Contains(input.Type)) ModelState.AddModelError("Type","Scegli un tipo di evento.");
        if(input.Start is DateOnly day && !CalendarRules.Valid(day,input.End,input.From,input.Until))
            ModelState.AddModelError("End","Verifica le date e gli orari. La fine deve seguire l’inizio.");
        if(input.End is DateOnly final && (final.Year<1900 || final.Year>2199)) ModelState.AddModelError("End","Scegli una data tra il 1900 e il 2199.");
        if(input.Start is DateOnly date && (date.Year<1900 || date.Year>2199)) ModelState.AddModelError("Start","Scegli una data tra il 1900 e il 2199.");
        if(!Private)
        {
            if(input.Project!=null)
            {
                if(!await Jobs.AnyAsync(x=>x.Id==input.Project)) ModelState.AddModelError("Project","Progetto non disponibile.");
                input.Client=null;
            }
            else if(input.Client!=null && !await Clients.AnyAsync(x=>x.Id==input.Client))
                ModelState.AddModelError("Client","Cliente non disponibile.");
        }
        if(!ModelState.IsValid) return await Form(input,view);
        IEntry e;
        if(id.HasValue)
        {
            var old=await Find(id.Value);
            if(old==null) return NotFound();
            e=old;
        }
        else
        {
            e=Private?new PersonalEntry{OwnerId=OwnerId}:new BusinessEntry();
            e.Module="agenda"; e.CreatedAt=DateTimeOffset.UtcNow;
            db.Add((object)e);
        }
        if(e is BusinessEntry work){work.AgendaClientId=input.Client;work.AgendaProjectId=input.Project;}
        e.Title=string.IsNullOrWhiteSpace(input.Title)?input.Type!:input.Title.Trim();
        e.Status=input.Type;e.Date=input.Start;e.EndDate=input.End;e.Time=input.From;e.EndTime=input.Until;
        e.Place=input.Place?.Trim();e.Notes=input.Notes?.Trim();e.UpdatedAt=DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        TempData["Notice"]="Evento salvato.";
        return RedirectToAction(nameof(Index),new{areaKey=Area,day=e.Date?.ToString("yyyy-MM-dd"),view=Mode(view)});
    }

    [HttpGet("{id:guid}/elimina")]
    public async Task<IActionResult> ConfirmDelete([FromRoute] Guid id)
    {
        if(!Access) return Forbid();
        var e=await Find(id);
        return e==null?NotFound():View("Delete",e);
    }

    [HttpPost("{id:guid}/elimina")]
    public async Task<IActionResult> Delete([FromRoute] Guid id)
    {
        if(!Access) return Forbid();
        var e=await Find(id);
        if(e==null) return NotFound();
        db.Remove((object)e);
        await db.SaveChangesAsync();
        TempData["Notice"]="Evento eliminato.";
        return RedirectToAction(nameof(Index),new{areaKey=Area,day=e.Date?.ToString("yyyy-MM-dd")});
    }
}
