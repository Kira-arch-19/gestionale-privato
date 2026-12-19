using System.ComponentModel.DataAnnotations;
using Codebook.Application;
using Codebook.Domain;
namespace Codebook.Web.Models;

public sealed class CustomerInput
{
    public string? Kind {get;set;}
    [StringLength(70)] public string? FirstName {get;set;}
    [StringLength(79)] public string? LastName {get;set;}
    [StringLength(150)] public string? CompanyName {get;set;}
    [StringLength(40)] public string? Phone {get;set;}
    [StringLength(250)] public string? Address {get;set;}
    [StringLength(30)] public string? VatNumber {get;set;}
    [StringLength(254),EmailAddress] public string? Email {get;set;}
    [StringLength(254),EmailAddress] public string? Pec {get;set;}
    [StringLength(16)] public string? Sdi {get;set;}
    [StringLength(2000)] public string? Notes {get;set;}
    public string? Status {get;set;}
}
public sealed class ClientItemInput
{
    public Guid? JobId {get;set;}
    public Guid? PaymentKey {get;set;}
    [StringLength(150)] public string? Title {get;set;}
    [StringLength(2000)] public string? Notes {get;set;}
    public string? Status {get;set;}
    public DateOnly? Date {get;set;}
    public DateOnly? EndDate {get;set;}
    public TimeOnly? Time {get;set;}
    [StringLength(20)] public string? Amount {get;set;}
}
public record ClientCard(BusinessEntry Client, ClientTotals Totals);
public record CustomerPage(BusinessEntry Client, List<BusinessEntry> Items, List<BusinessEntry> Available, ClientTotals Totals, DateOnly Today);
