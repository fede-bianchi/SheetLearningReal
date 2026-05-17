using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MusicApp.Web.Pages;

[Authorize]
public class TeachersModel : PageModel
{
    public string Role { get; set; } = "";

    public void OnGet()
    {
        Role = User.FindFirst("role")?.Value ?? "";
    }
}
