using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Models;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Implements;
using DatSan.Api.Services.Interface;
using DatSan.Api.Utils;
using Xunit;

namespace DatSan.Api.Tests;

public sealed class AccountServiceTests
{
    private static readonly string OldHash = BCrypt.Net.BCrypt.HashPassword("old-pass", 4);

    [Fact]
    public async Task Update_profile_normalizes_and_saves_all_fields()
    {
        var (service, repo, _, _) = Create("player");
        var result = await service.UpdateProfileAsync(7, new UpdateProfileRequest
        {
            Name = "  Nguyễn   Văn  An ", Phone = " 0912345678 ", Address = " 12  Xuân Thủy,  Cầu Giấy ", Lat = 21.03, Lng = 105.78
        }, CancellationToken.None);

        Assert.Equal("Nguyễn Văn An", result.Name);
        Assert.Equal("0912345678", result.Phone);
        Assert.Equal("12 Xuân Thủy, Cầu Giấy", result.Address);
        Assert.Equal(21.03, result.Lat);
        Assert.Equal(("Nguyễn Văn An", "0912345678", "12 Xuân Thủy, Cầu Giấy", (double?)21.03, (double?)105.78), repo.Saved);
        Assert.Equal("user@example.com", result.Email); // Email không đổi qua API này.
    }

    [Fact]
    public async Task Clearing_address_and_pin_saves_nulls()
    {
        var (service, repo, _, _) = Create("player");
        var result = await service.UpdateProfileAsync(7, new UpdateProfileRequest { Name = "An", Phone = "0912345678", Address = "   " }, CancellationToken.None);
        Assert.Null(result.Address);
        Assert.Null(result.Lat);
        Assert.Equal(("An", "0912345678", (string?)null, (double?)null, (double?)null), repo.Saved);
    }

    [Theory]
    [InlineData("player", "")]
    [InlineData("owner", "  ")]
    [InlineData("player", "912345678")]
    [InlineData("admin", "09123456789")]
    [InlineData("admin", "0912-34567")]
    public async Task Phone_is_required_for_player_owner_and_must_be_valid(string role, string phone)
    {
        var (service, repo, _, _) = Create(role);
        var error = await Assert.ThrowsAsync<ApiException>(() =>
            service.UpdateProfileAsync(7, new UpdateProfileRequest { Name = "Tên hợp lệ", Phone = phone }, CancellationToken.None));
        Assert.Equal("VALIDATION_ERROR", error.Code);
        Assert.Null(repo.Saved);
    }

    [Fact]
    public async Task Admin_may_leave_phone_empty()
    {
        var (service, repo, _, _) = Create("admin");
        var result = await service.UpdateProfileAsync(7, new UpdateProfileRequest { Name = "Quản trị viên", Phone = "" }, CancellationToken.None);
        Assert.Null(result.Phone);
        Assert.NotNull(repo.Saved);
    }

    [Theory]
    [InlineData(21.0, null)]
    [InlineData(null, 105.8)]
    [InlineData(35.6, 139.7)]   // Tokyo
    [InlineData(21.0, 111.0)]
    public async Task Pin_must_have_both_coordinates_inside_vietnam(double? lat, double? lng)
    {
        var (service, repo, _, _) = Create("player");
        var error = await Assert.ThrowsAsync<ApiException>(() => service.UpdateProfileAsync(7,
            new UpdateProfileRequest { Name = "An", Phone = "0912345678", Lat = lat, Lng = lng }, CancellationToken.None));
        Assert.Equal("VALIDATION_ERROR", error.Code);
        Assert.Null(repo.Saved);
    }

    [Fact]
    public async Task Short_name_is_rejected()
    {
        var (service, _, _, _) = Create("player");
        var error = await Assert.ThrowsAsync<ApiException>(() => service.UpdateProfileAsync(7,
            new UpdateProfileRequest { Name = " A ", Phone = "0912345678" }, CancellationToken.None));
        Assert.Equal("VALIDATION_ERROR", error.Code);
    }

    [Fact]
    public async Task Phone_of_another_account_is_rejected_before_and_during_save()
    {
        var (service, repo, _, _) = Create("player");
        repo.TakenPhone = "0988888888";
        var before = await Assert.ThrowsAsync<ApiException>(() => service.UpdateProfileAsync(7,
            new UpdateProfileRequest { Name = "An", Phone = "0988888888" }, CancellationToken.None));
        Assert.Equal("PHONE_TAKEN", before.Code);

        repo.TakenPhone = null;
        repo.DuplicateOnSave = true; // Người khác lấy SĐT giữa lúc kiểm tra và lúc ghi.
        var during = await Assert.ThrowsAsync<ApiException>(() => service.UpdateProfileAsync(7,
            new UpdateProfileRequest { Name = "An", Phone = "0977777777" }, CancellationToken.None));
        Assert.Equal("PHONE_TAKEN", during.Code);
    }

    [Fact]
    public async Task Keeping_own_phone_skips_duplicate_check()
    {
        var (service, repo, _, _) = Create("player");
        repo.TakenPhone = "0912345678"; // Chính SĐT hiện tại của người này.
        await service.UpdateProfileAsync(7, new UpdateProfileRequest { Name = "An", Phone = "0912345678" }, CancellationToken.None);
        Assert.NotNull(repo.Saved);
    }

    [Fact]
    public async Task Locked_or_missing_user_cannot_read_or_update()
    {
        var (service, _, user, _) = Create("player");
        user.Status = "locked";
        var error = await Assert.ThrowsAsync<ApiException>(() => service.GetProfileAsync(7, CancellationToken.None));
        Assert.Equal(401, error.StatusCode);
    }

    [Fact]
    public async Task Change_password_requires_correct_current_password()
    {
        var (service, repo, _, _) = Create("owner");
        var error = await Assert.ThrowsAsync<ApiException>(() => service.ChangePasswordAsync(7,
            new ChangePasswordRequest { CurrentPassword = "wrong", NewPassword = "new-pass-1" }, CancellationToken.None));
        Assert.Equal("WRONG_PASSWORD", error.Code);
        Assert.Null(repo.NewHash);
    }

    [Theory]
    [InlineData("old-pass", "SAME_PASSWORD")]
    [InlineData("12345", "VALIDATION_ERROR")]
    public async Task New_password_must_differ_and_be_long_enough(string newPassword, string code)
    {
        var (service, repo, _, _) = Create("player");
        var error = await Assert.ThrowsAsync<ApiException>(() => service.ChangePasswordAsync(7,
            new ChangePasswordRequest { CurrentPassword = "old-pass", NewPassword = newPassword }, CancellationToken.None));
        Assert.Equal(code, error.Code);
        Assert.Null(repo.NewHash);
    }

    [Fact]
    public async Task Change_password_saves_new_hash_and_issues_session_with_new_stamp()
    {
        var (service, repo, _, tokens) = Create("player");
        var session = await service.ChangePasswordAsync(7,
            new ChangePasswordRequest { CurrentPassword = "old-pass", NewPassword = "new-pass-1" }, CancellationToken.None);

        Assert.Equal(OldHash, repo.ExpectedHash);
        Assert.True(BCrypt.Net.BCrypt.Verify("new-pass-1", repo.NewHash!));
        Assert.Equal(repo.NewHash, tokens.LastHash); // Token mới mang dấu vân tay của hash mới.
        Assert.Equal("token", session.AccessToken);
    }

    [Fact]
    public async Task Concurrent_password_change_is_reported()
    {
        var (service, repo, _, _) = Create("player");
        repo.PasswordAlreadyChanged = true;
        var error = await Assert.ThrowsAsync<ApiException>(() => service.ChangePasswordAsync(7,
            new ChangePasswordRequest { CurrentPassword = "old-pass", NewPassword = "new-pass-1" }, CancellationToken.None));
        Assert.Equal("PASSWORD_CHANGED", error.Code);
    }

    [Fact]
    public void Password_stamp_changes_with_hash_and_key()
    {
        const string key = "only-for-unit-tests-this-is-not-a-deployment-key-123456";
        var stamp = PasswordStamp.Of(OldHash, key);
        Assert.True(PasswordStamp.Matches(stamp, OldHash, key));
        Assert.False(PasswordStamp.Matches(stamp, BCrypt.Net.BCrypt.HashPassword("new-pass-1", 4), key));
        Assert.False(PasswordStamp.Matches(stamp, OldHash, key + "x"));
        Assert.False(PasswordStamp.Matches(null, OldHash, key)); // Token cũ chưa có claim → phải đăng nhập lại.
        Assert.False(stamp.Contains(OldHash, StringComparison.Ordinal));
    }

    private static (AccountService service, FakeAccounts repo, User user, FakeTokens tokens) Create(string role)
    {
        var user = new User
        {
            Id = 7, Name = "Người dùng", Email = "user@example.com", Phone = "0912345678", Role = role,
            Status = "active", PasswordHash = OldHash
        };
        var repo = new FakeAccounts();
        var tokens = new FakeTokens();
        return (new AccountService(new FakeUsers(user), repo, tokens), repo, user, tokens);
    }

    private sealed class FakeTokens : IJwtTokenService
    {
        public string? LastHash { get; private set; }
        public AuthResponse CreateSession(User user)
        {
            LastHash = user.PasswordHash;
            return new AuthResponse("token", DateTimeOffset.UnixEpoch, UserDto.From(user));
        }
    }

    private sealed class FakeAccounts : IAccountRepository
    {
        public string? TakenPhone { get; set; }
        public bool DuplicateOnSave { get; set; }
        public bool PasswordAlreadyChanged { get; set; }
        public (string, string?, string?, double?, double?)? Saved { get; private set; }
        public string? ExpectedHash { get; private set; }
        public string? NewHash { get; private set; }

        public Task<bool> PhoneUsedByOtherAsync(string phone, long userId, CancellationToken ct) => Task.FromResult(phone == TakenPhone);

        public Task<bool> UpdateProfileAsync(long userId, string name, string? phone, string? address, double? lat, double? lng, CancellationToken ct)
        {
            if (DuplicateOnSave) throw new DuplicateUserException("phone");
            Saved = (name, phone, address, lat, lng);
            return Task.FromResult(true);
        }

        public Task<bool> UpdatePasswordHashAsync(long userId, string expectedHash, string newHash, CancellationToken ct)
        {
            if (PasswordAlreadyChanged) return Task.FromResult(false);
            ExpectedHash = expectedHash;
            NewHash = newHash;
            return Task.FromResult(true);
        }
    }

    private sealed class FakeUsers(User user) : IUserRepository
    {
        public Task<User?> FindByEmailAsync(string email, CancellationToken ct) => Task.FromResult<User?>(user);
        public Task<User?> FindByIdAsync(long id, CancellationToken ct) => Task.FromResult<User?>(id == user.Id ? Clone(user) : null);
        public Task<bool> EmailExistsAsync(string email, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> PhoneExistsAsync(string phone, CancellationToken ct) => Task.FromResult(false);
        public Task AddAsync(User newUser, CancellationToken ct) => Task.CompletedTask;
        private static User Clone(User u) => new()
        {
            Id = u.Id, Name = u.Name, Email = u.Email, Phone = u.Phone, Role = u.Role, Status = u.Status,
            PasswordHash = u.PasswordHash, Address = u.Address, Lat = u.Lat, Lng = u.Lng, CreatedAt = u.CreatedAt
        };
    }
}
