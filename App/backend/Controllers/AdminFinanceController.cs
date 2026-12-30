using DatSan.Api.DTOs;
using DatSan.Api.Services.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DatSan.Api.Controllers;

/// <summary>Đối soát tiền: hoàn tiền cho người chơi, chuyển tiền cho chủ sân. Chỉ admin.</summary>
[ApiController]
[Route("api/admin/finance")]
[Authorize(Roles = "admin")]
public sealed class AdminFinanceController(IAdminFinanceService finance) : ControllerBase
{
    /// <summary>status = refund_pending (mặc định) | refunded.</summary>
    [HttpGet("refunds")]
    public async Task<ActionResult<ApiResponse<AdminRefundListResponse>>> Refunds([FromQuery] string? status, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<AdminRefundListResponse>(await finance.ListRefundsAsync(status, cancellationToken)));

    [HttpPost("refunds/{paymentId:long}/complete")]
    public async Task<ActionResult<ApiResponse<AdminRefundResult>>> CompleteRefund(long paymentId, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<AdminRefundResult>(await finance.CompleteRefundAsync(paymentId, cancellationToken)));

    [HttpGet("payouts")]
    public async Task<ActionResult<ApiResponse<AdminPayoutListResponse>>> Payouts(CancellationToken cancellationToken) =>
        Ok(new ApiResponse<AdminPayoutListResponse>(await finance.ListPayoutsAsync(cancellationToken)));

    [HttpPost("payouts/{ownerId:long}/pay")]
    public async Task<ActionResult<ApiResponse<AdminPayoutResult>>> Pay(
        long ownerId, [FromBody] AdminPayoutRequest request, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<AdminPayoutResult>(await finance.PayOwnerAsync(ownerId, request, cancellationToken)));
}
