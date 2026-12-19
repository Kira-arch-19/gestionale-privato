using Codebook.Application;
using Codebook.Domain;
using Codebook.Infrastructure;
using Codebook.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace Codebook.Web.Controllers;

[Authorize(Roles=Roles.Owner)]
[Route("azienda/canoni",Order=-5)]
public sealed class RecurringController(CodebookDbContext db):Controller
{
    private static DateOnly Today=>DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow,"Europe/Rome").DateTime);
    private static DateOnly? Period(string? month)=>DateOnly.TryParseExact(month+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,
        DateTimeStyles.None,out var date) && date.Year is >=1900 and <=2199?date:null;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? month,Guid? client)
    {
        var period=Period(month)??OverviewRules.Month(Today);
        var clients=await db.BusinessEntries.AsNoTracking().Where(x=>x.Module=="clienti").OrderBy(x=>x.Title)
            .Select(x=>new ActivityChoice(x.Id,x.Title,null)).ToListAsync();
        var names=clients.ToDictionary(x=>x.Id,x=>x.Title);
        var items=await db.BusinessEntries.AsNoTracking().Where(x=>x.ClientId.HasValue && (!client.HasValue || x.ClientId==client)
            && (x.Module=="canoni" || (x.Module=="incassi" && (x.PaidMonth==period || (x.PlanId==null && x.JobId==null && x.Amount>0)))))
            .OrderByDescending(x=>x.Date).ToListAsync();
        var paid=items.Where(x=>x.PlanId.HasValue).ToDictionary(x=>x.PlanId!.Value);
        var free=items.Where(x=>x.Module=="incassi" && x.PlanId==null && x.Date<=Today && x.Status!="Acconto").ToLookup(x=>x.ClientId);
        var rows=items.Where(x=>x.Module=="canoni").Select(x=>new PlanLine(x,names.GetValueOrDefault(x.ClientId!.Value)??"Cliente",
            paid.GetValueOrDefault(x.Id),OverviewRules.Due(x,period),free[x.ClientId].ToList()))
            .OrderBy(x=>x.Receipt!=null?1:x.Due?0:2).ThenBy(x=>x.Client).ThenBy(x=>x.Plan.Title).ToList();
        return View(new PlanPage(period,Today,client,clients,rows));
    }

    [HttpPost("{planId:guid}/pagamento")]
    public async Task<IActionResult> Pay([FromRoute] Guid planId,string month,Guid? client,Guid? receiptId,Guid? existing,DateOnly? received,string? amount,string? operation)
    {
        IActionResult Back(string notice)
        {
            TempData["Notice"]=notice;
            return RedirectToAction(nameof(Index),"Recurring",new{month,client},"plan-"+planId);
        }
        var parsed=Period(month);
        if(!parsed.HasValue || !ModelState.IsValid) return Back("Verifica il mese e la data di incasso.");
        var period=parsed.Value;
        await using var tx=await db.Database.BeginTransactionAsync();
        var plan=(await db.BusinessEntries.FromSqlInterpolated(
            $"""SELECT * FROM "BusinessEntries" WHERE "Id"={planId} AND "Module"='canoni' FOR UPDATE""").ToListAsync()).SingleOrDefault();
        if(plan?.ClientId==null || (client!=null && client!=plan.ClientId)) return NotFound();
        var receipt=await db.BusinessEntries.SingleOrDefaultAsync(x=>x.Module=="incassi" && x.PlanId==planId && x.PaidMonth==period);
        if(receipt?.Id!=receiptId) return Back("La registrazione è cambiata. Verifica il pagamento già presente.");
        if(operation=="unlink" && receipt!=null)
        {
            receipt.PlanId=null;receipt.PaidMonth=null;receipt.Status="Incasso";receipt.UpdatedAt=DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();await tx.CommitAsync();
            return Back("Mese scollegato. L’incasso resta nello storico cliente.");
        }
        if(receipt==null && !OverviewRules.Due(plan,period))
            return Back("Il mese non corrisponde alla periodicità. Per un canone non mensile indica la data iniziale.");
        if(operation=="link" && receipt==null && existing is Guid oldId)
        {
            var old=(await db.BusinessEntries.FromSqlInterpolated(
                $"""SELECT * FROM "BusinessEntries" WHERE "Id"={oldId} AND "Module"='incassi' FOR UPDATE""").ToListAsync()).SingleOrDefault();
            if(old==null || old.ClientId!=plan.ClientId || old.PlanId!=null || old.JobId!=null || old.Status=="Acconto" ||
               old.Amount is null or <=0 || old.Date==null || old.Date>Today)
                return Back("Questo incasso non è più disponibile.");
            receipt=old;
        }
        else if(operation=="save")
        {
            if(received==null || received>Today || !ProjectMetrics.ParseValue(amount,out var value) || value<=0)
                return Back("Inserisci una data non futura e un importo positivo con massimo due decimali.");
            if(receipt==null)
            {
                receipt=new BusinessEntry{Module="incassi",ClientId=plan.ClientId,CreatedAt=DateTimeOffset.UtcNow,Title=plan.Title};
                db.BusinessEntries.Add(receipt);
            }
            receipt.Date=received;receipt.Amount=value;
        }
        else return Back("Seleziona un incasso da collegare.");
        receipt.PlanId=planId;receipt.PaidMonth=period;receipt.Status="Canone";receipt.UpdatedAt=DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Back($"Pagamento di {period:MMMM yyyy} registrato il {receipt.Date:dd/MM/yyyy}.");
    }
}
