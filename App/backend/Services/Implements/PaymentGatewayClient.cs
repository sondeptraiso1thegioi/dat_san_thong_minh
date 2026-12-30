using System.Net.Http.Json;
using DatSan.Api.Config;
using DatSan.Api.Services.Interface;
using DatSan.Api.Utils;
using Microsoft.Extensions.Options;

namespace DatSan.Api.Services.Implements;

/// <summary>Gọi POST {BaseUrl}/create-bill của cổng giả lập, ký HMAC như Cinema PaymentService.</summary>
public sealed class PaymentGatewayClient(HttpClient http, IOptions<PaymentGatewayOptions> options) : IPaymentGatewayClient
{
    private sealed record CreateBillResponse(string? BillId, string? QrUrl);

    public async Task<GatewayBill> CreateBillAsync(string orderId, long amount, string orderInfo, CancellationToken cancellationToken)
    {
        var config = options.Value;
        var request = new
        {
            orderId, amount, orderInfo,
            signature = PaymentSecurity.Sign(PaymentSecurity.CreateBillData(orderId, amount), config.SecretKey),
        };
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync($"{config.BaseUrl.TrimEnd('/')}/create-bill", request, cancellationToken);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
        {
            throw new PaymentGatewayException("Không kết nối được cổng thanh toán.", error);
        }
        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new PaymentGatewayException($"Cổng thanh toán từ chối yêu cầu ({(int)response.StatusCode}).");
            var body = await response.Content.ReadFromJsonAsync<CreateBillResponse>(cancellationToken);
            if (string.IsNullOrWhiteSpace(body?.BillId) || string.IsNullOrWhiteSpace(body.QrUrl))
                throw new PaymentGatewayException("Cổng thanh toán trả dữ liệu không hợp lệ.");
            return new GatewayBill(body.BillId, body.QrUrl);
        }
    }
}
