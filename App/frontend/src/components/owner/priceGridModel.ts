import { sportLabels } from '../../constants/sports';
import { OwnerPrice } from '../../types/owner';
import { Sport } from '../../types/player';

/**
 * Bảng giá dạng lưới "chọn ghế": mỗi môn có vài mức giá (như loại ghế), mỗi ô (ngày, giờ) được tô bằng một mức.
 * Khi gửi API, các giờ liền nhau cùng giá trong một ngày được gộp thành một dòng price_rules (không bao giờ chồng giờ).
 */
export interface PriceTier {
  key: string;
  name: string;
  price: number | null;
  /** Chỉ số màu trong TIER_COLORS. */
  color: number;
}

export interface SportPricing {
  tiers: PriceTier[];
  /** `${weekday}-${hour}` → key của mức giá; ô không có = không mở bán. */
  cells: Record<string, string>;
}

export type PricingState = Partial<Record<Sport, SportPricing>>;

/** Thứ tự cột: T2 → CN (weekday 0 = Chủ nhật như backend). */
export const GRID_DAYS = [1, 2, 3, 4, 5, 6, 0];
export const DAY_SHORT = ['CN', 'T2', 'T3', 'T4', 'T5', 'T6', 'T7'];
export const dayLong = (d: number) => (d === 0 ? 'Chủ nhật' : `Thứ ${d + 1}`);
export const MAX_TIERS = 5;

/** Nền ô (nhạt) và viền/chấm màu (đậm) của từng mức; chữ luôn màu mực để đủ tương phản. */
export const TIER_COLORS = [
  { fill: '#DDF0DF', stroke: '#3E8E5B' },
  { fill: '#FFE6B3', stroke: '#C98A12' },
  { fill: '#DCE7FF', stroke: '#3B6FD8' },
  { fill: '#F8D9EA', stroke: '#C2508B' },
  { fill: '#E7E0F9', stroke: '#7B5CC9' },
] as const;

export const cellKey = (day: number, hour: number) => `${day}-${hour}`;

let counter = 0;
export const tierKey = () => `t${Date.now().toString(36)}${(counter++).toString(36)}`;

/** Các giờ bắt đầu nằm trọn trong giờ mở cửa (open 06:30 → bắt đầu từ 7h; close 22:00 → giờ cuối 21h). */
export function gridHours(openMinutes: number, closeMinutes: number): number[] {
  const first = Math.ceil(openMinutes / 60);
  const last = Math.floor(closeMinutes / 60) - 1;
  return last < first ? [] : Array.from({ length: last - first + 1 }, (_, i) => first + i);
}

export function nextFreeColor(tiers: PriceTier[]): number {
  for (let i = 0; i < TIER_COLORS.length; i++) if (!tiers.some(t => t.color === i)) return i;
  return tiers.length % TIER_COLORS.length;
}

/** Từ price_rules đã lưu: mỗi giá khác nhau của một môn thành một mức (rẻ → đắt). */
export function pricingFromPrices(prices: OwnerPrice[]): PricingState {
  const state: PricingState = {};
  const bySport = new Map<Sport, OwnerPrice[]>();
  for (const p of prices) bySport.set(p.sport, [...(bySport.get(p.sport) ?? []), p]);
  for (const [sport, rows] of bySport) {
    const distinct = [...new Set(rows.map(r => r.pricePerHour))].sort((a, b) => a - b);
    const tiers: PriceTier[] = distinct.map((price, i) => ({
      key: tierKey(), name: distinct.length === 1 ? 'Giá chung' : `Mức ${i + 1}`, price, color: i % TIER_COLORS.length,
    }));
    const cells: Record<string, string> = {};
    for (const r of rows) {
      const tier = tiers[distinct.indexOf(r.pricePerHour)]!;
      for (let h = r.startHour; h < r.endHour; h++) cells[cellKey(r.weekday, h)] = tier.key;
    }
    state[sport] = { tiers, cells };
  }
  return state;
}

/** Gộp giờ liền nhau cùng giá thành dòng price_rules; chỉ lấy ô trong giờ mở cửa và mức đã có giá. */
export function pricesFromPricing(state: PricingState, activeSports: Sport[], hours: number[]): OwnerPrice[] {
  const result: OwnerPrice[] = [];
  for (const sport of activeSports) {
    const pricing = state[sport];
    if (!pricing) continue;
    const priceOf = new Map(pricing.tiers.map(t => [t.key, t.price]));
    for (const weekday of GRID_DAYS) {
      let run: OwnerPrice | null = null;
      for (const hour of hours) {
        const tier = pricing.cells[cellKey(weekday, hour)];
        const price = tier ? priceOf.get(tier) ?? null : null;
        if (run && price !== null && run.pricePerHour === price && run.endHour === hour) {
          run.endHour = hour + 1;
          continue;
        }
        if (run) result.push(run);
        run = price === null ? null : { sport, weekday, startHour: hour, endHour: hour + 1, pricePerHour: price };
      }
      if (run) result.push(run);
    }
  }
  return result;
}

/** Số ô đã tô nhưng nằm ngoài giờ mở cửa hiện tại (sẽ bị bỏ khi lưu). */
export function cellsOutside(pricing: SportPricing | undefined, hours: number[]): number {
  if (!pricing) return 0;
  return Object.keys(pricing.cells).filter(k => !hours.includes(Number(k.split('-')[1]))).length;
}

/** Mẫu: T2–T6 giờ thường + cao điểm 17–21h, T7–CN giá cuối tuần cả ngày. Giá để trống cho chủ sân nhập. */
export function templatePricing(hours: number[]): SportPricing {
  const normal: PriceTier = { key: tierKey(), name: 'Giờ thường', price: null, color: 0 };
  const peak: PriceTier = { key: tierKey(), name: 'Cao điểm', price: null, color: 1 };
  const weekend: PriceTier = { key: tierKey(), name: 'Cuối tuần', price: null, color: 2 };
  const cells: Record<string, string> = {};
  for (const day of GRID_DAYS)
    for (const hour of hours)
      cells[cellKey(day, hour)] = day === 0 || day === 6 ? weekend.key : hour >= 17 && hour < 21 ? peak.key : normal.key;
  const used = new Set(Object.values(cells));
  return { tiers: [normal, peak, weekend].filter(t => used.has(t.key)), cells };
}

/** Kiểm tra giống backend; trả câu báo lỗi đầu tiên hoặc null. */
export function validatePricing(state: PricingState, activeSports: Sport[], hours: number[]): string | null {
  for (const sport of activeSports) {
    const label = sportLabels[sport];
    const pricing = state[sport];
    const painted = pricing ? Object.entries(pricing.cells).filter(([k]) => hours.includes(Number(k.split('-')[1]))) : [];
    if (!pricing || painted.length === 0) return `Môn ${label}: chưa tô ô giờ nào. Chọn một mức giá rồi chạm vào các ô để mở bán.`;
    const usedTiers = new Set(painted.map(([, t]) => t));
    for (const tier of pricing.tiers.filter(t => usedTiers.has(t.key))) {
      if (tier.price === null) return `Môn ${label}: nhập giá cho mức "${tier.name}".`;
      if (tier.price < 1000 || tier.price > 10_000_000) return `Môn ${label}: giá mức "${tier.name}" phải từ 1.000đ đến 10.000.000đ.`;
      if (tier.price % 1000 !== 0) return `Môn ${label}: giá mức "${tier.name}" phải là bội số của 1.000đ.`;
    }
  }
  return null;
}

/** "120.000" → "120k", "1.500.000" → "1,5tr" để vừa ô lưới. */
export function shortPrice(price: number | null): string {
  if (price === null) return '?';
  if (price >= 1_000_000) return `${(price / 1_000_000).toFixed(price % 1_000_000 === 0 ? 0 : 1).replace('.', ',')}tr`;
  return `${Math.round(price / 1000)}k`;
}
