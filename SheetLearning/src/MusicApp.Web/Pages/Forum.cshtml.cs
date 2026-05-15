using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MusicApp.Web.Pages;

[Authorize]
public class ForumModel : PageModel
{
    public void OnGet()
    {
    }
}
