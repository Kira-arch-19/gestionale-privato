using System.Globalization;
using Codebook.Application;
using Codebook.Domain;
using Codebook.Infrastructure;
using Codebook.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Codebook.Web.Controllers;

[Authorize(Roles = Roles.Owner + "," + Roles.Employee)]
[Route("azienda/clienti", Order = -1)]
public sealed partial class CustomersController(CodebookDbContext db) : Controller
{
    private IQueryable<BusinessEntry> Clients => db.BusinessEntries.Where(x=>x.Module=="clienti");
    private bool Admin => User.IsInRole(Roles.Owner);
    private static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow,"Europe/Rome").DateTime);
    private bool Allowed(string kind) => (kind is "progetti" or "attivita") || (Admin && (kind is "incassi" or "canoni"));
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private IActionResult Card(Guid id) => RedirectToAction(nameof(Details),new {id});
    private static string? TypeOf(BusinessEntry c) => c.ClientKind ?? (c.VatNumber!=null || c.Sdi!=null ? "Azienda" : null);

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, string? tipo)
    {
        var clients = await Clients.AsNoTracking().OrderBy(x=>x.Title).ToListAsync();
        if (tipo is "Privato" or "Azienda") clients.RemoveAll(c=>TypeOf(c)!=tipo);
        if (!string.IsNullOrWhiteSpace(q))
            clients.RemoveAll(c=>!new[]{c.Title,c.ContactName,c.ContactPhone,c.ContactEmail,c.Pec,c.Address,c.Sdi,c.VatNumber,c.TaxCode,c.Notes,c.FirstName,c.LastName,c.CompanyName}
                .Any(v=>v?.Contains(q.Trim(),StringComparison.OrdinalIgnoreCase)==true));
        foreach(var c in clients) c.ClientKind=TypeOf(c);
        var ids = clients.Select(c=>c.Id).ToArray();
        var linked = db.BusinessEntries.AsNoTracking().Where(x=>x.ClientId.HasValue && ids.Contains(x.ClientId.Value));
        if(!Admin) linked=linked.Where(x=>x.Module=="progetti" || x.Module=="attivita");
        var groups=(await linked.ToListAsync()).ToLookup(x=>x.ClientId);
        var today=Today;
        ViewData["Q"]=q;
        ViewData["Tipo"]=tipo;
        return View(clients.Select(c=>new ClientCard(c,ClientTotals.Calculate(groups[c.Id],today))).ToList());
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id)
    {
        var client=await Clients.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id);
        if(client==null) return NotFound();
        client.ClientKind=TypeOf(client);
        var query=db.BusinessEntries.AsNoTracking().Where(x=>x.ClientId==id);
        if (!Admin) query=query.Where(x=>x.Module=="progetti" || x.Module=="attivita");
        var items=await query.OrderByDescending(x=>x.Date).ThenByDescending(x=>x.UpdatedAt).ToListAsync();
        var available=await db.BusinessEntries.AsNoTracking().Where(x=>x.ClientId==null && (x.Module=="progetti" || x.Module=="attivita")).OrderBy(x=>x.Title).ToListAsync();
        var today=Today;
        return View(new CustomerPage(client,items,available,ClientTotals.Calculate(items,today),today));
    }

    [HttpGet("nuovo"),HttpGet("{id:guid}/modifica")]
    public async Task<IActionResult> Edit([FromRoute] Guid? id)
    {
        if(id==null) return View(new CustomerInput {Status="Attivo"});
        var c=await Clients.SingleOrDefaultAsync(x=>x.Id==id);
        if(c==null) return NotFound();
        var kind=TypeOf(c);
        ViewData["OriginalTitle"]=c.Title;
        return View(new CustomerInput {Kind=kind,FirstName=c.FirstName,LastName=c.LastName,
            CompanyName=c.CompanyName ?? (c.ClientKind==null && kind=="Azienda" ? c.Title : null),
            Phone=c.ContactPhone,Address=c.Address,VatNumber=c.VatNumber,Email=c.ContactEmail,
            Pec=c.Pec,Sdi=c.Sdi,Notes=c.Notes,Status=c.Status});
    }

    [HttpPost("nuovo"),HttpPost("{id:guid}/modifica")]
    public async Task<IActionResult> Edit([FromRoute] Guid? id,CustomerInput input)
    {
        if(input.Kind is not (null or "Azienda" or "Privato") || input.Status is not (null or "Attivo" or "Potenziale" or "Archiviato")) return BadRequest();
        if(!ModelState.IsValid) return View(input);
        var c=id==null ? new BusinessEntry {Module="clienti",CreatedAt=DateTimeOffset.UtcNow} : await Clients.SingleOrDefaultAsync(x=>x.Id==id);
        if(c==null) return NotFound();
        var legacy=c.FirstName==null && c.LastName==null && c.CompanyName==null ? c.Title : null;
        c.ClientKind=input.Kind;
        if(input.Kind!="Azienda")
        {
            c.FirstName=Clean(input.FirstName); c.LastName=Clean(input.LastName);
            c.Address=Clean(input.Address);
        }
        if(input.Kind!="Privato")
        {
        c.CompanyName=Clean(input.CompanyName);
        
        c.VatNumber=Clean(input.VatNumber); c.ContactEmail=Clean(input.Email);
        c.Pec=Clean(input.Pec); c.Sdi=Clean(input.Sdi);
        }
        c.ContactPhone=Clean(input.Phone); c.Notes=Clean(input.Notes);
        c.Status=input.Status ?? "Attivo";
        var person=Clean($"{c.FirstName} {c.LastName}");
        var name=c.ClientKind=="Privato" ? person : c.ClientKind=="Azienda" ? c.CompanyName : person ?? c.CompanyName;
        c.Title=name ?? Clean(legacy) ?? ("Cliente "+c.Id.ToString("N")[..8]);
        c.UpdatedAt=DateTimeOffset.UtcNow;
        if(id==null) db.BusinessEntries.Add(c);
        await db.SaveChangesAsync();
        return Card(c.Id);
    }

    [HttpGet("{id:guid}/elimina")]
    public async Task<IActionResult> ConfirmDelete(Guid id)
    {
        var c=await Clients.SingleOrDefaultAsync(x=>x.Id==id);
        if(c==null) return NotFound();
        return View("Delete",c);
    }
    [HttpPost("{id:guid}/elimina")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var c=await Clients.SingleOrDefaultAsync(x=>x.Id==id);
        if(c==null) return NotFound();
        if(await db.BusinessEntries.AnyAsync(x=>x.ClientId==id))
        {
            TempData["Notice"]="Ci sono elementi collegati. Puoi archiviare il cliente da Modifica.";
            return Card(id);
        }
        db.Remove(c);
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:guid}/collega")]
    public async Task<IActionResult> Link(Guid id,Guid itemId)
    {
        if(!await Clients.AnyAsync(c=>c.Id==id)) return NotFound();
        var count=await db.BusinessEntries.Where(x=>x.Id==itemId && x.ClientId==null && (x.Module=="progetti" || x.Module=="attivita"))
            .ExecuteUpdateAsync(setters=>setters.SetProperty(x=>x.ClientId,(Guid?)id));
        if(count==0) TempData["Notice"]="Elemento già collegato o non disponibile.";
        return Card(id);
    }

    [HttpPost("{id:guid}/rimuovi/{itemId:guid}")]
    public async Task<IActionResult> Remove(Guid id,Guid itemId)
    {
        await using var tx=await db.Database.BeginTransactionAsync();
        await LockJob(itemId);
        var item=await db.BusinessEntries.SingleOrDefaultAsync(x=>x.ClientId==id && x.Id==itemId);
        if(item==null || !Allowed(item.Module)) return NotFound();
        if(item.Module=="canoni" && await db.BusinessEntries.AnyAsync(e=>e.PlanId==item.Id))
        {
            TempData["Notice"]="Il canone ha pagamenti registrati. Imposta la data di fine per chiuderlo.";
            return Card(id);
        }
        if(item.Module=="progetti" && await db.BusinessEntries.AnyAsync(e=>e.JobId==item.Id))
        {
            TempData["Notice"]="Il lavoro ha incassi collegati. Non puoi scollegarlo.";
            return Card(id);
        }
        if(item.Module is "progetti" or "attivita") item.ClientId=null;
        else db.Remove(item);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Card(id);
    }

    [HttpPost("{id:guid}/completa/{itemId:guid}")]
    public async Task<IActionResult> Complete(Guid id, Guid itemId)
    {
        var item=await db.BusinessEntries.SingleOrDefaultAsync(x=>x.ClientId==id && x.Id==itemId && (x.Module=="progetti" || x.Module=="attivita"));
        if(item==null) return NotFound();
        var offer=Admin && item.Module=="progetti" && item.Status!="Completato";
        if(item.Module=="progetti") item.Progress=100;
        item.Status="Completato"; item.UpdatedAt=DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        if(offer) return RedirectToAction(nameof(Collect),new { jobId=item.Id });
        return Card(id);
    }

    [HttpGet("{id:guid}/voci/{kind}/{itemId:guid?}")]
    public async Task<IActionResult> Item([FromRoute] Guid id,[FromRoute] string kind,[FromRoute] Guid? itemId, [FromQuery] bool acconto=false, [FromQuery] Guid? lavoro=null)
    {
        if(!Allowed(kind) || !await Clients.AnyAsync(c=>c.Id==id)) return NotFound();
        if(kind=="progetti") return itemId.HasValue ? RedirectToAction("Edit","Projects",new {id=itemId}) : RedirectToAction("New","Projects",new {clientId=id});
        if(kind=="incassi") await PaymentOptions(id,itemId);
        if(itemId==null && kind=="incassi" && acconto)
        {
            if(lavoro.HasValue && !await db.BusinessEntries.AnyAsync(e=>e.Id==lavoro && e.Module=="progetti" && e.ClientId==id))
                return NotFound();
            return View(new ClientItemInput{Status="Acconto",JobId=lavoro,PaymentKey=Guid.NewGuid(),Date=Today});
        }
        if(itemId==null) return View(new ClientItemInput{PaymentKey=kind=="incassi"?Guid.NewGuid():null,Date=kind=="incassi" ? Today : null});
        var x=await db.BusinessEntries.SingleOrDefaultAsync(t=>t.ClientId==id && t.Id==itemId && t.Module==kind);
        if(x==null) return NotFound();
        if(x.PlanId!=null) return RedirectToAction("Index","Recurring",new{month=x.PaidMonth?.ToString("yyyy-MM"),client=id});
        return View(new ClientItemInput{JobId=x.JobId,Title=x.Title,Notes=x.Notes,Status=x.Status,Date=x.Date,Time=x.Time,EndDate=x.EndDate,Amount=x.Amount?.ToString("0.00")});
    }

    [HttpPost("{id:guid}/voci/{kind}/{itemId:guid?}")]
    public async Task<IActionResult> Item([FromRoute] Guid id,[FromRoute] string kind,[FromRoute] Guid? itemId,ClientItemInput input)
    {
        if(!Allowed(kind) || !await Clients.AnyAsync(c=>c.Id==id)) return NotFound();
        if(kind=="incassi") await PaymentOptions(id,itemId);
        if(kind=="progetti") return BadRequest("Usa la scheda Progetti.");
        var statuses=kind switch {
            "incassi"=>new[]{"Incasso","Acconto"},
            "canoni"=>new[]{"Mensile","Trimestrale","Semestrale","Annuale"},
            "progetti"=>new[]{"Completato","In corso","Da iniziare","In attesa"},
            "attivita"=>new[]{"Da fare","In corso","Completato"},
            _=>Array.Empty<string>()};
        if(input.Status!=null && !statuses.Contains(input.Status)) return BadRequest();
        decimal? amount=null;
        if(kind!="attivita" && !string.IsNullOrWhiteSpace(input.Amount))
        {
            if(!decimal.TryParse(input.Amount.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var parsed)
                || parsed>99999999.99m || decimal.Round(parsed,2)!=parsed)
                ModelState.AddModelError("Amount","Usa un importo positivo, senza separatori delle migliaia e con massimo due decimali.");
            else amount=parsed;
        }
        if(kind=="incassi" && input.Status=="Acconto")
        {
            if(input.JobId==null) ModelState.AddModelError("JobId","Seleziona il lavoro a cui si riferisce l’acconto.");
            if(amount is null or <=0) ModelState.AddModelError("Amount","Inserisci l’importo ricevuto.");
        }
        if(kind=="canoni" && input.EndDate<input.Date) ModelState.AddModelError("EndDate","La fine precede l'inizio.");
        if(kind=="incassi" && input.Date>Today) ModelState.AddModelError("Date","Inserisci solo incassi già ricevuti.");
        if(!ModelState.IsValid) return View(input);
        await using var tx=await db.Database.BeginTransactionAsync();
        if(kind=="incassi" && itemId==null && input.PaymentKey is Guid previous && await db.BusinessEntries.AnyAsync(e=>e.Id==previous))
            return Card(id);
        if(kind=="incassi" && input.JobId is Guid jobId)
        {
            var job=await LockJob(jobId);
            if(job==null || !JobBalance.CanLink(job,id,input.Status))
            {
                ModelState.AddModelError("JobId","Scegli un lavoro del cliente. Per un lavoro non completato seleziona Acconto.");
                return View(input);
            }
            if(itemId==null && input.PaymentKey is Guid key && await db.BusinessEntries.AnyAsync(e=>e.Id==key))
                return Card(id);
            var paid=await db.BusinessEntries.Where(e=>e.JobId==jobId && e.Module=="incassi" && (!itemId.HasValue || e.Id!=itemId))
                .SumAsync(e=>e.Amount) ?? 0m;
            if(!JobBalance.CanReceive(job.Amount,paid,amount))
            {
                ModelState.AddModelError("Amount","Inserisci un importo maggiore di zero che non superi il residuo del lavoro.");
                return View(input);
            }
        }
        var item=itemId==null ? new BusinessEntry {Module=kind,ClientId=id,CreatedAt=DateTimeOffset.UtcNow}
            : await db.BusinessEntries.SingleOrDefaultAsync(t=>t.ClientId==id && t.Id==itemId && t.Module==kind);
        if(item==null || item.PlanId!=null) return NotFound();
        if(kind=="incassi")
        {
            item.JobId=input.JobId;
            if(itemId==null && input.PaymentKey is Guid paymentKey && paymentKey!=Guid.Empty)
                item.Id=paymentKey;
        }
        item.Title=Clean(input.Title) ?? (kind switch {"progetti"=>"Lavoro","attivita"=>"Promemoria","canoni"=>"Canone",_=>input.Status=="Acconto" ? "Acconto" : "Incasso"});
        item.Notes=Clean(input.Notes); item.Status=input.Status ?? statuses.FirstOrDefault();
        item.Amount=amount; item.Date=input.Date ?? (kind=="incassi"?Today:null);
        item.Time=kind=="attivita"?input.Time:null; item.EndDate=kind=="canoni"?input.EndDate:null;
        item.UpdatedAt=DateTimeOffset.UtcNow;
        if(itemId==null) db.BusinessEntries.Add(item);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        if(kind=="incassi") TempData["Notice"]="Incasso salvato.";
        return Card(id);
    }

    private async Task PaymentOptions(Guid clientId,Guid? exclude=null)
    {
        var jobs=await db.BusinessEntries.AsNoTracking().Where(x=>x.Module=="progetti" &&
            x.ClientId==clientId).OrderBy(x=>x.Title).ToListAsync();
        var receipts=await db.BusinessEntries.AsNoTracking().Where(x=>x.Module=="incassi" &&
            x.ClientId==clientId && x.JobId!=null && (!exclude.HasValue || x.Id!=exclude)).ToListAsync();
        var byJob=receipts.ToLookup(x=>x.JobId);
        ViewData["Jobs"]=jobs;
        ViewData["JobAmounts"]=jobs.ToDictionary(x=>x.Id,x=>JobBalance.For(x,byJob[x.Id]));
    }

    private async Task<BusinessEntry?> LockJob(Guid id)
    {
        var locked=await db.BusinessEntries.FromSqlInterpolated(
            $"""SELECT * FROM "BusinessEntries" WHERE "Id"={id} AND "Module"='progetti' FOR UPDATE""").ToListAsync();
        return locked.SingleOrDefault();
    }

    [Authorize(Roles=Roles.Owner)]
    [HttpGet("lavoro/{jobId:guid}/incasso")]
    public async Task<IActionResult> Collect([FromRoute] Guid jobId)
    {
        var job=await db.BusinessEntries.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==jobId && x.Module=="progetti" && x.Status=="Completato");
        if(job==null) return NotFound();
        if(job.ClientId is not Guid clientId)
        {
            TempData["Notice"]="Apri il cliente e usa Collega esistente nella sezione Lavori per associare il progetto prima di registrare il pagamento.";
            return RedirectToAction(nameof(Index));
        }
        var rows=await db.BusinessEntries.AsNoTracking().Where(x=>x.JobId==jobId).ToListAsync();
        var balance=JobBalance.For(job,rows);
        if(balance.Remaining<=0)
        {
            TempData["Notice"]="Nessun residuo da incassare per questo lavoro.";
            return Card(clientId);
        }
        await PaymentOptions(clientId);
        ViewData["Balance"]=balance;
        ViewData["PaymentClient"]=clientId;
        return View("Item", new ClientItemInput {JobId=jobId,PaymentKey=Guid.NewGuid(),Title=job.Title,Date=Today,Amount=balance.Remaining?.ToString("0.00")});
    }
}
