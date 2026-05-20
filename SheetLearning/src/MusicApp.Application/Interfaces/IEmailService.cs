namespace MusicApp.Application.Interfaces;

public interface IEmailService
{
    Task SendWelcomeEmailAsync(string toEmail, string nome);
    Task SendPaymentConfirmationEmailAsync(string toEmail, string nome, string planName, decimal amount, int lezioni);
}
