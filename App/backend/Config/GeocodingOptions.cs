namespace DatSan.Api.Config;

/// <summary>
/// Tìm tọa độ theo địa chỉ qua Nominatim (OpenStreetMap). Điều khoản của máy chủ công cộng:
/// tối đa 1 request/giây cho cả ứng dụng, User-Agent riêng, ghi nguồn OSM, lưu cache, không gợi ý-khi-gõ.
/// https://operations.osmfoundation.org/policies/nominatim/
/// </summary>
public sealed class GeocodingOptions
{
    public string BaseUrl { get; init; } = "https://nominatim.openstreetmap.org";
    public string UserAgent { get; init; } = "SunSport-DatSanThongMinh/1.0 (do an sinh vien)";
    public int TimeoutSeconds { get; init; } = 8;
}
