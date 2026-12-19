using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Codebook.Web.Controllers;

public sealed class HomeController : Controller
{
    [Authorize]
    public IActionResult Index() => RedirectToAction("Overview","Workspace",new { areaKey = "azienda" });

    [AllowAnonymous]
    [Route("home/error")]
    public IActionResult Error() => View();
}
