using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MusicApp.Web.Pages;

[Authorize]
public class ExerciseNoteReadingModel : PageModel
{
    public int StartLevel { get; set; } = 1;

    public void OnGet([FromQuery] int? level)
    {
        StartLevel = level ?? 1;
    }
}
