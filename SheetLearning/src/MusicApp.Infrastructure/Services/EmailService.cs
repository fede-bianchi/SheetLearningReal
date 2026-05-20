using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using MimeKit.Text;
using MusicApp.Application.Interfaces;
using MusicApp.Application.Options;

namespace MusicApp.Infrastructure.Services;

public class EmailService : IEmailService
{
    private readonly EmailOptions _options;

    public EmailService(IOptions<EmailOptions> options)
    {
        _options = options.Value;
    }

    public async Task SendWelcomeEmailAsync(string toEmail, string nome)
    {
        var subject = "Benvenuto su SheetLearning!";
        var body = $@"
<h2>Ciao {nome},</h2>
<p>Grazie per esserti iscritto a <strong>SheetLearning</strong> — la piattaforma per imparare la musica con precisione!</p>
<p>Con il tuo account puoi:</p>
<ul>
    <li>Esercitarti con lettura note, accordi e ritmo</li>
    <li>Prenotare lezioni con insegnanti qualificati</li>
    <li>Partecipare alla community nel forum</li>
</ul>
<p>Se hai domande, non esitare a contattarci.</p>
<p>A presto,<br/>Il team di SheetLearning</p>";

        await SendAsync(toEmail, subject, body);
    }

    public async Task SendPaymentConfirmationEmailAsync(string toEmail, string nome, string planName, decimal amount, int lezioni)
    {
        var subject = "Pagamento confermato - SheetLearning";
        var body = $@"
<h2>Ciao {nome},</h2>
<p>Il tuo pagamento di <strong>{amount:N2} €</strong> per il piano <strong>{planName}</strong> è stato confermato con successo!</p>
<p>Hai diritto a <strong>{lezioni} lezioni</strong> da utilizzare sulla piattaforma.</p>
<p>Puoi iniziare subito a prenotare lezioni dalla tua dashboard.</p>
<p>Grazie per aver scelto SheetLearning!</p>
<p>A presto,<br/>Il team di SheetLearning</p>";

        await SendAsync(toEmail, subject, body);
    }

    private async Task SendAsync(string toEmail, string subject, string htmlBody)
    {
        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
        message.To.Add(new MailboxAddress(string.Empty, toEmail));
        message.Subject = subject;
        message.Body = new TextPart(TextFormat.Html) { Text = htmlBody };

        using var client = new SmtpClient();
        await client.ConnectAsync(_options.SmtpHost, _options.SmtpPort,
            _options.SmtpPort == 587 ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto);

        if (!string.IsNullOrWhiteSpace(_options.SmtpUsername))
        {
            await client.AuthenticateAsync(_options.SmtpUsername, _options.SmtpPassword);
        }

        await client.SendAsync(message);
        await client.DisconnectAsync(true);
    }
}
