using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

// Cổng thanh toán GIẢ LẬP cho Sun Sport, cùng luồng với Cinema PaymentGateway:
//   1. Backend gọi POST /api/MockGateway/create-bill (có chữ ký HMAC) → cổng trả billId + ảnh QR.
//   2. App bấm "Giả lập khách đã quét QR" → POST /api/MockGateway/user-pay.
//   3. Cổng ký kết quả và callback về backend (PaymentGateway:CallbackUrl).
// Khác Cinema: cổng tự lưu hóa đơn nên app không tự gửi số tiền; chữ ký có cả mã kết quả để giả lập thất bại.
// Không xử lý tiền thật; hóa đơn chỉ nằm trong bộ nhớ, khởi động lại cổng là mất.

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true).AddEnvironmentVariables();
var secretKey = builder.Configuration["PaymentGateway:SecretKey"] ?? "";
var callbackUrl = builder.Configuration["PaymentGateway:CallbackUrl"] ?? "http://localhost:5100/api/payments/callback";
if (secretKey.Length < 16)
    throw new InvalidOperationException("Chưa có PaymentGateway:SecretKey. Chạy scripts/setup-local.ps1 để tạo khóa dùng chung với backend.");

builder.Services.AddHttpClient("callback", client => client.Timeout = TimeSpan.FromSeconds(10));
// App web gọi thẳng user-pay từ trình duyệt (giống Cinema), nên cho phép mọi origin; cổng chỉ dùng khi phát triển.
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
app.UseCors();
var bills = new ConcurrentDictionary<string, Bill>(StringComparer.Ordinal); // theo orderId

app.MapGet("/", () => Results.Ok(new { name = "Sun Sport mock payment gateway", callbackUrl }));

app.MapPost("/api/MockGateway/create-bill", (CreateBillRequest request) =>
{
    if (string.IsNullOrWhiteSpace(request.OrderId) || request.Amount <= 0)
        return Results.BadRequest(new { message = "Thiếu orderId hoặc số tiền." });
    if (!Hmac.Verify(Hmac.CreateBillData(request.OrderId, request.Amount), request.Signature, secretKey))
        return Results.BadRequest(new { message = "Chữ ký từ backend không hợp lệ." });

    // Backend gọi lại cùng orderId (người chơi bấm Thanh toán lần nữa) thì trả lại hóa đơn cũ.
    var bill = bills.AddOrUpdate(request.OrderId,
        _ => Bill.Create(request.OrderId, request.Amount, request.OrderInfo),
        (_, existing) => existing.Amount == request.Amount && existing.Status == "pending"
            ? existing : Bill.Create(request.OrderId, request.Amount, request.OrderInfo));
    app.Logger.LogInformation("[GATEWAY] Tạo hóa đơn {BillId} cho {OrderId}: {Amount} VND", bill.BillId, bill.OrderId, bill.Amount);
    return Results.Ok(new { billId = bill.BillId, qrUrl = bill.QrUrl, amount = bill.Amount });
});

app.MapPost("/api/MockGateway/user-pay", async (UserPayRequest request, IHttpClientFactory httpFactory) =>
{
    var bill = bills.Values.FirstOrDefault(b => b.BillId == request.BillId);
    if (bill is null) return Results.NotFound(new { message = "Không tìm thấy hóa đơn. Hãy bấm Thanh toán lại để tạo hóa đơn mới." });
    if (bill.Status != "pending") return Results.Conflict(new { message = "Hóa đơn này đã được xử lý." });

    var responseCode = request.Success ? "00" : "24"; // 24: khách hủy / thanh toán không thành công (theo mã VNPay).
    var payload = new
    {
        orderId = bill.OrderId, amount = bill.Amount, billId = bill.BillId, responseCode,
        signature = Hmac.Sign(Hmac.CallbackData(bill.OrderId, bill.Amount, bill.BillId, responseCode), secretKey),
    };
    HttpResponseMessage response;
    try
    {
        response = await httpFactory.CreateClient("callback").PostAsJsonAsync(callbackUrl, payload);
    }
    catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
    {
        app.Logger.LogWarning("[GATEWAY] Không gọi được backend {Url}: {Message}", callbackUrl, error.Message);
        return Results.Json(new { message = "Cổng không gọi được backend. Kiểm tra backend đang chạy." }, statusCode: 502);
    }
    var body = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode)
    {
        app.Logger.LogWarning("[GATEWAY] Backend từ chối callback {OrderId}: {Status} {Body}", bill.OrderId, (int)response.StatusCode, body);
        return Results.Json(new { message = "Backend từ chối kết quả thanh toán.", backend = body }, statusCode: 502);
    }
    bill.Status = request.Success ? "paid" : "failed";
    app.Logger.LogInformation("[GATEWAY] Callback {OrderId} mã {Code}: {Body}", bill.OrderId, responseCode, body);
    return Results.Ok(new { message = request.Success ? "Cổng đã xác nhận thanh toán." : "Cổng đã báo thanh toán thất bại.", responseCode });
});

app.Run();

sealed record CreateBillRequest(string OrderId, long Amount, string? OrderInfo, string? Signature);
sealed record UserPayRequest(string BillId, bool Success = true);

sealed class Bill
{
    public required string BillId { get; init; }
    public required string OrderId { get; init; }
    public required long Amount { get; init; }
    public string? OrderInfo { get; init; }
    public required string QrUrl { get; init; }
    public string Status { get; set; } = "pending";

    public static Bill Create(string orderId, long amount, string? orderInfo)
    {
        var billId = $"BILL_{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        // Giống Cinema: ảnh QR lấy từ api.qrserver.com (cần Internet); nội dung chỉ để minh họa.
        var data = Uri.EscapeDataString($"SUNSPORT|{billId}|{amount}");
        return new Bill { BillId = billId, OrderId = orderId, Amount = amount, OrderInfo = orderInfo,
            QrUrl = $"https://api.qrserver.com/v1/create-qr-code/?size=240x240&data={data}" };
    }
}

// Phải trùng với backend/Utils/PaymentSecurity.cs.
static class Hmac
{
    public static string Sign(string rawData, string secretKey)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secretKey));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(rawData))).ToLowerInvariant();
    }

    public static bool Verify(string rawData, string? signature, string secretKey) =>
        !string.IsNullOrWhiteSpace(signature) && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Sign(rawData, secretKey)), Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant()));

    public static string CreateBillData(string orderId, long amount) =>
        string.Create(CultureInfo.InvariantCulture, $"orderId={orderId}&amount={amount}");

    public static string CallbackData(string orderId, long amount, string billId, string responseCode) =>
        string.Create(CultureInfo.InvariantCulture, $"orderId={orderId}&amount={amount}&billId={billId}&responseCode={responseCode}");
}
