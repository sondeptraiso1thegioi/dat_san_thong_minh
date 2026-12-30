using DatSan.Api.Data;
using DatSan.Api.Models;
using DatSan.Api.Repositories.Interface;
using Microsoft.EntityFrameworkCore;

namespace DatSan.Api.Repositories.Implements;

public sealed class AdminSettingRepository(AppDbContext db) : IAdminSettingRepository
{
    public async Task<IReadOnlyList<SettingRow>> GetAllAsync(CancellationToken cancellationToken) =>
        await db.AiSettings.AsNoTracking().Select(s => new SettingRow(s.Key, s.Value, s.UpdatedAt)).ToListAsync(cancellationToken);

    public async Task SaveAsync(IReadOnlyDictionary<string, string> values, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var keys = values.Keys.ToList();
        var existing = await db.AiSettings.Where(s => keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key, cancellationToken);
        foreach (var (key, value) in values)
        {
            if (existing.TryGetValue(key, out var row))
            {
                row.Value = value;
                row.UpdatedAt = now;
            }
            else
            {
                db.AiSettings.Add(new AiSetting { Key = key, Value = value, UpdatedAt = now });
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
