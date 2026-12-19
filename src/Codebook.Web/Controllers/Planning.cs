using Codebook.Application;
using Codebook.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
namespace Codebook.Web.Controllers;

public sealed partial class WorkspaceController
{
    private IQueryable<PersonalEntry> Mine()=>db.PersonalEntries.Where(e=>e.OwnerId==UserId);
    private async Task<SavingsPlan> LoadPlan(CancellationToken ct)=>new(await Mine().AsNoTracking()
        .Where(e=>e.Module=="target-base" || e.Module=="target-una" || e.Module=="movimenti" || e.Module=="budget" || e.Module=="risparmi" || e.Module=="tetto" || e.Module=="ripartizione" || e.Module=="piano" || e.Module=="fisse").ToListAsync(ct),TodayInItaly());
    [Authorize(Roles=Roles.Owner),HttpPost("risparmi/mensile")]
    public async Task<IActionResult> SaveMonthlyGoal([FromRoute]string areaKey,string? month,string? amount,string? mode,int years,CancellationToken ct)
    {
        if(areaKey!="personale") return Forbid();
        IActionResult Back(string notice)
        {
            TempData["Notice"]=notice;
            return RedirectToAction(nameof(List),new{areaKey,module="risparmi",month,years});
        }
        if(ReadMonth(month) is not DateOnly m || m>SavingsPlan.Start(TodayInItaly()) || mode is not ("series" or "single" or "reset" or "stop"))
            return Back("Scegli un mese fino a quello in corso.");
        decimal value=0;
        if((mode=="series" || mode=="single") && (!ProjectMetrics.ParseValue(amount,out value) || value<=0))
            return Back("Inserisci un obiettivo positivo, ad esempio 650,00.");
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        var owner=UserId;
        await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT "Id" FROM "AspNetUsers" WHERE "Id"={owner} FOR UPDATE""",ct);
        var rules=await Mine().Where(e=>e.Date==m && (e.Module=="target-una" || e.Module=="target-base")).ToListAsync(ct);
        if(mode=="reset")
            db.PersonalEntries.RemoveRange(rules.Where(e=>e.Module=="target-una"));
        else
        {
            var key=mode=="single"?"target-una":"target-base";
            if(key=="target-base") db.PersonalEntries.RemoveRange(rules.Where(e=>e.Module=="target-una"));
            var item=rules.FirstOrDefault(e=>e.Module==key)??NewPrivate(key,"Obiettivo mensile");
            item.Date=m;item.Amount=value;item.UpdatedAt=DateTimeOffset.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Back(mode switch {"reset"=>"Eccezione rimossa.","stop"=>"Obiettivo sospeso dal mese scelto.","single"=>"Obiettivo impostato per il solo mese scelto.",_=>"Obiettivo mensile salvato."});
    }

    private static DateOnly? ReadMonth(string? month)=>DateOnly.TryParseExact(month+"-01","yyyy-MM-dd",
        CultureInfo.InvariantCulture,DateTimeStyles.None,out var m) && m.Year is >=1900 and <=2200?m:null;
    private IActionResult BudgetNotice(string text,string? month=null)
    {
        TempData["Notice"]=text;
        return RedirectToAction(nameof(List),new{areaKey="personale",module="budget",month});
    }
    private PersonalEntry NewPrivate(string module,string title)
    {
        var item=new PersonalEntry{OwnerId=UserId,Module=module,Title=title,CreatedAt=DateTimeOffset.UtcNow,UpdatedAt=DateTimeOffset.UtcNow};
        db.PersonalEntries.Add(item);
        return item;
    }

    [Authorize(Roles=Roles.Owner),HttpPost("budget/categorie")]
    public async Task<IActionResult> SaveBudget([FromRoute]string areaKey,string month,string? total,CancellationToken ct)
    {
        if(areaKey!="personale") return Forbid();
        if(ReadMonth(month) is not DateOnly m) return BudgetNotice("Mese non valido.");
        var names=Request.Form["category"];
        var amounts=Request.Form["allocation"];
        async Task<IActionResult> Invalid(string message)
        {
            ViewData["Month"]=m;
            ViewData["BudgetError"]=message;
            ViewData["DraftTotal"]=total??"";
            ViewData["DraftRows"]=names.Select((n,i)=>(n??"",amounts.ElementAtOrDefault(i)??"")).ToList();
            return View("Budget",await LoadPlan(ct));
        }
        if(!ProjectMetrics.ParseValue(total,out var limit) || names.Count!=amounts.Count)
            return await Invalid("Inserisci un limite mensile valido, ad esempio 1250,50.");
        var categories=new Dictionary<string,decimal>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<names.Count;i++)
        {
            var name=names[i]?.Trim()??"";
            if(name.Length==0 && string.IsNullOrWhiteSpace(amounts[i])) continue;
            if(name.Length is 0 or >150 || !ProjectMetrics.ParseValue(amounts[i],out var value) || value<=0)
                return await Invalid("Indica nome e importo positivo per ciascuna categoria oppure rimuovi la riga.");
            if(!categories.TryAdd(name,value)) return await Invalid("Usa una sola riga per ciascuna categoria.");
        }
        var excess=categories.Values.Sum()-limit;
        if(excess>0) return await Invalid($"Hai assegnato {excess:C} oltre il limite. Riduci le quote o aumenta il budget.");
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        var owner=UserId;
        await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT "Id" FROM "AspNetUsers" WHERE "Id"={owner} FOR UPDATE""",ct);
        var existing=await Mine().Where(e=>e.Date==m && (e.Module=="tetto" || e.Module=="ripartizione")).ToListAsync(ct);
        var header=existing.SingleOrDefault(x=>x.Module=="tetto")??NewPrivate("tetto","Budget mensile");
        header.Date=m;header.Amount=limit;header.UpdatedAt=DateTimeOffset.UtcNow;
        db.PersonalEntries.RemoveRange(existing.Where(x=>x.Module=="ripartizione"));
        foreach(var pair in categories)
        {
            var row=NewPrivate("ripartizione",pair.Key);
            row.Date=m;row.Amount=pair.Value;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return BudgetNotice("Budget salvato. I movimenti di Finanze rimangono invariati.",month);
    }

    [Authorize(Roles=Roles.Owner),HttpPost("budget/ricorrente")]
    public async Task<IActionResult> SaveBill([FromRoute]string areaKey,Guid? bill,string? title,string? amount,DateOnly? first,DateOnly? last)
    {
        if(areaKey!="personale") return Forbid();
        if(!ModelState.IsValid || string.IsNullOrWhiteSpace(title) || title.Length>150 || first==null || last<first ||
            !ProjectMetrics.ParseValue(amount,out var value) || value<=0)
            return BudgetNotice("Controlla nome, importo positivo e date della spesa.");
        var item=bill==null?NewPrivate("fisse",title):await Mine().SingleOrDefaultAsync(e=>e.Module=="fisse" && e.Id==bill);
        if(item==null) return NotFound();
        item.Title=title.Trim();item.Amount=value;item.Date=first;item.EndDate=last;item.UpdatedAt=DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return BudgetNotice("Spesa mensile salvata. Gli importi già registrati restano invariati.");
    }

    [Authorize(Roles=Roles.Owner),HttpPost("budget/registrazione")]
    public async Task<IActionResult> BillPayment([FromRoute]string areaKey,Guid bill,string month,Guid? existing,DateOnly? paid,string? amount,string operation)
    {
        if(areaKey!="personale") return Forbid();
        if(!ModelState.IsValid || ReadMonth(month) is not DateOnly m) return BudgetNotice("Verifica il mese e la data.");
        var owner=UserId;
        await using var tx=await db.Database.BeginTransactionAsync();
        var rule=(await db.PersonalEntries.FromSqlInterpolated($"""SELECT * FROM "PersonalEntries" WHERE "Id"={bill} AND "OwnerId"={owner} AND "Module"='fisse' FOR UPDATE""").ToListAsync()).SingleOrDefault();
        if(rule==null) return NotFound();
        var linked=await Mine().SingleOrDefaultAsync(x=>x.FixedId==bill && x.FixedMonth==m);
        if(operation=="unlink" && linked!=null && linked.Id==existing)
        {
            linked.FixedId=null;linked.FixedMonth=null;
        }
        else
        {
            if(linked!=null) return BudgetNotice("Spesa già collegata per questo mese.",month);
            var due=m.AddDays(Math.Min(rule.Date!.Value.Day,SavingsPlan.Last(m).Day)-1);
            if(rule.Date>due || rule.EndDate<due) return BudgetNotice("Spesa fuori dal periodo selezionato.",month);
            PersonalEntry entry;
            if(operation=="link" && existing is Guid id)
            {
                var old=(await db.PersonalEntries.FromSqlInterpolated($"""SELECT * FROM "PersonalEntries" WHERE "Id"={id} AND "OwnerId"={owner} AND "Module"='movimenti' FOR UPDATE""").ToListAsync()).SingleOrDefault();
                if(old==null || old.Status!="Uscita" || old.FixedId!=null || old.Date==null || SavingsPlan.Start(old.Date.Value)!=m)
                    return BudgetNotice("Uscita non disponibile.",month);
                entry=old;
            }
            else if(operation=="pay" && paid.HasValue && paid<=TodayInItaly() && SavingsPlan.Start(paid.Value)==m && ProjectMetrics.ParseValue(amount,out var value) && value>0)
            {
                entry=NewPrivate("movimenti",rule.Title);
                entry.Status="Uscita";entry.Amount=value;entry.Date=paid;
            }
            else return BudgetNotice("Scegli un’uscita oppure indica importo e data del mese, non futura.",month);
            entry.FixedId=bill;entry.FixedMonth=m;
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return BudgetNotice(operation=="unlink"?"Collegamento rimosso. Il movimento resta in Finanze.":"Uscita collegata a Finanze.",month);
    }
}
