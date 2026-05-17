using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MusicApp.Web.Pages;

[Authorize(Policy = "IsTeacher")]
public class TeacherProfileModel : PageModel
{
    public void OnGet()
    {
    }
}
