namespace DatSan.Api.Models;

// Maps existing dbo.vip_plans (gói VIP admin bán cho chủ sân).
public sealed class VipPlan
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public int DurationDays { get; set; }
    public long Price { get; set; }
    public bool IsActive { get; set; }
}
