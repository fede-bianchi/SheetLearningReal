using System.Net;
using System.Net.Mail;

namespace MusicApp.Application.Validators;

public static class EmailValidatorHelper
{
    public static bool IsValidDomain(string email)
    {
        try
        {
            var atIndex = email.LastIndexOf('@');
            if (atIndex <= 0 || atIndex >= email.Length - 1)
                return false;

            var domain = email[(atIndex + 1)..];

            if (!MailAddress.TryCreate(email, out _))
                return false;

            var entry = Dns.GetHostEntry(domain);
            return entry.AddressList.Length > 0;
        }
        catch
        {
            return false;
        }
    }
}
