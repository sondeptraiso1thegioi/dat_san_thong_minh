using DatSan.Api.DTOs;
using DatSan.Api.Services.Implements;
using DatSan.Api.Services.Interface;
using DatSan.Api.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DatSan.Api.Controllers;

[ApiController]
public sealed class PaymentsController(IPaymentService service, IVipService vip) : ControllerBase
{
    /// <summary>Người chơi bấm Thanh toán: trả hóa đơn và ảnh QR của cổng giả lập.</summary>
    [HttpPost("api/player/bookings/{bookingId:long}/payment")]
    [Authorize(Roles = "player")]
    public async Task<ActionResult<ApiResponse<CheckoutResponse>>> Checkout(long bookingId, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<CheckoutResponse>(await service.StartCheckoutAsync(User.GetUserId(), bookingId, cancellationToken)));

    /// <summary>
    /// Cổng thanh toán giả lập gọi về; xác thực bằng chữ ký HMAC thay cho đăng nhập.
    /// Đơn mua VIP (mã bắt đầu bằng "VIP") do VipService xử lý, còn lại là đơn đặt sân.
    /// </summary>
    [HttpPost("api/payments/callback")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<PaymentCallbackResult>>> Callback(
        [FromBody] PaymentCallbackRequest request, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<PaymentCallbackResult>(VipRules.IsVipOrder(request.OrderId)
            ? await vip.HandleCallbackAsync(request, cancellationToken)
            : await service.HandleCallbackAsync(request, cancellationToken)));
}
