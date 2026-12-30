using DatSan.Api.DTOs;

namespace DatSan.Api.Services.Interface;

public interface IGeocodingService
{
    Task<IReadOnlyList<GeocodeResultDto>> SearchAsync(string query, CancellationToken cancellationToken);
}
