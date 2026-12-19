using Codebook.Application;
using Codebook.Infrastructure;
using Microsoft.AspNetCore.Identity;

namespace Codebook.Web;

public static class SeedIdentity
{
    public static async Task RunAsync(IServiceProvider services, IConfiguration config)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var log = services.GetRequiredService<ILoggerFactory>().CreateLogger("SeedIdentity");
        foreach (var role in new[] { Roles.Owner, Roles.Employee })
        {
            if (!await roles.RoleExistsAsync(role))
                Check(await roles.CreateAsync(new IdentityRole<Guid>(role)));
        }

        var email = config["BootstrapOwner:Email"];
        var password = config["BootstrapOwner:Password"];
        if (string.IsNullOrWhiteSpace(email))
        {
            if (!(await users.GetUsersInRoleAsync(Roles.Owner)).Any())
                log.LogWarning("Nessun titolare esistente. Configura BootstrapOwner:Email e BootstrapOwner:Password.");
            return;
        }
        var existing = await users.FindByEmailAsync(email);
        if (existing is not null)
        {
            if (!await users.IsInRoleAsync(existing, Roles.Owner))
                throw new InvalidOperationException("L'email bootstrap appartiene a un utente non titolare.");
            return;
        }
        if ((await users.GetUsersInRoleAsync(Roles.Owner)).Any())
            throw new InvalidOperationException("Un titolare esiste già. Rimuovi la configurazione bootstrap.");
        if (string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Manca BootstrapOwner:Password.");
        var owner = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
        Check(await users.CreateAsync(owner,password));
        var result = await users.AddToRoleAsync(owner,Roles.Owner);
        if (!result.Succeeded)
        {
            await users.DeleteAsync(owner);
            Check(result);
        }
        log.LogInformation("Account titolare iniziale creato. Rimuovi le credenziali bootstrap.");
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(x => x.Description)));
    }
}
