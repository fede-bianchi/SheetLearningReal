using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MusicApp.Web.Pages.Exercises;

[Authorize]
public class IndexModel : PageModel
{
    public void OnGet()
    {
    }
}
