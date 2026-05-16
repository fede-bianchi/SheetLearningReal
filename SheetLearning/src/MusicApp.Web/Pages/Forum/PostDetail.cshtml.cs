using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MusicApp.Web.Pages.Forum;

[Authorize]
public class PostDetailModel : PageModel
{
    public int PostId { get; set; }

    public void OnGet(int id)
    {
        PostId = id;
    }
}
