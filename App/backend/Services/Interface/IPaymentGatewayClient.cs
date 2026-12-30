namespace DatSan.Api.Services.Interface;

public sealed record GatewayBill(string BillId, string QrUrl);

/// <summary>Không gọi được cổng hoặc cổng từ chối yêu cầu.</summary>
public sealed class PaymentGatewayException(string message, Exception? inner = null) : Exception(message, inner);

public interface IPaymentGatewayClient
{
    /// <summary>Tạo (hoặc lấy lại) hóa đơn cho orderId; cổng trả mã hóa đơn và ảnh QR.</summary>
    Task<GatewayBill> CreateBillAsync(string orderId, long amount, string orderInfo, CancellationToken cancellationToken);
}
