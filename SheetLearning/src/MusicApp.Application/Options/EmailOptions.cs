namespace MusicApp.Application.Options;

public class EmailOptions
{
    public const string SectionName = "Email";
    public string SmtpHost     { get; set; } = "localhost";
    public int    SmtpPort     { get; set; } = 587;
    public string SmtpUsername { get; set; } = string.Empty;
    public string SmtpPassword { get; set; } = string.Empty;
    public string FromAddress  { get; set; } = "noreply@sheetlearning.it";
    public string FromName     { get; set; } = "SheetLearning";
}
