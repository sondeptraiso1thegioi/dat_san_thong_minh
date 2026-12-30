using DatSan.Api.DTOs;

namespace DatSan.Api.Services.Interface;

public interface IAdminRevenueService
{
    /// <summary>Doanh thu nền tảng (hoa hồng + VIP); mặc định 30 ngày gần nhất, tối đa 366 ngày.</summary>
    Task<AdminRevenueResponse> GetRevenueAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken);
}
