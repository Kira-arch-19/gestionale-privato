using Codebook.Application;
using Codebook.Domain;

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + description);
    Console.WriteLine("OK: " + description);
}

var finance = Modules.Find(Workspace.Personal,"movimenti")!;
Check(finance is not null, "Finance module exists");
Check(Modules.Find(Workspace.Business,"movimenti") is null, "Finance unavailable in business catalog");
Check(Modules.Find(Workspace.Personal,"clienti") is null, "Customer module unavailable in personal catalog");
Check(Modules.ParseArea("invalid") is null, "Unknown area rejected");
Check(Modules.All.Select(x => (x.Workspace,x.Slug)).Distinct().Count() == Modules.All.Count, "Unique module identifiers");

var invalid = new EntryDraft { Title = " ", Status = "Altro", Amount = -20 };
var errors = Modules.Validate(finance!,invalid);
Check(errors.ContainsKey(nameof(EntryDraft.Title)), "Blank title rejected");
Check(errors.ContainsKey(nameof(EntryDraft.Amount)), "Negative amount rejected");
Check(errors.ContainsKey(nameof(EntryDraft.Status)), "Unexpected movement type rejected");
Check(errors.ContainsKey(nameof(EntryDraft.Date)), "Missing movement date rejected");

var valid = new EntryDraft { Title = " Stipendio ", Status = "Entrata", Date = new DateOnly(2026,1,1), Amount = 1000.25m };
Check(Modules.Validate(finance!,valid).Count == 0, "Valid income accepted");
var owner = Guid.NewGuid();
var entry = new PersonalEntry { OwnerId = owner };
Modules.Apply(finance!, valid, entry);
Check(entry.Title == "Stipendio" && entry.Amount == 1000.25m, "Amount and title stored");
Check(entry.OwnerId == owner, "Owner unchanged by draft mapping");

var calendar = Modules.Find(Workspace.Personal,"agenda")!;
var backwards = new EntryDraft { Title = "Ferie", Status = "Ferie", Date = new DateOnly(2026,2,10), EndDate = new DateOnly(2026,2,9) };
Check(Modules.Validate(calendar,backwards).ContainsKey(nameof(EntryDraft.EndDate)), "Reversed calendar date range rejected");
var idea = Modules.Find(Workspace.Personal,"idee")!;
Modules.Apply(idea,new EntryDraft { Title = "App", Status = "Idea", Amount = 555 },entry);
Check(entry.Amount is null && entry.Date is null, "Unsupported fields cleared");
Console.WriteLine("All application checks passed.");

var customer = new BusinessEntry();
var customers = Modules.Find(Workspace.Business, "clienti")!;
Modules.Apply(customers, new EntryDraft { Title = " Cliente demo ", ContactEmail = " demo@example.org ", VatNumber = "00123" }, customer);
Check(customer.ContactEmail == "demo@example.org" && customer.VatNumber == "00123", "Customer contacts and leading zeros preserved");
var taskRecord = new BusinessEntry();
Modules.Apply(Modules.Find(Workspace.Business, "attivita")!, new EntryDraft { Title = "Task", ContactEmail = "demo@example.org" }, taskRecord);
Check(taskRecord.ContactEmail is null, "Client fields excluded from tasks");

var cutoff = new DateOnly(2026,12,19);
var summary = ClientTotals.Calculate(new BusinessEntry[] {
    new() {Module="progetti",Status="Completato",Amount=800m},
    new() {Module="incassi",Date=cutoff,Amount=150m},
    new() {Module="incassi",Date=cutoff.AddDays(1),Amount=400m},
    new() {Module="canoni",Status="Annuale",Amount=1200m,Date=cutoff},
    new() {Module="canoni",Status="Mensile",Amount=150m,EndDate=cutoff},
    new() {Module="canoni",Status="Trimestrale",Amount=300m},
    new() {Module="canoni",Status="Mensile",Amount=500m,EndDate=cutoff.AddDays(-1)},
    new() {Module="canoni",Status="Mensile",Amount=100m,Date=cutoff.AddDays(1)},
    new() {Module="attivita",Status="Da fare"},
    new() {Module="attivita",Status="Completato"}
},cutoff);
Check(summary.Paid==150m,"Payments exclude projects, plans and future dates");
Check(summary.Monthly==350m && summary.ActivePlans==3,"Recurring monthly equivalent, inclusive dates");
Check(summary.Completed==1 && summary.OpenReminders==1,"Customer history");
Check(ClientTotals.Calculate(Array.Empty<BusinessEntry>(),cutoff)==new ClientTotals(0,0,0,0,0),"Blank customer totals");
var work = new BusinessEntry { Module="progetti", ClientId=Guid.NewGuid(), Amount=800m, Status="Completato" };
var first = new BusinessEntry { Module="incassi",ClientId=work.ClientId,JobId=work.Id,Amount=300m };
var last = new BusinessEntry { Module="incassi",ClientId=work.ClientId,JobId=work.Id,Amount=500m };
var separate = new BusinessEntry { Module="incassi",ClientId=work.ClientId,Amount=50m };
var partialPayment=JobBalance.For(work,new[]{first,separate});
Check(partialPayment.State=="Parziale" && partialPayment.Remaining==500m,"Partial payment excludes unrelated receipts");
Check(JobBalance.CanReceive(800,300,500) && !JobBalance.CanReceive(800,300,501),"Remaining amount enforced");
Check(JobBalance.For(work,new[]{first,last}).State=="Saldato","Final payment");
Check(ClientTotals.Calculate(new[]{work,first,last,separate},cutoff).Paid==850m,"No double counting");
Check(JobBalance.CanReceive(null,0,45) && !JobBalance.CanReceive(null,0,0),"Unknown project amount");
var earlyJob = new BusinessEntry { Module="progetti",ClientId=Guid.NewGuid(),Amount=800m,Status="Da iniziare" };
var customerKey = earlyJob.ClientId!.Value;
var advanceOne = new BusinessEntry { Module="incassi",ClientId=customerKey,JobId=earlyJob.Id,Status="Acconto",Amount=200m };
var advanceTwo = new BusinessEntry { Module="incassi",ClientId=customerKey,JobId=earlyJob.Id,Status="Acconto",Amount=100m };
var advances = new[]{advanceOne,advanceTwo};
Check(JobBalance.CanLink(earlyJob,customerKey,"Acconto"),"Advance before starting work");
Check(!JobBalance.CanLink(earlyJob,Guid.NewGuid(),"Acconto"),"Reject cross-client advance");
Check(!JobBalance.CanLink(earlyJob,customerKey,"Incasso"),"Only deposits while open");
Check(JobBalance.ValidChange(advances,"In corso",800) && !JobBalance.ValidChange(advances,"In corso",299),"Work can progress without losing advances");
Check(JobBalance.For(earlyJob,advances).Remaining==500m,"Multiple advances reduce amount due");
earlyJob.Status="Completato";
Check(JobBalance.CanLink(earlyJob,customerKey,"Incasso"),"Settlement after completion");
var settlement=new BusinessEntry {Module="incassi",ClientId=customerKey,JobId=earlyJob.Id,Status="Incasso",Amount=500m};
var settled=advances.Append(settlement).ToArray();
Check(JobBalance.For(earlyJob,settled).State=="Saldato" && ClientTotals.Calculate(settled,cutoff).Paid==800m,"Settlement counts advances once");
Check(!JobBalance.ValidChange(settled,"In corso",800),"Regular receipts require completed work");
var ledger=ProjectMetrics.Calculate(new[]{
    new ProjectPart{Kind="ore",Quantity=1.5m},new ProjectPart{Kind="ore",Quantity=2.5m},
    new ProjectPart{Kind="costo",Quantity=80m},new ProjectPart{Kind="attivita"}
},300m,800m);
Check(ledger.Hours==4m && ledger.Costs==80m && ledger.Margin==220m && ledger.Hourly==55m && ledger.Expected==720m,"Project cost, paid and hourly margin");
Check(ProjectMetrics.Calculate(Array.Empty<ProjectPart>(),0,null).Hourly==null,"No hours, no hourly estimate");
Check(ProjectMetrics.ParseValue("2,50",out var hoursValue) && hoursValue==2.5m && !ProjectMetrics.ParseValue("-3",out _),"Decimal hours");
Check(ProjectMetrics.Percent(new BusinessEntry{Status="Completato",Progress=12})==100,"Completed progress");
var taskClock=new DateTime(2026,12,19,14,30,0);
Check(ActivityRules.Deadline(cutoff,new TimeOnly(14,29),"In corso",taskClock)=="scadute","Earlier time today is overdue");
Check(ActivityRules.Deadline(cutoff,new TimeOnly(14,30),"Da fare",taskClock)=="oggi","Current minute is due now");
Check(ActivityRules.Deadline(cutoff,null,"Da fare",taskClock)=="oggi","Undated time remains due all day");
Check(ActivityRules.Deadline(null,null,"Da fare",taskClock)=="senza","No deadline");
Check(ActivityRules.Deadline(cutoff.AddDays(-1),null,"Completato",taskClock)=="chiuse","Closed tasks excluded from overdue");
Check(ActivityRules.Deadline(cutoff.AddDays(1),null,"In corso",taskClock)=="future","Future deadline");
Check(ActivityRules.State(true,true)=="Completato" && ActivityRules.State(false,null)=="Da fare","Legacy task states");

Check(ActivityRules.Matches("In corso","oggi","corso") && ActivityRules.Matches("In corso","oggi","aperte"),"Active filters");
Check(!ActivityRules.Matches("Completato","chiuse","aperte") && ActivityRules.Matches("Completato","chiuse","tutte"),"Completed filter");
var leapDay=new DateOnly(2028,2,29);
var feb=CalendarRules.Span(leapDay,"mese");
Check(feb.Start.DayOfWeek==DayOfWeek.Monday && feb.End.DayOfWeek==DayOfWeek.Sunday && feb.End>=leapDay,"Monthly grid covers leap day");
var newYear=CalendarRules.Span(new DateOnly(2027,1,1),"settimana");
Check(newYear.Start==new DateOnly(2026,12,28) && newYear.End==new DateOnly(2027,1,3),"Week crosses years");
Check(CalendarRules.Valid(cutoff,null,null,null),"All day event");
Check(!CalendarRules.Valid(cutoff,null,new TimeOnly(15,0),new TimeOnly(14,0)),"Invalid ending time");
Check(CalendarRules.Valid(cutoff,cutoff.AddDays(1),new TimeOnly(23,0),new TimeOnly(1,0)),"Overnight meeting");
Check(!CalendarRules.Valid(cutoff,cutoff.AddDays(-1),null,null),"Reject reversed dates");
Check(CalendarRules.Includes(cutoff,cutoff.AddDays(-2),cutoff) && !CalendarRules.Includes(cutoff.AddDays(1),cutoff.AddDays(-2),cutoff),"Last vacation day included");

{
    var boardDay=new DateOnly(2027,1,5);
    var decMonth=new DateOnly(2026,12,1);
    var boardPlan=new BusinessEntry{Module="canoni",Date=decMonth,Status="Trimestrale",Amount=120m,EndDate=new DateOnly(2027,4,30)};
    Check(OverviewRules.Due(boardPlan,decMonth) && !OverviewRules.Due(boardPlan,boardDay)
        && OverviewRules.Due(boardPlan,decMonth.AddMonths(3)) && !OverviewRules.Due(boardPlan,decMonth.AddMonths(6)), "Quarterly billing respects start and end");
    var boardCash=new BusinessEntry[]{boardPlan,
        new(){Module="incassi",Date=boardDay,Amount=120m,PlanId=boardPlan.Id,PaidMonth=decMonth},
        new(){Module="incassi",Date=boardDay.AddDays(-1),Amount=40m,Status="Acconto"},
        new(){Module="incassi",Date=boardDay.AddDays(1),Amount=75m},
        new(){Module="incassi",Date=decMonth,Amount=80m}};
    var boardTotals=OverviewRules.Figures(boardDay,boardCash,[new DatedCost(boardDay,10m),new DatedCost(boardDay.AddDays(-2),5m)]);
    Check(boardTotals[0].Margin==110m && boardTotals[1].Margin==145m && boardTotals[2].Received==160m,"Cash date, costs and year boundary");
    Check(OverviewRules.Figures(decMonth.AddDays(30),boardCash,[])[1].Received==80m,"December fee received in January excluded from December cash");
    var febTotals=OverviewRules.Figures(boardDay.AddMonths(1),boardCash,[]);
    Check(febTotals[1].Received==0m && febTotals[2].Received==235m,"Year to date includes prior months");
}

{
    var cashDay=new DateOnly(2026,12,19);
    EntryRow Movement(int days,string kind,decimal value,string? note=null)=>new(Guid.NewGuid(),"Voce",note,kind,cashDay.AddDays(days),null,null,value,null,DateTimeOffset.UnixEpoch);
    EntryRow[] journal=[Movement(-20,"Entrata",100m),Movement(-1,"Entrata",500.50m),Movement(0,"Uscita",75.25m,"Benzina"),Movement(1,"Uscita",99m)];
    var cashBook=PersonalLedger.Build(journal,cashDay,cashDay);
    Check(cashBook.Balance==525.25m && cashBook.Income==500.50m && cashBook.Expenses==75.25m,"Historical balance and monthly totals");
    Check(cashBook.Lines.Count==3 && cashBook.Lines[0].Balance==null && cashBook.Lines[2].Balance==600.50m,"Future and running balances");
    var filteredCash=PersonalLedger.Build(journal,cashDay,cashDay,"benzina");
    Check(filteredCash.Lines.Single().Balance==525.25m && filteredCash.Income==500.50m,"Search notes without changing totals");
    Check(PersonalLedger.Build(journal,cashDay.AddDays(1),cashDay).Balance==426.25m,"Future expense becomes effective");
    Check(PersonalLedger.Build([],cashDay,cashDay).Balance==0m,"Empty personal ledger");
}

{
    var simDay=new DateOnly(2028,1,18);
    var simMonth=new DateOnly(2028,1,1);
    var simIncome=new PersonalEntry{Module="movimenti",Status="Entrata",Date=simMonth,Amount=1920m};
    var simRule=new PersonalEntry{Module="fisse",Date=new DateOnly(2027,12,31),Amount=400m};
    var simPlan=new PersonalEntry{Module="piano",Date=new DateOnly(2000,1,10),Amount=1920m,Progress=250m};
    var sim=new SavingsPlan([simIncome,simRule,simPlan],simDay);
    Check(sim.Balance==1920m && sim.For(simDay).Net==1270m && sim.Forecast(simDay)==1920m,"Budget separate from balance");
    Check(sim.Forecast(new DateOnly(2028,1,31))==1270m && sim.Forecast(new DateOnly(2028,2,29))==2540m,"Cash forecast crosses month end");
    Check(sim.Occurrences(simMonth.AddMonths(1)).Single().Due.Day==29,"Clamp day 31 to leap February");
    var simPaid=new PersonalEntry{Module="movimenti",Status="Uscita",Date=simDay,Amount=410m,FixedId=simRule.Id,FixedMonth=simMonth};
    var simLinked=new SavingsPlan([simIncome,simRule,simPlan,simPaid],simDay);
    Check(simLinked.For(simDay).Pending==0 && simLinked.Forecast(new DateOnly(2028,1,31))==1260m,"Linked expense counted once at actual amount");
    var simFuture=new PersonalEntry{Module="movimenti",Status="Uscita",Date=simMonth.AddMonths(1),Amount=2000m};
    var simLoss=new SavingsPlan([simIncome,simRule,simPlan,simFuture],simDay);
    Check(simLoss.For(simMonth.AddMonths(1)).Net==-480m && simLoss.Forecast(new DateOnly(2028,2,29))==790m,"Future expense exceeds estimate");
    Check(simLoss.Forecast(new DateOnly(2028,2,9))==-730m && simLoss.Forecast(new DateOnly(2028,2,10))==1190m,"Salary date inside selected month");
    simRule.EndDate=new DateOnly(2028,1,31);
    Check(sim.Occurrences(simMonth.AddMonths(1)).Count==0,"End of monthly expense");
    var history=new SavingsPlan([simIncome,simPaid],simMonth.AddMonths(1));
    Check(history.Samples==1 && history.Variable==0 && history.Income==1920m,"Historical average excludes recurring payments");
}

{
    var cut=new DateOnly(2026,12,19);
    var basePeriod=SavingsPlan.Start(cut);
    var envelope=new PersonalEntry{Module="tetto",Date=basePeriod,Amount=1200m};
    var quota=new PersonalEntry{Module="ripartizione",Date=basePeriod,Title="Casa",Amount=600m};
    var payIn=new PersonalEntry{Module="movimenti",Status="Entrata",Date=cut,Amount=1920m};
    var rentOut=new PersonalEntry{Module="movimenti",Status="Uscita",ExpenseCategory="casa",Date=cut,Amount=400m,FixedId=Guid.NewGuid()};
    var miscOut=new PersonalEntry{Module="movimenti",Status="Uscita",Date=cut,Amount=250m};
    var dueLater=new PersonalEntry{Module="movimenti",Status="Uscita",Date=cut.AddDays(1),Amount=3000m};
    var personalPlan=new SavingsPlan([envelope,quota,payIn,rentOut,miscOut,dueLater],cut);
    var decemberView=personalPlan.Budget(cut);
    Check(decemberView.Remaining==550m && decemberView.Unassigned==600m,"Unallocated amount differs from remaining budget");
    Check(decemberView.Saved==1270m && decemberView.Growth(5)==76200m,"Five years of monthly savings");
    Check(decemberView.Categories.Single(x=>x.Name=="Casa").Spent==400m && decemberView.Categories.Sum(x=>x.Spent)==650m,"Expense shares include uncategorized and linked bills exactly once");
    Check(personalPlan.Budget(cut.AddMonths(1)).Assigned==600m && personalPlan.Budget(cut.AddMonths(-1)).Source==null,"Budget carries forward only");
    var deficitView=new SavingsPlan([envelope,quota,payIn,rentOut,miscOut,dueLater],cut.AddDays(1)).Budget(cut);
    Check(deficitView.Remaining==-2450m && deficitView.Growth(1)==-20760m,"Overspending and negative savings");
}

{
    var janGoal=new DateOnly(2026,1,1);
    PersonalEntry GoalRow(int offset,string kind,decimal amount,string? status=null)=>new(){
        Date=janGoal.AddMonths(offset),Module=kind,Amount=amount,Status=status};
    var goalPlan=new SavingsPlan([
        GoalRow(0,"target-base",650m),GoalRow(1,"target-una",400m),GoalRow(4,"target-base",700m),
        GoalRow(0,"movimenti",1920m,"Entrata"),GoalRow(0,"movimenti",1270m,"Uscita"),
        GoalRow(1,"movimenti",399.99m,"Entrata"),GoalRow(2,"movimenti",20m,"Uscita"),
        GoalRow(4,"movimenti",720m,"Entrata"),new PersonalEntry{Module="movimenti",Date=new DateOnly(2026,5,30),Status="Uscita",Amount=50m}
    ],new DateOnly(2026,5,10));
    Check(goalPlan.Result(janGoal).Met,"Exact savings target met");
    var febGoal=goalPlan.Result(janGoal.AddMonths(1));
    Check(febGoal.Counted && !febGoal.Met && febGoal.Delta==-0.01m,"One month exception and one cent shortfall");
    var marchGoal=goalPlan.Result(janGoal.AddMonths(2));
    Check(marchGoal.Target==650m && marchGoal.Percent==0 && marchGoal.Delta==-670m,"Recurring goal restored after exception");
    Check(!goalPlan.Result(janGoal.AddMonths(3)).Counted,"No transactions excluded");
    var openGoal=goalPlan.Result(goalPlan.Today);
    Check(!openGoal.Counted && openGoal.Target==700m && openGoal.Saved==720m,"Open month provisional and future cash excluded");
    Check(goalPlan.Result(janGoal.AddMonths(-1)).Target==null,"No goal before first rule");
}

{
    var memoDay=new DateOnly(2028,2,29);
    var memoClock=new TimeOnly(11,30);
    var noteRow=new EntryRow(Guid.NewGuid(),"Visita",null,"Da fare",memoDay,null,new TimeOnly(11,29),null,null,DateTimeOffset.UtcNow);
    Check(PersonalRules.Late(noteRow,memoDay,memoClock),"Past appointment flagged");
    Check(!PersonalRules.Late(noteRow with {Time=null},memoDay,memoClock),"All day reminder remains open");
    Check(!PersonalRules.Late(noteRow with {Status="Fatto"},memoDay,memoClock),"Completed reminders excluded");
    Check(Modules.Find(Workspace.Personal,"obiettivi")==null,"Standalone goals removed");
    Check(Modules.Find(Workspace.Personal,"idee")!.Statuses!.Contains("Decisione"),"Decision journal available");
    Check(SavingsPlan.Last(new DateOnly(2028,2,1))==memoDay,"Savings due on last day of leap February");
}
