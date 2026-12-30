using DatSan.Api.DTOs;

namespace DatSan.Api.Services.Interface;

public interface IAdminSettingsService
{
    Task<AdminSettingsResponse> GetAsync(CancellationToken cancellationToken);
    Task<AdminSettingsResponse> SaveAsync(AdminSettingsDto settings, CancellationToken cancellationToken);
}
