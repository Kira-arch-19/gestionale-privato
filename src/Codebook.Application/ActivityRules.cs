namespace Codebook.Application;

public static class ActivityRules
{
    public static string State(bool done,bool? started) => done ? "Completato" : started==true ? "In corso" : "Da fare";
    public static string Deadline(DateOnly? due,TimeOnly? at,string state,DateTime local)
    {
        if(state=="Completato") return "chiuse";
        if(due is null) return "senza";
        var today=DateOnly.FromDateTime(local);
        if(due<today || (due==today && at.HasValue && at.Value<new TimeOnly(local.Hour,local.Minute))) return "scadute";
        return due==today?"oggi":"future";
    }
    public static bool Matches(string state,string bucket,string? tab)=>tab switch
    {
        "tutte"=>true,"aperte"=>state!="Completato","fare"=>state=="Da fare","corso"=>state=="In corso",_=>bucket==tab
    };
    public static int PriorityRank(string level) => level switch {"Urgente"=>0,"Alta"=>1,"Normale"=>2,_=>3};
}
