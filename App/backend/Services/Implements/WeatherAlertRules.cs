using System.Globalization;
using DatSan.Api.Recommendation;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Utils;

namespace DatSan.Api.Services.Implements;

/// <summary>Luật cảnh báo thời tiết và đổi sân (hàm thuần, có test riêng).</summary>
public static class WeatherAlertRules
{
    public static readonly string[] Sheltered = ["indoor", "covered"];

    /// <summary>Điều kiện xấu với sân ngoài trời: mưa, nắng nóng/UV cao, gió mạnh.</summary>
    public static bool IsBad(WeatherCondition condition) =>
        condition is WeatherCondition.Rain or WeatherCondition.Hot or WeatherCondition.Windy;

    /// <summary>Điều kiện nặng nhất trong các giờ chơi: mưa > gió > nóng > đẹp > không rõ.</summary>
    public static WeatherCondition Worst(IEnumerable<WeatherCondition> conditions) =>
        conditions.DefaultIfEmpty(WeatherCondition.Unknown).MaxBy(Severity);

    private static int Severity(WeatherCondition c) => c switch
    {
        WeatherCondition.Rain => 4, WeatherCondition.Windy => 3, WeatherCondition.Hot => 2, WeatherCondition.Nice => 1, _ => 0,
    };

    /// <summary>Giá trị cấu hình SimulateCondition; Unknown nghĩa là không giả lập.</summary>
    public static WeatherCondition ParseSimulated(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "rain" => WeatherCondition.Rain, "hot" => WeatherCondition.Hot, "windy" => WeatherCondition.Windy,
        "nice" => WeatherCondition.Nice, _ => WeatherCondition.Unknown,
    };

    /// <summary>Các giờ tròn mà đơn chiếm, dùng để tra dự báo theo giờ.</summary>
    public static IReadOnlyList<DateTimeOffset> Hours(DateTimeOffset start, DateTimeOffset end)
    {
        var list = new List<DateTimeOffset>();
        for (var h = start; h < end && list.Count < 12; h = h.AddHours(1)) list.Add(h);
        return list.Count == 0 ? [start] : list;
    }

    public static bool CanSwitchTo(long currentId, long currentVenueId, string currentSport,
        long targetId, long targetVenueId, string targetSport, string targetEnvironment) =>
        targetId != currentId && targetVenueId == currentVenueId && targetSport == currentSport
        && Sheltered.Contains(targetEnvironment);

    /// <summary>Sân đổi được: cùng cụm và môn (đã lọc sẵn), có mái che hoặc trong nhà, còn trống; trong nhà xếp trước.</summary>
    public static IReadOnlyList<CourtChoice> Alternatives(IEnumerable<CourtChoice> courts, IReadOnlySet<long> busy, long currentCourtId) =>
        courts.Where(c => c.Id != currentCourtId && Sheltered.Contains(c.Environment) && !busy.Contains(c.Id))
            .OrderBy(c => Array.IndexOf(Sheltered, c.Environment)).ThenBy(c => c.Name, StringComparer.Ordinal)
            .ToList();

    public static string ConditionCode(WeatherCondition c) => c switch
    {
        WeatherCondition.Rain => "rain", WeatherCondition.Hot => "hot", WeatherCondition.Windy => "windy",
        WeatherCondition.Nice => "nice", _ => "unknown",
    };

    public static string Title(WeatherCondition c) => c switch
    {
        WeatherCondition.Rain => "Dự báo mưa vào giờ bạn chơi",
        WeatherCondition.Hot => "Nắng nóng vào giờ bạn chơi",
        WeatherCondition.Windy => "Gió mạnh vào giờ bạn chơi",
        WeatherCondition.Nice => "Thời tiết thuận lợi",
        _ => "Chưa có dự báo thời tiết",
    };

    public static string When(DateTimeOffset start)
    {
        var local = VietnamTime.ToLocal(start);
        return $"{local:HH:mm} {KeywordQueryParser.WeekdayName(local.DayOfWeek)} {local.ToString("dd/MM", CultureInfo.InvariantCulture)}";
    }

    /// <summary>Số liệu ngắn: "Khả năng mưa 80%", "Nhiệt độ khoảng 36°C, UV 10"...</summary>
    public static string Detail(WeatherCondition c, HourlyForecast? f) => c switch
    {
        WeatherCondition.Rain => f?.RainProb is double r ? $"Khả năng mưa {r:0}%" : "Dự báo có mưa",
        WeatherCondition.Hot => f?.TempC is double t ? $"Nhiệt độ khoảng {t:0}°C" + (f.UvIndex is double u ? $", UV {u:0}" : "") : "Dự báo nắng nóng",
        WeatherCondition.Windy => f?.WindKmh is double w ? $"Gió khoảng {w:0} km/h" : "Dự báo gió mạnh",
        WeatherCondition.Nice => "Trời đẹp",
        _ => "Chưa lấy được dự báo",
    };

    public static string Message(WeatherCondition c, HourlyForecast? f, AlertBooking b, int options, bool simulated)
    {
        var text = $"{Detail(c, f)} lúc {When(b.StartAt)} tại {b.VenueName}.";
        if (IsBad(c))
            text += options > 0
                ? $" Sân {b.CourtName} của bạn ở ngoài trời; bạn có thể đổi miễn phí sang sân có mái che hoặc trong nhà cùng cụm, giữ nguyên giá."
                : $" Sân {b.CourtName} của bạn ở ngoài trời và hiện cụm sân không còn sân có mái che/trong nhà trống khung giờ này.";
        else if (c == WeatherCondition.Nice)
            text += " Sân ngoài trời chơi thoải mái.";
        return simulated ? text + " (Thời tiết đang giả lập để demo.)" : text;
    }
}
