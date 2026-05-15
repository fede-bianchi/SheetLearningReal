using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MusicApp.Web.Pages;

[Authorize]
public class DashboardModel : PageModel
{
    public string Role { get; set; } = "";
    public string Nickname { get; set; } = "";

    public void OnGet()
    {
        Role = User.FindFirst("role")?.Value ?? "Utente";
        Nickname = User.FindFirst("nickname")?.Value ?? "";
    }
}
