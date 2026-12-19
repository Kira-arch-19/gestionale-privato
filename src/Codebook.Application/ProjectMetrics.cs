using Codebook.Domain;
using System.Globalization;
namespace Codebook.Application;

public record ProjectMetrics(decimal Hours, decimal Costs, decimal Margin, decimal? Hourly, decimal? Expected)
{
    public static ProjectMetrics Calculate(IEnumerable<ProjectPart> entries, decimal paid, decimal? agreed)
    {
        var hours=entries.Where(x=>x.Kind=="ore").Sum(x=>x.Quantity??0m);
        var costs=entries.Where(x=>x.Kind=="costo").Sum(x=>x.Quantity??0m);
        return new(hours,costs,paid-costs,hours>0?(paid-costs)/hours:null,agreed-costs);
    }

    public static bool ParseValue(string? text,out decimal amount) =>
        decimal.TryParse(text?.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out amount)
        && amount>=0 && amount<=99999999.99m && decimal.Round(amount,2)==amount;

    public static int Percent(BusinessEntry job) => job.Status switch
    {
        "Completato"=>100, "Da iniziare"=>0, _=>Math.Clamp((int)(job.Progress??0),0,99)
    };
}
