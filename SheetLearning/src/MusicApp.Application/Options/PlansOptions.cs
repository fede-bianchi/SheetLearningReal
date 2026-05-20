namespace MusicApp.Application.Options;

public class PlansOptions
{
    public const string SectionName = "Plans";
    public decimal ProMonthlyPriceEur { get; set; } = 9.99m;
    public decimal ProPriceEur { get; set; } = 29.99m;
    public decimal UltraPriceEur { get; set; } = 49.99m;
    public int ProLezioni { get; set; } = 10;
    public int UltraLezioni { get; set; } = 20;
    public decimal TeacherEarningPerLesson { get; set; } = 15.00m;
}
