namespace DatSan.Api.Services.Interface;

/// <summary>Không gửi được email (sai cấu hình SMTP, mất mạng, máy chủ từ chối).</summary>
public sealed class EmailSendException(string message, Exception? inner = null) : Exception(message, inner);

public interface IEmailSender
{
    bool IsConfigured { get; }
    Task SendAsync(string toAddress, string toName, string subject, string htmlBody, string textBody, CancellationToken cancellationToken);
}
