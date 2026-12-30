using DatSan.Api.Data;
using DatSan.Api.Repositories.Interface;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DatSan.Api.Repositories.Implements;

public sealed class AccountRepository(AppDbContext db) : IAccountRepository
{
    public Task<bool> PhoneUsedByOtherAsync(string phone, long userId, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(x => x.Phone == phone && x.Id != userId, cancellationToken);

    public async Task<bool> UpdateProfileAsync(long userId, string name, string? phone, string? address,
        double? lat, double? lng, CancellationToken cancellationToken)
    {
        try
        {
            var rows = await db.Users.Where(x => x.Id == userId).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Name, name)
                .SetProperty(x => x.Phone, phone)
                .SetProperty(x => x.Address, address)
                .SetProperty(x => x.Lat, lat)
                .SetProperty(x => x.Lng, lng), cancellationToken);
            return rows == 1;
        }
        catch (Exception error) when (UniqueViolation(error))
        {
            // Người khác vừa lấy SĐT này giữa lúc kiểm tra và lúc ghi (index uq_users_phone).
            throw new DuplicateUserException("phone", error);
        }
    }

    public async Task<bool> UpdatePasswordHashAsync(long userId, string expectedHash, string newHash,
        CancellationToken cancellationToken) =>
        await db.Users.Where(x => x.Id == userId && x.PasswordHash == expectedHash)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.PasswordHash, newHash), cancellationToken) == 1;

    private static bool UniqueViolation(Exception error)
    {
        for (Exception? e = error; e is not null; e = e.InnerException)
            if (e is SqlException { Number: 2601 or 2627 }) return true;
        return false;
    }
}
