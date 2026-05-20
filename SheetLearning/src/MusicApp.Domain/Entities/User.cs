namespace MusicApp.Domain.Entities;

public class User
{
    public int Id { get; set; }
    public string Nome { get; set; } = string.Empty;
    public string Cognome { get; set; } = string.Empty;
    public string Nickname { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public DateOnly DataNascita { get; set; }
    public string? Descrizione { get; set; }
    public string? Strumento { get; set; }
    public int RoleId { get; set; }
    public int PlanId { get; set; }
    public decimal Saldo { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Role Role { get; set; } = null!;
    public Plan Plan { get; set; } = null!;
}
