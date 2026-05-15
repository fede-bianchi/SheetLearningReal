using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MusicApp.Web.Pages;

[Authorize]
public class ExerciseNoteReadingImmersiveModel : PageModel
{
    public void OnGet()
    {
    }
}
