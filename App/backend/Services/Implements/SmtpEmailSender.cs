using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using DatSan.Api.Config;
using DatSan.Api.Services.Interface;
using Microsoft.Extensions.Options;

namespace DatSan.Api.Services.Implements;

/// <summary>Gửi email qua SMTP bằng System.Net.Mail (có sẵn trong .NET, không cần thêm gói).</summary>
public sealed class SmtpEmailSender(IOptionsMonitor<EmailOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public bool IsConfigured => options.CurrentValue.IsConfigured;

    public async Task SendAsync(string toAddress, string toName, string subject, string htmlBody, string textBody, CancellationToken cancellationToken)
    {
        var settings = options.CurrentValue;
        if (!settings.IsConfigured) throw new EmailSendException("Chưa cấu hình SMTP (mục Email).");
        using var message = new MailMessage
        {
            From = new MailAddress(settings.Sender, settings.FromName, Encoding.UTF8),
            Subject = subject,
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
        };
        message.To.Add(new MailAddress(toAddress, toName, Encoding.UTF8));
        // Bản chữ thường cho ứng dụng email không hiện HTML, bản HTML cho phần còn lại.
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(textBody, Encoding.UTF8, MediaTypeNames.Text.Plain));
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(htmlBody, Encoding.UTF8, MediaTypeNames.Text.Html));

        using var client = new SmtpClient(settings.Host.Trim(), settings.Port)
        {
            EnableSsl = settings.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(settings.UserName.Trim(), settings.Password.Replace(" ", "")),
            Timeout = Math.Clamp(settings.TimeoutSeconds, 5, 60) * 1000,
        };
        try
        {
            await client.SendMailAsync(message, cancellationToken);
        }
        catch (Exception error) when (error is SmtpException or InvalidOperationException or IOException)
        {
            // Không ghi mật khẩu hay nội dung thư vào log.
            logger.LogWarning("Gửi email tới {To} thất bại: {Type} {Message}", toAddress, error.GetType().Name, error.Message);
            throw new EmailSendException("Máy chủ email từ chối hoặc không kết nối được.", error);
        }
    }
}
