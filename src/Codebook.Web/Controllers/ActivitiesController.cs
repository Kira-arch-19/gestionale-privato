using Codebook.Application;
using Codebook.Domain;
using Codebook.Infrastructure;
using Codebook.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Codebook.Web.Controllers;

[Authorize(Roles=Roles.Owner+","+Roles.Employee)]
[Route("azienda/attivita",Order=-3)]
public sealed class ActivitiesController(CodebookDbContext db):Controller
{
    private IQueryable<BusinessEntry> Standalone=>db.BusinessEntries.Where(x=>x.Module=="attivita");
    private IQueryable<ProjectPart> Tasks=>db.ProjectParts.Where(x=>x.Kind=="attivita");
    private IQueryable<BusinessEntry> Jobs=>db.BusinessEntries.Where(x=>x.Module=="progetti");
    private IQueryable<BusinessEntry> Clients=>db.BusinessEntries.Where(x=>x.Module=="clienti");
    private Task<List<ActivityChoice>> ClientList()=>Clients.OrderBy(x=>x.Title).Select(x=>new ActivityChoice(x.Id,x.Title,null)).ToListAsync();
    private Task<List<ActivityChoice>> JobList()=>Jobs.OrderBy(x=>x.Title).Select(x=>new ActivityChoice(x.Id,x.Title,x.ClientId)).ToListAsync();
    private IActionResult Back(string? message=null,string? back=null)
    {
        if(message!=null) TempData["Notice"]=message;
        if(!string.IsNullOrEmpty(back) && Url.IsLocalUrl(back)) return LocalRedirect(back);
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("")]
    public async Task<IActionResult> Index([FromQuery] ActivityFilter filter)
    {
        var clients=await ClientList();
        var jobs=await JobList();
        var names=clients.ToDictionary(x=>x.Id,x=>x.Title);
        var projects=jobs.ToDictionary(x=>x.Id);
        var now=TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow,"Europe/Rome").DateTime;
        var all=new List<ActivityRow>();
        foreach(var x in await Standalone.AsNoTracking().ToListAsync())
        {
            var state=x.Status??"Da fare";
            all.Add(new(x.Id,x.Title,x.Notes,state,x.Priority??"Normale",x.Date,x.Time,x.ClientId,names.GetValueOrDefault(x.ClientId??Guid.Empty),
                null,null,null,ActivityRules.Deadline(x.Date,x.Time,state,now)));
        }
        var tasks=await Tasks.AsNoTracking().ToListAsync();
        var labels=tasks.ToDictionary(x=>x.Id,x=>x.Label);
        foreach(var x in tasks)
        {
            if(!projects.TryGetValue(x.ProjectId,out var job)) continue;
            var state=ActivityRules.State(x.Done,x.InProgress);
            all.Add(new(x.Id,x.Label,x.Notes,state,x.Priority??"Normale",x.Due,x.DueTime,job.Related,names.GetValueOrDefault(job.Related??Guid.Empty),
                job.Id,job.Title,labels.GetValueOrDefault(x.ParentId??Guid.Empty),ActivityRules.Deadline(x.Due,x.DueTime,state,now)));
        }
        var results=all.Where(r=>(filter.Client==null || filter.Client==r.ClientId)
            && (filter.Project==null || filter.Project==r.ProjectId)
            && (filter.Status==null || filter.Status==r.State)
            && (filter.Priority==null || filter.Priority==r.Priority)
            && (string.IsNullOrWhiteSpace(filter.Q) || new[]{r.Title,r.Notes,r.Client,r.Project,r.Parent}.Any(t=>t?.Contains(filter.Q.Trim(),StringComparison.CurrentCultureIgnoreCase)==true)))
            .OrderBy(x=>x.State=="Completato").ThenBy(x=>x.Due??DateOnly.MaxValue)
            .ThenBy(x=>x.At??TimeOnly.MaxValue).ThenBy(x=>ActivityRules.PriorityRank(x.Priority)).ThenBy(x=>x.Title).ToList();
        return View(new ActivityPage(filter,results,clients,jobs));
    }

    private async Task<IActionResult> Form(ActivityInput input,Guid? id)
    {
        ViewData["Clients"]=await ClientList();
        ViewData["Projects"]=await JobList();
        ViewData["Parents"]=await Tasks.Where(x=>x.ParentId==null && x.Id!=id).OrderBy(x=>x.Label)
            .Select(x=>new ActivityChoice(x.Id,x.Label,x.ProjectId)).ToListAsync();
        return View("Form",input);
    }

    [HttpGet("nuovo")]
    public Task<IActionResult> New(Guid? client,Guid? project,Guid? parent)=>Form(new ActivityInput{ClientId=client,ProjectId=project,ParentId=parent},null);

    [HttpGet("{id:guid}/modifica")]
    public async Task<IActionResult> Edit(Guid id)
    {
        var row=await Standalone.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id);
        if(row!=null) return await Form(new ActivityInput{Title=row.Title,Notes=row.Notes,Due=row.Date,At=row.Time,
            ClientId=row.ClientId,Priority=row.Priority??"Normale",Status=row.Status??"Da fare"},id);
        var task=await Tasks.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id);
        if(task==null) return NotFound();
        return await Form(new ActivityInput{Title=task.Label,Notes=task.Notes,Due=task.Due,At=task.DueTime,ProjectId=task.ProjectId,
            ParentId=task.ParentId,Priority=task.Priority??"Normale",Status=ActivityRules.State(task.Done,task.InProgress)},id);
    }

    [HttpPost("nuovo"),HttpPost("{id:guid}/modifica")]
    public async Task<IActionResult> Save([FromRoute] Guid? id,ActivityInput input)
    {
        if(!ActivityInput.States.Contains(input.Status)||!ProjectInput.Levels.Contains(input.Priority)) return BadRequest();
        if(input.At!=null && input.Due==null) ModelState.AddModelError("Due","Per indicare un’ora scegli anche la data.");
        if(input.ProjectId==null && input.Title?.Length>150) ModelState.AddModelError("Title","Per le attività senza progetto il limite è 150 caratteri.");
        if(!ModelState.IsValid) return await Form(input,id);
        await using var tx=await db.Database.BeginTransactionAsync();
        var row=id.HasValue?await Standalone.SingleOrDefaultAsync(x=>x.Id==id):null;
        var task=id.HasValue?await Tasks.SingleOrDefaultAsync(x=>x.Id==id):null;
        if(id.HasValue && row==null && task==null) return NotFound();
        var key=id??Guid.NewGuid();
        var label=string.IsNullOrWhiteSpace(input.Title)?"Attività "+key.ToString("N")[..8]:input.Title.Trim();
        var children=await Tasks.Where(x=>x.ParentId==key).ToListAsync();
        if(children.Count>0 && (input.ParentId!=null || input.ProjectId!=task?.ProjectId))
            ModelState.AddModelError("","Sposta prima le sottoattività.");
        if(input.Status=="Completato" && children.Any(x=>!x.Done))
            ModelState.AddModelError("","Completa prima le sottoattività.");
        if(input.ProjectId!=null)
        {
            if(!await Jobs.AnyAsync(x=>x.Id==input.ProjectId)) return NotFound();
            ProjectPart? parent=null;
            if(input.ParentId!=null)
            {
                parent=await Tasks.SingleOrDefaultAsync(x=>x.Id==input.ParentId && x.ParentId==null && x.ProjectId==input.ProjectId && x.Id!=key);
                if(parent==null) ModelState.AddModelError("","Seleziona un’attività principale dello stesso progetto.");
            }
            if(!ModelState.IsValid) return await Form(input,id);
            if(task==null)
            {
                task=new ProjectPart{Id=key,Kind="attivita",CreatedAt=row?.CreatedAt??DateTimeOffset.UtcNow};
                db.ProjectParts.Add(task);
                if(row!=null) db.BusinessEntries.Remove(row);
            }
            task.Label=label; task.ProjectId=input.ProjectId.Value; task.ParentId=input.ParentId;
            task.Done=input.Status=="Completato"; task.InProgress=input.Status=="In corso";
            task.Due=input.Due; task.DueTime=input.At; task.Notes=input.Notes?.Trim(); task.Priority=input.Priority;
            if(parent!=null && !task.Done && parent.Done){parent.Done=false;parent.InProgress=true;}
        }
        else
        {
            if(input.ClientId!=null && !await Clients.AnyAsync(x=>x.Id==input.ClientId)) return NotFound();
            if(input.ParentId!=null) ModelState.AddModelError("","Per una sottoattività scegli un progetto.");
            if(!ModelState.IsValid) return await Form(input,id);
            if(row==null)
            {
                row=new BusinessEntry{Id=key,Module="attivita",CreatedAt=task?.CreatedAt??DateTimeOffset.UtcNow};
                db.BusinessEntries.Add(row);
                if(task!=null) db.ProjectParts.Remove(task);
            }
            row.Title=label;row.Notes=input.Notes?.Trim();row.ClientId=input.ClientId;
            row.Status=input.Status;row.Priority=input.Priority;row.Date=input.Due;row.Time=input.At;row.UpdatedAt=DateTimeOffset.UtcNow;
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Back("Attività salvata.");
    }

    [HttpPost("{id:guid}/stato")]
    public async Task<IActionResult> SetState(Guid id,string state,string? back)
    {
        if(!ActivityInput.States.Contains(state)) return BadRequest();
        var row=await Standalone.SingleOrDefaultAsync(x=>x.Id==id);
        if(row!=null){row.Status=state;row.UpdatedAt=DateTimeOffset.UtcNow;}
        else
        {
            var task=await Tasks.SingleOrDefaultAsync(x=>x.Id==id);
            if(task==null) return NotFound();
            if(state=="Completato" && await Tasks.AnyAsync(x=>x.ParentId==id && !x.Done))
                return Back("Completa prima le sottoattività.",back);
            task.Done=state=="Completato"; task.InProgress=state=="In corso";
            if(!task.Done && task.ParentId!=null)
            {
                var parent=await Tasks.SingleAsync(x=>x.Id==task.ParentId && x.ProjectId==task.ProjectId);
                if(parent.Done){parent.Done=false;parent.InProgress=true;}
            }
        }
        await db.SaveChangesAsync();
        return Back("Stato aggiornato.",back);
    }

    [HttpGet("{id:guid}/elimina")]
    public async Task<IActionResult> ConfirmDelete(Guid id)
    {
        var title=await Standalone.Where(x=>x.Id==id).Select(x=>x.Title).SingleOrDefaultAsync()
            ?? await Tasks.Where(x=>x.Id==id).Select(x=>x.Label).SingleOrDefaultAsync();
        return title==null?NotFound():View("Delete",model:title);
    }

    [HttpPost("{id:guid}/elimina")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var row=await Standalone.SingleOrDefaultAsync(x=>x.Id==id);
        if(row!=null) db.BusinessEntries.Remove(row);
        else
        {
            var task=await Tasks.SingleOrDefaultAsync(x=>x.Id==id);
            if(task==null) return NotFound();
            if(await Tasks.AnyAsync(x=>x.ParentId==id)) return Back("Rimuovi o sposta prima le sottoattività.");
            db.ProjectParts.Remove(task);
        }
        await db.SaveChangesAsync();
        return Back("Attività eliminata.");
    }
}
