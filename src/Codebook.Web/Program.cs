using System.Globalization;
using Codebook.Application;
using Codebook.Infrastructure;
using Codebook.Web;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("Codebook")
    ?? throw new InvalidOperationException("Imposta ConnectionStrings:Codebook (vedi README).");

builder.Services.AddDbContext<CodebookDbContext>(o => o.UseNpgsql(connection));
builder.Services.AddScoped<IEntryStore, EntryStore>();
builder.Services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = 12;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.AllowedForNewUsers = true;
})
.AddEntityFrameworkStores<CodebookDbContext>()
.AddDefaultTokenProviders();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/account/login";
    o.AccessDeniedPath = "/account/denied";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = true;
});
builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
var app = builder.Build();
var culture = CultureInfo.GetCultureInfo("it-IT");
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/home/error");
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseMiddleware<AccountAccessMiddleware>();
app.UseAuthorization();
app.MapControllers();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CodebookDbContext>();
    if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Database:UseEnsureCreated"))
        await db.Database.EnsureCreatedAsync();
    else
    {
        if (!db.Database.GetMigrations().Any())
            throw new InvalidOperationException("Genera la migrazione iniziale EF Core prima di avviare senza EnsureCreated.");
        // Apply migrations explicitly before app startup in non-quickstart mode.
        if ((await db.Database.GetPendingMigrationsAsync()).Any())
            throw new InvalidOperationException("Applica le migrazioni EF Core prima dell'avvio.");
    }
    await SeedIdentity.RunAsync(scope.ServiceProvider, app.Configuration);
}
await app.RunAsync();
