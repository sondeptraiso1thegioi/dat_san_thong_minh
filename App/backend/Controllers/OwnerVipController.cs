using DatSan.Api.DTOs;
using DatSan.Api.Services.Interface;
using DatSan.Api.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DatSan.Api.Controllers;

/// <summary>Chủ sân mua gói VIP cho cụm sân đã duyệt (UC "Mua gói VIP").</summary>
[ApiController]
[Route("api/owner")]
[Authorize(Roles = "owner")]
public sealed class OwnerVipController(IVipService vip) : ControllerBase
{
    /// <summary>Tình trạng VIP của cụm sân, các gói đang bán và lịch sử mua.</summary>
    [HttpGet("venues/{venueId:long}/vip")]
    public async Task<ActionResult<ApiResponse<OwnerVipOverviewDto>>> Overview(long venueId, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<OwnerVipOverviewDto>(await vip.GetOverviewAsync(User.GetUserId(), venueId, cancellationToken)));

    /// <summary>Mua gói: tạo lượt mua chờ thanh toán và hóa đơn QR ở cổng giả lập.</summary>
    [HttpPost("venues/{venueId:long}/vip")]
    public async Task<ActionResult<ApiResponse<VipCheckoutResponse>>> Purchase(
        long venueId, VipPurchaseRequest request, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<VipCheckoutResponse>(await vip.StartPurchaseAsync(User.GetUserId(), venueId, request, cancellationToken)));

    /// <summary>App hỏi trạng thái mỗi 3 giây trong lúc chờ quét QR.</summary>
    [HttpGet("vip/payments/{paymentId:long}")]
    public async Task<ActionResult<ApiResponse<VipPaymentStatusDto>>> PaymentStatus(long paymentId, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<VipPaymentStatusDto>(await vip.GetPaymentStatusAsync(User.GetUserId(), paymentId, cancellationToken)));
}
