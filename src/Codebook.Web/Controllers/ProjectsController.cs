using Codebook.Application;
using Codebook.Domain;
using Codebook.Infrastructure;
using Codebook.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Codebook.Web.Controllers;

[Authorize(Roles=Roles.Owner+","+Roles.Employee)]
[Route("azienda/progetti",Order=-2)]
public sealed class ProjectsController(CodebookDbContext db):Controller
{
    private bool Admin=>User.IsInRole(Roles.Owner);
    private IQueryable<BusinessEntry> Jobs=>db.BusinessEntries.Where(x=>x.Module=="progetti");
    private IQueryable<BusinessEntry> Clients=>db.BusinessEntries.Where(x=>x.Module=="clienti");
    private IQueryable<BusinessEntry> Receipts=>db.BusinessEntries.Where(x=>x.Module=="incassi" && x.JobId!=null);
    private IActionResult Back(Guid id,string? message=null)
    {
        if(message!=null) TempData["Notice"]=message;
        return RedirectToAction(nameof(Details),new{id});
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q,string? stato)
    {
        var query=Jobs.AsNoTracking();
        if(ProjectInput.States.Contains(stato)) query=query.Where(x=>x.Status==stato);
        var list=await query.OrderByDescending(x=>x.UpdatedAt).ToListAsync();
        var clients=await Clients.ToDictionaryAsync(x=>x.Id,x=>x.Title);
        var payments=Admin?await Receipts.AsNoTracking().ToListAsync():new List<BusinessEntry>();
        var byJob=payments.ToLookup(x=>x.JobId);
        var rows=list.Select(x=>new ProjectRow(x,clients.GetValueOrDefault(x.ClientId??Guid.Empty),JobBalance.For(x,byJob[x.Id])));
        if(!string.IsNullOrWhiteSpace(q))
            rows=rows.Where(r=>new[]{r.Job.Title,r.Client,r.Job.Category,r.Job.Priority,r.Job.Notes}
                .Any(v=>v?.Contains(q.Trim(),StringComparison.CurrentCultureIgnoreCase)==true));
        ViewData["Q"]=q; ViewData["State"]=stato;
        return View(rows.ToList());
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id)
    {
        var job=await Jobs.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id);
        if(job==null) return NotFound();
        var name=await Clients.Where(c=>c.Id==job.ClientId).Select(c=>c.Title).FirstOrDefaultAsync();
        var payments=Admin?await Receipts.AsNoTracking().Where(x=>x.JobId==id).OrderByDescending(x=>x.Date).ToListAsync():new List<BusinessEntry>();
        var showCosts=Admin;
        var parts=await db.ProjectParts.AsNoTracking().Where(x=>x.ProjectId==id && (showCosts || x.Kind!="costo"))
            .OrderBy(x=>x.CreatedAt).Select(x=>new ProjectPart{Id=x.Id,ProjectId=x.ProjectId,ParentId=x.ParentId,
                Due=x.Due,DueTime=x.DueTime,Priority=x.Priority,InProgress=x.InProgress,Kind=x.Kind,Label=x.Label,Quantity=x.Quantity,Done=x.Done,CreatedAt=x.CreatedAt}).ToListAsync();
        var balance=JobBalance.For(job,payments);
        return View(new ProjectPage(new ProjectRow(job,name,balance),parts,payments,ProjectMetrics.Calculate(parts,balance.Paid,job.Amount)));
    }

    private async Task<IActionResult> Form(ProjectInput input)
    {
        ViewData["Clients"]=await Clients.AsNoTracking().OrderBy(x=>x.Title).ToListAsync();
        return View("Form",input);
    }

    [HttpGet("nuovo")]
    public Task<IActionResult> New(Guid? clientId)=>Form(new ProjectInput{ClientId=clientId});

    [HttpGet("{id:guid}/modifica")]
    public async Task<IActionResult> Edit(Guid id)
    {
        var job=await Jobs.SingleOrDefaultAsync(x=>x.Id==id);
        if(job==null) return NotFound();
        return await Form(new ProjectInput{Title=job.Title,Category=job.Category??"Altro",Priority=job.Priority??"Normale",
            ClientId=job.ClientId,Status=job.Status??"Da iniziare",Progress=ProjectMetrics.Percent(job),
            Notes=job.Notes,Amount=Admin?job.Amount?.ToString("0.00"):null});
    }

    [HttpPost("nuovo"),HttpPost("{id:guid}/modifica")]
    public async Task<IActionResult> Save([FromRoute] Guid? id,ProjectInput input)
    {
        if(!ProjectInput.States.Contains(input.Status)|| !ProjectInput.Types.Contains(input.Category)|| !ProjectInput.Levels.Contains(input.Priority))
            ModelState.AddModelError("","Verifica stato, tipologia e priorità.");
        if(input.ClientId.HasValue && !await Clients.AnyAsync(c=>c.Id==input.ClientId))
            ModelState.AddModelError("","Cliente non disponibile.");
        decimal? agreed=null;
        if(Admin && !string.IsNullOrWhiteSpace(input.Amount))
        {
            if(ProjectMetrics.ParseValue(input.Amount,out var amount)) agreed=amount;
            else ModelState.AddModelError("Amount","Importo non valido. Usa al massimo due decimali.");
        }
        if(!ModelState.IsValid) return await Form(input);
        await using var tx=await db.Database.BeginTransactionAsync();
        BusinessEntry job;
        if(id is Guid key)
        {
            var locked=await db.BusinessEntries.FromSqlInterpolated(
                $"""SELECT * FROM "BusinessEntries" WHERE "Id"={key} AND "Module"='progetti' FOR UPDATE""").ToListAsync();
            if(locked.Count!=1) return NotFound();
            job=locked[0];
        }
        else job=new BusinessEntry{Module="progetti",CreatedAt=DateTimeOffset.UtcNow};
        var receipts=await Receipts.Where(x=>x.JobId==job.Id).ToListAsync();
        if(!Admin) agreed=job.Amount;
        if(receipts.Count>0 && input.ClientId!=job.ClientId)
            ModelState.AddModelError("","Ci sono pagamenti collegati. Non puoi cambiare cliente.");
        if(!JobBalance.ValidChange(receipts,input.Status,agreed))
            ModelState.AddModelError("","Verifica gli incassi. Il valore deve coprire i pagamenti e solo gli acconti sono ammessi prima del completamento.");
        if(!ModelState.IsValid) return await Form(input);
        var completed=input.Status=="Completato" && job.Status!="Completato";
        job.Title=string.IsNullOrWhiteSpace(input.Title)?"Progetto "+job.Id.ToString("N")[..8]:input.Title.Trim();
        job.Notes=input.Notes?.Trim(); job.Category=input.Category; job.Priority=input.Priority;
        job.ClientId=input.ClientId; job.Amount=agreed; job.Status=input.Status;
        job.Progress=input.Progress; job.Progress=ProjectMetrics.Percent(job);
        job.UpdatedAt=DateTimeOffset.UtcNow;
        if(!id.HasValue) db.BusinessEntries.Add(job);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        if(completed && Admin && job.ClientId!=null && (agreed==null || agreed>receipts.Sum(x=>x.Amount??0m)))
            return RedirectToAction("Collect","Customers",new{jobId=job.Id});
        return Back(job.Id,"Progetto salvato.");
    }

    [HttpPost("{id:guid}/aggiungi")]
    [RequestSizeLimit(11_000_000)]
    public async Task<IActionResult> Add(Guid id,string kind,string? label,string? quantity,Guid? parentId,IFormFile? attachment)
    {
        if(!await Jobs.AnyAsync(x=>x.Id==id)) return NotFound();
        if(kind is not ("attivita" or "ore" or "costo" or "file")) return BadRequest();
        if(kind=="costo" && !Admin) return Forbid();
        var part=new ProjectPart{ProjectId=id,Kind=kind,Label=label?.Trim()??""};
        if(kind=="attivita")
        {
            if(part.Label.Length==0) return Back(id,"Scrivi una descrizione dell’attività.");
            if(parentId!=null)
            {
                var parent=await db.ProjectParts.SingleOrDefaultAsync(x=>x.ProjectId==id && x.Id==parentId && x.Kind=="attivita" && x.ParentId==null);
                if(parent==null) return NotFound();
                part.ParentId=parent.Id; parent.Done=false;
            }
        }
        if(kind is "ore" or "costo")
        {
            if(!ProjectMetrics.ParseValue(quantity,out var value) || value<=0)
                return Back(id,"Inserisci un valore positivo con al massimo due decimali.");
            part.Quantity=value;
            if(part.Label.Length==0) part.Label=kind=="ore"?"Ore di lavoro":"Spesa";
        }
        if(kind=="file")
        {
            if(attachment==null || attachment.Length is <=0 or >10485760) return Back(id,"Scegli un file fino a 10 MB.");
            part.Label=Path.GetFileName(attachment.FileName.Replace('\\','/'));
            if(Path.GetExtension(part.Label).ToLowerInvariant() is not (".pdf" or ".jpg" or ".jpeg" or ".png" or ".txt" or ".docx" or ".xlsx" or ".zip"))
                return Back(id,"Formato non ammesso. Scegli PDF, JPG, PNG, TXT, DOCX, XLSX o ZIP.");
            using var ms=new MemoryStream();
            await attachment.CopyToAsync(ms);
            part.Data=ms.ToArray();
        }
        if(part.Label.Length>250) return Back(id,"Usa un nome di massimo 250 caratteri.");
        db.ProjectParts.Add(part);
        await db.SaveChangesAsync();
        return Back(id);
    }

    [HttpGet("{id:guid}/allegato/{partId:guid}")]
    public async Task<IActionResult> Download(Guid id,Guid partId)
    {
        var part=await db.ProjectParts.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==partId && x.ProjectId==id && x.Kind=="file");
        if(part?.Data==null) return NotFound();
        Response.Headers["X-Content-Type-Options"]="nosniff";
        return File(part.Data,"application/octet-stream",part.Label);
    }

    [HttpPost("{id:guid}/stato/{partId:guid}")]
    public async Task<IActionResult> Toggle(Guid id,Guid partId)
    {
        var task=await db.ProjectParts.SingleOrDefaultAsync(x=>x.ProjectId==id && x.Id==partId && x.Kind=="attivita");
        if(task==null) return NotFound();
        if(!task.Done && await db.ProjectParts.AnyAsync(x=>x.ParentId==partId && !x.Done))
            return Back(id,"Completa prima le sottoattività.");
        task.Done=!task.Done; task.InProgress=false;
        if(!task.Done && task.ParentId!=null)
        {
            var parent=await db.ProjectParts.SingleAsync(x=>x.Id==task.ParentId && x.ProjectId==id);
            parent.Done=false;
        }
        await db.SaveChangesAsync();
        return Back(id);
    }

    [HttpPost("{id:guid}/rimuovi/{partId:guid}")]
    public async Task<IActionResult> Remove(Guid id,Guid partId)
    {
        var part=await db.ProjectParts.SingleOrDefaultAsync(x=>x.ProjectId==id && x.Id==partId);
        if(part==null) return NotFound();
        if(part.Kind=="costo" && !Admin) return Forbid();
        if(await db.ProjectParts.AnyAsync(x=>x.ParentId==partId)) return Back(id,"Rimuovi prima le sottoattività.");
        db.ProjectParts.Remove(part);
        await db.SaveChangesAsync();
        return Back(id);
    }

    [HttpGet("{id:guid}/elimina")]
    public async Task<IActionResult> ConfirmDelete(Guid id)
    {
        var job=await Jobs.SingleOrDefaultAsync(x=>x.Id==id);
        return job==null?NotFound():View("Delete",job);
    }
    [HttpPost("{id:guid}/elimina")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var job=await Jobs.SingleOrDefaultAsync(x=>x.Id==id);
        if(job==null) return NotFound();
        if(await Receipts.AnyAsync(x=>x.JobId==id) || await db.ProjectParts.AnyAsync(x=>x.ProjectId==id))
            return Back(id,"Il progetto ha pagamenti, attività, ore, costi o allegati collegati. Eliminazione bloccata.");
        db.Remove(job);
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }
}
