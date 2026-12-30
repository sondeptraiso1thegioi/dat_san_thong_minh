namespace DatSan.Api.DTOs;

/// <summary>Approximate: kết quả chỉ ở mức đường/phường (không khớp số nhà hay công trình) nên cần chỉnh lại ghim.</summary>
public sealed record GeocodeResultDto(string Label, string FullAddress, double Lat, double Lng, bool Approximate);
