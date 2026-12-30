using DatSan.Api.Config;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Models;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Implements;
using DatSan.Api.Services.Interface;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace DatSan.Api.Tests;

/// <summary>Quên mật khẩu: gửi mã qua email, email chưa đăng ký, hết hạn, sai quá số lần, đổi mật khẩu — không cần DB hay SMTP thật.</summary>
public sealed class PasswordResetServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
    private const string Email = "an@datsan.vn";

    [Fact]
    public async Task Request_sends_a_six_digit_code_to_the_registered_email()
    {
        var t = new Harness();
        var result = await t.Service.RequestCodeAsync(new ForgotPasswordRequest { Email = "  AN@datsan.vn " }, default);

        var mail = Assert.Single(t.Mail.Sent);
        Assert.Equal((Email, "Nguyễn An"), (mail.To, mail.Name));
        Assert.Matches(@"^\d{6}$", mail.Code);
        Assert.Contains(mail.Code, mail.Subject);
        Assert.Contains(mail.Code, mail.Html);
        Assert.Equal((600, 60), (result.ExpiresInSeconds, result.ResendAfterSeconds));
    }

    [Fact]
    public async Task Unregistered_email_is_reported_and_locked_account_is_refused()
    {
        var t = new Harness();
        var unknown = await Assert.ThrowsAsync<ApiException>(() => t.Service.RequestCodeAsync(new ForgotPasswordRequest { Email = "ai.do@datsan.vn" }, default));
        Assert.Equal((404, "ACCOUNT_NOT_FOUND", "Tài khoản không tồn tại trong hệ thống."), (unknown.StatusCode, unknown.Code, unknown.Message));

        t.User.Status = "locked";
        var locked = await Assert.ThrowsAsync<ApiException>(() => t.Service.RequestCodeAsync(new ForgotPasswordRequest { Email = Email }, default));
        Assert.Equal((403, "ACCOUNT_LOCKED"), (locked.StatusCode, locked.Code));
        Assert.Empty(t.Mail.Sent);
    }

    [Fact]
    public async Task Resending_within_a_minute_is_refused()
    {
        var t = new Harness();
        await t.Service.RequestCodeAsync(new ForgotPasswordRequest { Email = Email }, default);
        var error = await Assert.ThrowsAsync<ApiException>(() => t.Service.RequestCodeAsync(new ForgotPasswordRequest { Email = Email }, default));
        Assert.Equal((429, "RESEND_TOO_SOON"), (error.StatusCode, error.Code));
        t.Clock.Advance(TimeSpan.FromSeconds(61));
        await t.Service.RequestCodeAsync(new ForgotPasswordRequest { Email = Email }, default);
        Assert.Equal(2, t.Mail.Sent.Count);
    }

    [Fact]
    public async Task Correct_code_sets_the_new_password_once()
    {
        var t = new Harness();
        await t.Service.RequestCodeAsync(new ForgotPasswordRequest { Email = Email }, default);
        var code = t.Mail.Sent[0].Code;

        await t.Service.ResetAsync(new ResetPasswordRequest { Email = Email, Code = code, NewPassword = "matkhaumoi" }, default);

        Assert.True(BCrypt.Net.BCrypt.Verify("matkhaumoi", t.Accounts.NewHash));
        Assert.Equal(t.OldHash, t.Accounts.ExpectedHash);
        var again = await Assert.ThrowsAsync<ApiException>(() =>
            t.Service.ResetAsync(new ResetPasswordRequest { Email = Email, Code = code, NewPassword = "matkhau2" }, default));
        Assert.Equal("CODE_EXPIRED", again.Code); // Mã chỉ dùng một lần.
    }

    [Fact]
    public async Task Wrong_codes_count_down_and_the_fifth_mistake_cancels_the_code()
    {
        var t = new Harness();
        await t.Service.RequestCodeAsync(new ForgotPasswordRequest { Email = Email }, default);
        var right = t.Mail.Sent[0].Code;
        var wrong = right == "000000" ? "111111" : "000000";

        for (var left = 4; left >= 1; left--)
        {
            var error = await Assert.ThrowsAsync<ApiException>(() =>
                t.Service.ResetAsync(new ResetPasswordRequest { Email = Email, Code = wrong, NewPassword = "matkhaumoi" }, default));
            Assert.Equal("INVALID_CODE", error.Code);
            Assert.Contains($"còn {left} lần", error.Message);
        }
        var last = await Assert.ThrowsAsync<ApiException>(() =>
            t.Service.ResetAsync(new ResetPasswordRequest { Email = Email, Code = wrong, NewPassword = "matkhaumoi" }, default));
        Assert.Equal("TOO_MANY_ATTEMPTS", last.Code);
        var afterwards = await Assert.ThrowsAsync<ApiException>(() =>
            t.Service.ResetAsync(new ResetPasswordRequest { Email = Email, Code = right, NewPassword = "matkhaumoi" }, default));
        Assert.Equal("CODE_EXPIRED", afterwards.Code); // Kể cả mã đúng cũng không dùng được nữa.
        Assert.Null(t.Accounts.NewHash);
    }

    [Fact]
    public async Task Code_expires_after_ten_minutes()
    {
        var t = new Harness();
        await t.Service.RequestCodeAsync(new ForgotPasswordRequest { Email = Email }, default);
        t.Clock.Advance(TimeSpan.FromMinutes(10));
        var error = await Assert.ThrowsAsync<ApiException>(() =>
            t.Service.ResetAsync(new ResetPasswordRequest { Email = Email, Code = t.Mail.Sent[0].Code, NewPassword = "matkhaumoi" }, default));
        Assert.Equal("CODE_EXPIRED", error.Code);
    }

    [Fact]
    public async Task Smtp_failure_reports_an_error_and_allows_trying_again()
    {
        var t = new Harness();
        t.Mail.Fail = true;
        var error = await Assert.ThrowsAsync<ApiException>(() => t.Service.RequestCodeAsync(new ForgotPasswordRequest { Email = Email }, default));
        Assert.Equal((502, "EMAIL_SEND_FAILED"), (error.StatusCode, error.Code));
        t.Mail.Fail = false;
        await t.Service.RequestCodeAsync(new ForgotPasswordRequest { Email = Email }, default); // Không phải đợi 60 giây.
        Assert.Single(t.Mail.Sent);
    }

    [Fact]
    public async Task Without_smtp_development_logs_the_code_and_production_refuses()
    {
        var dev = new Harness(configured: false, environment: "Development");
        await dev.Service.RequestCodeAsync(new ForgotPasswordRequest { Email = Email }, default);
        Assert.Empty(dev.Mail.Sent);

        var prod = new Harness(configured: false, environment: "Production");
        var error = await Assert.ThrowsAsync<ApiException>(() => prod.Service.RequestCodeAsync(new ForgotPasswordRequest { Email = Email }, default));
        Assert.Equal((503, "EMAIL_NOT_CONFIGURED"), (error.StatusCode, error.Code));
    }

    [Fact]
    public void Codes_are_six_digits()
    {
        for (var i = 0; i < 200; i++) Assert.Matches(@"^\d{6}$", PasswordResetService.NewCode());
    }

    // ---------- trợ giúp ----------

    private sealed class Harness
    {
        public readonly string OldHash = BCrypt.Net.BCrypt.HashPassword("123456", 4);
        public User User { get; }
        public FakeMail Mail { get; }
        public FakeAccounts Accounts { get; } = new();
        public MovableClock Clock { get; } = new(Start);
        public PasswordResetService Service { get; }

        public Harness(bool configured = true, string environment = "Development")
        {
            User = new User { Id = 4, Name = "Nguyễn An", Email = Email, Role = "player", Status = "active", PasswordHash = OldHash };
            Mail = new FakeMail { IsConfigured = configured };
            Service = new PasswordResetService(new FakeUsers(User), Accounts, Mail, new MemoryCache(new MemoryCacheOptions()),
                Options.Create(new JwtOptions { Key = "test-jwt-key-0123456789-0123456789-abcdef", Issuer = "t", Audience = "t" }),
                new FakeEnvironment(environment), Clock, NullLogger<PasswordResetService>.Instance);
        }
    }

    private sealed class FakeMail : IEmailSender
    {
        public bool IsConfigured { get; init; }
        public bool Fail { get; set; }
        public List<(string To, string Name, string Subject, string Html, string Code)> Sent { get; } = [];

        public Task SendAsync(string toAddress, string toName, string subject, string htmlBody, string textBody, CancellationToken cancellationToken)
        {
            if (Fail) throw new EmailSendException("SMTP lỗi");
            var code = System.Text.RegularExpressions.Regex.Match(textBody, @"\b\d{6}\b").Value;
            Sent.Add((toAddress, toName, subject, htmlBody, code));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeUsers(User user) : IUserRepository
    {
        public Task<User?> FindByEmailAsync(string email, CancellationToken ct) => Task.FromResult<User?>(email == user.Email ? user : null);
        public Task<User?> FindByIdAsync(long id, CancellationToken ct) => Task.FromResult<User?>(id == user.Id ? user : null);
        public Task<bool> EmailExistsAsync(string email, CancellationToken ct) => Task.FromResult(email == user.Email);
        public Task<bool> PhoneExistsAsync(string phone, CancellationToken ct) => Task.FromResult(false);
        public Task AddAsync(User newUser, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeAccounts : IAccountRepository
    {
        public string? ExpectedHash { get; private set; }
        public string? NewHash { get; private set; }
        public Task<bool> PhoneUsedByOtherAsync(string phone, long userId, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> UpdateProfileAsync(long userId, string name, string? phone, string? address, double? lat, double? lng, CancellationToken ct) => Task.FromResult(true);
        public Task<bool> UpdatePasswordHashAsync(long userId, string expectedHash, string newHash, CancellationToken ct)
        {
            ExpectedHash = expectedHash;
            NewHash = newHash;
            return Task.FromResult(true);
        }
    }

    private sealed class FakeEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "DatSan.Api.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class MovableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset current = now;
        public void Advance(TimeSpan by) => current += by;
        public override DateTimeOffset GetUtcNow() => current;
    }
}
