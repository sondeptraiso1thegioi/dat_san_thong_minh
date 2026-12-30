namespace DatSan.Api.Config;

/// <summary>Cấu hình cổng thanh toán giả lập. SecretKey nằm trong appsettings.Local.json (scripts/setup-local.ps1 tạo), không commit.</summary>
public sealed class PaymentGatewayOptions
{
    public string BaseUrl { get; init; } = "";
    public string SecretKey { get; init; } = "";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(BaseUrl) && SecretKey.Length >= 16;
}
