using System.Security.Claims;
using Codebook.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using Codebook.Application;
using Codebook.Domain;
using Codebook.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Codebook.Web.Controllers;

[Authorize]
[Route("{areaKey:regex(^azienda$|^personale$)}")]
public sealed partial class WorkspaceController(IEntryStore store, CodebookDbContext db) : Controller
{
    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private Workspace WorkspaceFor(string areaKey) => Modules.ParseArea(areaKey)!.Value;
    private bool CanAccess(Workspace workspace) => User.IsInRole(Roles.Owner)
        || (workspace == Workspace.Business && User.IsInRole(Roles.Employee));

    private static DateOnly TodayInItaly()
    {
        var timezone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Rome");
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,timezone).DateTime);
    }

    [HttpGet("azione-rapida")]
    public async Task<IActionResult> Quick([FromRoute] string areaKey,Guid client,string kind)
    {
        if(areaKey!="azienda" || !CanAccess(Workspace.Business)) return Forbid();
        if(!await db.BusinessEntries.AnyAsync(x=>x.Module=="clienti" && x.Id==client)) return NotFound();
        if(kind=="memo") return RedirectToAction("New","Activities",new{client});
        if(!User.IsInRole(Roles.Owner) || kind is not ("payment" or "advance")) return Forbid();
        return RedirectToAction("Item","Customers",new{id=client,kind="incassi",acconto=kind=="advance"});
    }

    [HttpGet("")]
    public async Task<IActionResult> Overview(string areaKey, CancellationToken ct)
    {
        var workspace = WorkspaceFor(areaKey);
        if (!CanAccess(workspace)) return Forbid();
        if(workspace==Workspace.Business)
            return View("Company",await CompanySummary.Load(db,User.IsInRole(Roles.Owner),ct));
        var now=TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow,"Europe/Rome").DateTime;
        var today=DateOnly.FromDateTime(now);
        var clock=TimeOnly.FromDateTime(now);
        var memos=PersonalRules.Sorted(await store.ListAsync(workspace,UserId,"promemoria",ct)).Where(x=>x.Status!="Fatto").ToList();
        var events=(await Mine().AsNoTracking().Where(e=>e.Module=="agenda" && (e.EndDate??e.Date)>=today).ToListAsync(ct))
            .Where(e=>(e.EndDate??e.Date)>today || (e.EndTime??TimeOnly.MaxValue)>=clock)
            .OrderBy(e=>e.Date).ThenBy(e=>e.Time).Take(5)
            .Select(e=>new EntryRow(e.Id,e.Title,e.Notes,e.Status,e.Date,e.EndDate,e.Time,null,null,e.UpdatedAt)).ToList();
        var pages=(await store.ListAsync(workspace,UserId,"idee",ct)).OrderByDescending(PersonalRules.PageDate).ThenByDescending(e=>e.UpdatedAt).Take(3).ToList();
        return View(new PersonalHome(await LoadPlan(ct),memos,events,pages,clock));
    }

    [Authorize(Roles=Roles.Owner),HttpPost("promemoria/{id:guid}/stato")]
    public async Task<IActionResult> MemoState([FromRoute]string areaKey,[FromRoute]Guid id,bool complete,string? origin,string? filter,string? q,CancellationToken ct)
    {
        if(areaKey!="personale") return Forbid();
        var item=await Mine().SingleOrDefaultAsync(e=>e.Module=="promemoria" && e.Id==id,ct);
        if(item==null) return NotFound();
        item.Status=complete?"Fatto":"Da fare";
        item.UpdatedAt=DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        TempData["Notice"]=complete?"Promemoria completato.":"Promemoria riaperto.";
        if(origin=="home") return RedirectToAction(nameof(Overview),new{areaKey});
        return RedirectToAction(nameof(List),new{areaKey,module="promemoria",filter,q});
    }

    [HttpGet("{module}")]
    public async Task<IActionResult> List(string areaKey, string module, string? q, string? month, CancellationToken ct)
    {
        var workspace = WorkspaceFor(areaKey);
        if (!CanAccess(workspace)) return Forbid();
        if (module=="clienti" && workspace==Workspace.Business) return RedirectToAction("Index","Customers");
        var definition = Modules.Find(workspace,module);
        if (definition is null) return NotFound();
        if(workspace==Workspace.Personal && module is ("budget" or "risparmi"))
        {
            var plan=await LoadPlan(ct);
            var selectedMonth=ReadMonth(month)??plan.Current;
            ViewData["Month"]=selectedMonth;
            if(module=="budget") return View("Budget",plan);
            if(selectedMonth>plan.Current) ViewData["FutureMonth"]=selectedMonth;
            ViewData["Month"]=selectedMonth>plan.Current?plan.Current:selectedMonth;
            ViewData["Years"]=int.TryParse(Request.Query["years"].ToString(),out var years) && years is >=1 and <=100?years:5;
            return View("Savings",plan);
        }
        var rows = await store.ListAsync(workspace,UserId,module,ct);
        decimal? income = null, expenses = null;
        if (workspace == Workspace.Personal && module == "movimenti")
        {
            var now=TodayInItaly();
            var period=DateOnly.TryParseExact(month+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,
                DateTimeStyles.None,out var chosen)?chosen:now;

            return View("Finances",PersonalLedger.Build(rows,now,period,q));
        }
        if (!string.IsNullOrWhiteSpace(q))
            rows = rows.Where(x => x.Title.Contains(q,StringComparison.CurrentCultureIgnoreCase)
                || (x.Notes?.Contains(q,StringComparison.CurrentCultureIgnoreCase) ?? false)
                || (module == "clienti" && new[] { x.ContactName, x.ContactEmail, x.ContactPhone, x.Address, x.VatNumber, x.TaxCode, x.Pec, x.Sdi }
                    .Any(value => value?.Contains(q,StringComparison.CurrentCultureIgnoreCase) == true))).ToList();
        if(workspace==Workspace.Personal && module is ("idee" or "promemoria"))
        {
            var instant=TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow,"Europe/Rome").DateTime;
            var date=DateOnly.FromDateTime(instant);
            var clock=TimeOnly.FromDateTime(instant);
            var filter=Request.Query["filter"].ToString();
            if(module=="idee")
            {
                if(definition.Statuses!.Contains(filter)) rows=rows.Where(x=>x.Status==filter).ToList();
                rows=rows.OrderByDescending(PersonalRules.PageDate).ThenByDescending(x=>x.UpdatedAt).ToList();
            }
            else
            {
                rows=PersonalRules.Sorted(rows).Where(x=>filter switch {
                    "fatti"=>x.Status=="Fatto","oggi"=>x.Date==date && x.Status!="Fatto",
                    "scaduti"=>PersonalRules.Late(x,date,clock),"tutti"=>true,_=>x.Status!="Fatto"}).ToList();
            }
            return View("Notebook",new Notebook(module=="idee",rows.ToList(),date,clock,q,filter));
        }
        DateOnly? calendarMonth = null;
        if (module == "agenda")
        {
            var today = TodayInItaly();
            calendarMonth = new DateOnly(today.Year,today.Month,1);
            if (DateOnly.TryParseExact(month + "-01","yyyy-MM-dd",CultureInfo.InvariantCulture,
                DateTimeStyles.None,out var selected) && selected.Year is >= 1901 and <= 2099)
                calendarMonth = selected;
        }
        return View(new ModulePage(definition,rows,q,income,expenses,calendarMonth));
    }

    [HttpGet("{module}/nuovo")]
    public IActionResult Create(string areaKey, string module, string? tipo)
    {
        var workspace = WorkspaceFor(areaKey);
        if (!CanAccess(workspace)) return Forbid();
        var definition = Modules.Find(workspace,module);
        if (definition is null) return NotFound();
        return View("Form",new EntryForm(definition,new EntryDraft
        {
            Date = module=="promemoria" && DateOnly.TryParseExact(Request.Query["day"].ToString(),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var selectedDay)?selectedDay:definition.DateRequired?TodayInItaly():null,
            Status = module=="movimenti" && tipo=="Uscita" ? "Uscita" : definition.Statuses?.FirstOrDefault()
        },null));
    }

    [HttpPost("{module}/nuovo")]
    public async Task<IActionResult> Create(string areaKey, string module, [Bind(Prefix="Draft")] EntryDraft draft, CancellationToken ct)
    {
        var workspace = WorkspaceFor(areaKey);
        if (!CanAccess(workspace)) return Forbid();
        var definition = Modules.Find(workspace,module);
        if (definition is null) return NotFound();
        Validate(definition,draft);
        if (!ModelState.IsValid) return View("Form",new EntryForm(definition,draft,null));
        await store.AddAsync(definition,UserId,draft,ct);
        TempData["Notice"] = "Elemento aggiunto.";
        if(module=="movimenti") return RedirectToAction(nameof(List),new {areaKey,module,month=draft.Date?.ToString("yyyy-MM")});
        return RedirectToAction(nameof(List),new { areaKey,module });
    }

    [HttpGet("{module}/{id:guid}/modifica")]
    public async Task<IActionResult> Edit(string areaKey, string module, Guid id, CancellationToken ct)
    {
        var workspace = WorkspaceFor(areaKey);
        if (!CanAccess(workspace)) return Forbid();
        var definition = Modules.Find(workspace,module);
        if (definition is null) return NotFound();
        var item = await store.GetAsync(workspace,UserId,module,id,ct);
        if(item==null) return NotFound();
        var edit=item.ToDraft();
        if(module=="idee") edit.Date??=PersonalRules.PageDate(item);
        return View("Form",new EntryForm(definition,edit,id));
    }

    [HttpPost("{module}/{id:guid}/modifica")]
    public async Task<IActionResult> Edit(string areaKey, string module, Guid id, [Bind(Prefix="Draft")] EntryDraft draft, CancellationToken ct)
    {
        var workspace = WorkspaceFor(areaKey);
        if (!CanAccess(workspace)) return Forbid();
        var definition = Modules.Find(workspace,module);
        if (definition is null) return NotFound();
        if (await store.GetAsync(workspace,UserId,module,id,ct) is null) return NotFound();
        Validate(definition,draft);
        if (!ModelState.IsValid) return View("Form",new EntryForm(definition,draft,id));
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        if(module=="movimenti" && workspace==Workspace.Personal)
        {
            var owner=UserId;
            var locked=(await db.PersonalEntries.FromSqlInterpolated($"""SELECT * FROM "PersonalEntries" WHERE "Id"={id} AND "OwnerId"={owner} AND "Module"='movimenti' FOR UPDATE""").ToListAsync(ct)).SingleOrDefault();
            if(locked==null) return NotFound();
            if(locked.FixedId!=null && (draft.Status!="Uscita" || SavingsPlan.Start(draft.Date!.Value)!=locked.FixedMonth))
            {
                ModelState.AddModelError("","Scollega prima la spesa in Budget per cambiare mese o tipo.");
                return View("Form",new EntryForm(definition,draft,id));
            }
        }
        if(module=="progetti" && workspace==Workspace.Business)
        {
            await db.BusinessEntries.FromSqlInterpolated($"""SELECT * FROM "BusinessEntries" WHERE "Id"={id} FOR UPDATE""").ToListAsync(ct);
            var receipts=await db.BusinessEntries.AsNoTracking().Where(e=>e.JobId==id && e.Module=="incassi").ToListAsync(ct);
            if(!JobBalance.ValidChange(receipts,draft.Status,draft.Amount))
            {
                ModelState.AddModelError("","Verifica il valore del progetto e gli incassi collegati. Prima del completamento sono ammessi solo acconti.");
                return View("Form",new EntryForm(definition,draft,id));
            }
        }
        if (!await store.UpdateAsync(definition,UserId,id,draft,ct)) return NotFound();
        await tx.CommitAsync(ct);
        TempData["Notice"] = "Modifiche salvate.";
        if(module=="movimenti") return RedirectToAction(nameof(List),new {areaKey,module,month=draft.Date?.ToString("yyyy-MM")});
        return RedirectToAction(nameof(List),new { areaKey,module });
    }

    [HttpGet("{module}/{id:guid}/elimina")]
    public async Task<IActionResult> ConfirmDelete(string areaKey, string module, Guid id, CancellationToken ct)
    {
        var workspace = WorkspaceFor(areaKey);
        if (!CanAccess(workspace)) return Forbid();
        var definition = Modules.Find(workspace,module);
        if (definition is null) return NotFound();
        var item = await store.GetAsync(workspace,UserId,module,id,ct);
        return item is null ? NotFound() : View("Delete",new EntryForm(definition,item.ToDraft(),id));
    }

    [HttpPost("{module}/{id:guid}/elimina")]
    public async Task<IActionResult> Delete(string areaKey, string module, Guid id, CancellationToken ct)
    {
        var workspace = WorkspaceFor(areaKey);
        if (!CanAccess(workspace)) return Forbid();
        if (Modules.Find(workspace,module) is null) return NotFound();
        if(module=="progetti" && workspace==Workspace.Business && await db.BusinessEntries.AnyAsync(e=>e.JobId==id,ct))
        {
            TempData["Notice"]="Non puoi eliminare un lavoro con incassi collegati.";
            return RedirectToAction(nameof(List),new {areaKey,module});
        }
        if (!await store.DeleteAsync(workspace,UserId,module,id,ct)) return NotFound();
        TempData["Notice"] = "Elemento eliminato.";
        return RedirectToAction(nameof(List),new { areaKey,module });
    }

    private void Validate(ModuleDefinition module, EntryDraft draft)
    {
        if(module.Slug is "movimenti" or "budget" or "risparmi")
        {
            if(module.Slug=="risparmi")
            {
                var progress=Request.Form["Draft.Progress"].ToString();
                ModelState.Remove("Draft.Progress");
                draft.Progress=null;
                if(!string.IsNullOrWhiteSpace(progress))
                {
                    if(ProjectMetrics.ParseValue(progress,out var saved)) draft.Progress=saved;
                    else
                    {
                        ModelState.SetModelValue("Draft.Progress",progress,progress);
                        ModelState.AddModelError("Draft.Progress","Verifica la cifra già accantonata.");
                    }
                }
            }
            // Read the original decimal separator before culture-specific grouping can alter the value.
            var raw=Request.Form["Draft.Amount"].ToString();
            ModelState.Remove("Draft.Amount");
            ModelState.SetModelValue("Draft.Amount",raw,raw);
            // SetModelValue recreates this field as Unvalidated. Only validate the
            // replaced field, preserving all other binding and validation errors.
            if(ProjectMetrics.ParseValue(raw,out var parsed) && parsed>0m)
            {
                draft.Amount=parsed;
                ModelState.MarkFieldValid("Draft.Amount");
            }
            else
            {
                draft.Amount=null;
                ModelState.AddModelError("Draft.Amount","Inserisci un importo positivo, ad esempio 1250,50, senza separatori delle migliaia.");
            }
        }
        foreach (var error in Modules.Validate(module,draft))
        {
            if((module.Slug is "movimenti" or "budget" or "risparmi") && error.Key==nameof(EntryDraft.Amount) && ModelState["Draft.Amount"]?.Errors.Count>0)
                continue;
            ModelState.AddModelError("Draft."+error.Key,error.Value);
        }
    }
}
