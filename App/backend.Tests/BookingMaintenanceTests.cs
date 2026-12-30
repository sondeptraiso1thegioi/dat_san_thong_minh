using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Implements;
using Xunit;

namespace DatSan.Api.Tests;

public sealed class BookingMaintenanceTests
{
    [Fact]
    public async Task Run_once_cancels_expired_holds_then_completes_played_bookings_with_same_clock()
    {
        var now = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        var repo = new FakeRepo { Expired = 2, Completed = 5 };
        var result = await BookingMaintenanceService.RunOnceAsync(repo, now, CancellationToken.None);

        Assert.Equal((2, 5), result);
        Assert.Equal(["expire", "complete"], repo.Calls);
        Assert.Equal(now, repo.ExpireNow);
        Assert.Equal(now, repo.CompleteNow);
        Assert.Equal(BookingRules.ExpiredHoldReason, repo.Reason); // Cùng lý do với dọn tại chỗ khi đặt sân.
    }

    [Fact]
    public void Runs_every_minute()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), BookingMaintenanceService.Interval);
    }

    private sealed class FakeRepo : IBookingMaintenanceRepository
    {
        public int Expired { get; init; }
        public int Completed { get; init; }
        public List<string> Calls { get; } = [];
        public DateTimeOffset? ExpireNow { get; private set; }
        public DateTimeOffset? CompleteNow { get; private set; }
        public string? Reason { get; private set; }

        public Task<int> CancelExpiredHoldsAsync(DateTimeOffset now, string reason, CancellationToken ct)
        {
            Calls.Add("expire"); ExpireNow = now; Reason = reason;
            return Task.FromResult(Expired);
        }

        public Task<int> CompletePlayedAsync(DateTimeOffset now, CancellationToken ct)
        {
            Calls.Add("complete"); CompleteNow = now;
            return Task.FromResult(Completed);
        }
    }
}
