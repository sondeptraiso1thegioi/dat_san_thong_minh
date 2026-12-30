namespace DatSan.Api.Repositories.Interface;

public sealed record SettingRow(string Key, string Value, DateTimeOffset UpdatedAt);

/// <summary>Đọc/ghi dbo.ai_settings cho tab Cấu hình của admin.</summary>
public interface IAdminSettingRepository
{
    Task<IReadOnlyList<SettingRow>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>Ghi nhiều khóa trong một transaction (cập nhật dòng có sẵn, thiếu thì thêm).</summary>
    Task SaveAsync(IReadOnlyDictionary<string, string> values, DateTimeOffset now, CancellationToken cancellationToken);
}
