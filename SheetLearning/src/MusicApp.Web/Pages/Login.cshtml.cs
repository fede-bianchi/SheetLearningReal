using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MusicApp.Web.Pages;

public class LoginModel : PageModel
{
    public string GoogleClientId { get; set; } = "";

    public void OnGet()
    {
        var config = HttpContext.RequestServices.GetRequiredService<IConfiguration>();
        GoogleClientId = config["Google:ClientId"] ?? "";
    }
}
