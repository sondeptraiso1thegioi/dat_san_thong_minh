using DatSan.Api.DTOs;

namespace DatSan.Api.Services.Interface;

public interface IAdminStatsService
{
    /// <summary>Lưu lượng đặt sân; mặc định 30 ngày gần nhất, tối đa 366 ngày.</summary>
    Task<AdminStatsResponse> GetTrafficAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken);
}
