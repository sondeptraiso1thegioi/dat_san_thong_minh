import React, { useEffect, useRef, useState } from 'react';
import { Platform, Pressable, StyleSheet, Text, TextInput, View } from 'react-native';
import { Ionicons } from '@expo/vector-icons';
import { colors } from '../../constants/theme';
import { webInputReset } from '../../constants/webStyles';
import { formatPrice } from '../../utils/format';
import { MoneyInput } from './FormControls';
import {
  DAY_SHORT, GRID_DAYS, MAX_TIERS, PriceTier, SportPricing, TIER_COLORS, cellKey, dayLong, nextFreeColor, shortPrice, tierKey,
} from './priceGridModel';

/** null = cục tẩy "Không mở bán". */
type Brush = string | null;

const hourLabel = (h: number) => `${String(h).padStart(2, '0')}:00`;

/** Chuột trên web: bấm giữ rồi kéo để tô nhiều ô. Màn cảm ứng: chỉ chạm từng ô để vuốt cuộn không tô nhầm. */
const mouseDrag = Platform.OS === 'web' && typeof window !== 'undefined' && !!window.matchMedia?.('(pointer: fine)').matches;

/**
 * Bảng giá kiểu chọn ghế: chọn một mức giá (như loại ghế) rồi chạm/kéo qua các ô ngày × giờ để tô.
 * Chạm tên ngày để tô cả cột, chạm giờ để tô cả hàng; chạm lại ô cùng mức để bỏ.
 */
export default function PriceGrid({ pricing, hours, onChange }: { pricing: SportPricing; hours: number[]; onChange: (next: SportPricing) => void }) {
  const [brush, setBrush] = useState<Brush>(pricing.tiers[0]?.key ?? null);
  const drag = useRef<{ value: Brush } | null>(null);
  const latest = useRef(pricing);
  latest.current = pricing;

  // Mức đang chọn bị xóa thì chuyển sang mức đầu tiên.
  useEffect(() => {
    if (brush !== null && !pricing.tiers.some(t => t.key === brush)) setBrush(pricing.tiers[0]?.key ?? null);
  }, [pricing.tiers, brush]);

  useEffect(() => {
    if (!mouseDrag) return;
    const stop = () => { drag.current = null; };
    window.addEventListener('mouseup', stop);
    return () => window.removeEventListener('mouseup', stop);
  }, []);

  const tierOf = (key: string | undefined) => pricing.tiers.find(t => t.key === key);
  const counts = new Map<string, number>();
  for (const day of GRID_DAYS) for (const h of hours) {
    const k = pricing.cells[cellKey(day, h)];
    if (k) counts.set(k, (counts.get(k) ?? 0) + 1);
  }
  const unsold = GRID_DAYS.length * hours.length - [...counts.values()].reduce((a, b) => a + b, 0);

  function paint(keys: string[], value: Brush) {
    const cells = { ...latest.current.cells };
    for (const k of keys) {
      if (value === null) delete cells[k];
      else cells[k] = value;
    }
    onChange({ ...latest.current, cells });
  }

  /** Chạm lại đúng mức đang chọn thì bỏ ô (như bỏ chọn ghế); nhóm ô thì bỏ khi cả nhóm đã cùng mức. */
  const toggleValue = (keys: string[]): Brush =>
    brush !== null && keys.every(k => latest.current.cells[k] === brush) ? null : brush;

  const setTier = (key: string, patch: Partial<PriceTier>) =>
    onChange({ ...pricing, tiers: pricing.tiers.map(t => (t.key === key ? { ...t, ...patch } : t)) });

  function addTier() {
    const tier: PriceTier = { key: tierKey(), name: `Mức ${pricing.tiers.length + 1}`, price: null, color: nextFreeColor(pricing.tiers) };
    onChange({ ...pricing, tiers: [...pricing.tiers, tier] });
    setBrush(tier.key);
  }

  function removeTier(key: string) {
    const cells = Object.fromEntries(Object.entries(pricing.cells).filter(([, v]) => v !== key));
    onChange({ tiers: pricing.tiers.filter(t => t.key !== key), cells });
  }

  const allKeys = GRID_DAYS.flatMap(d => hours.map(h => cellKey(d, h)));
  // Màn hẹp (điện thoại): ô nhập giá xuống dòng riêng để tên mức và số ô không bị cắt.
  const [narrow, setNarrow] = useState(false);

  return (
    <View style={styles.wrap} onLayout={e => setNarrow(e.nativeEvent.layout.width < 480)}>
      <Text style={styles.sectionLabel}>1. Mức giá <Text style={styles.muted}>(như loại ghế: mỗi mức một màu)</Text></Text>
      <View style={styles.tiers}>
        {pricing.tiers.map(tier => {
          const color = TIER_COLORS[tier.color % TIER_COLORS.length]!;
          const selected = brush === tier.key;
          const priceInput = (
            <View style={narrow ? styles.tierPriceNarrow : styles.tierPrice}>
              <MoneyInput value={tier.price} onChange={price => setTier(tier.key, { price })} placeholder="Giá / giờ"
                accessibilityLabel={`Giá mức ${tier.name}`} invalid={tier.price === null && (counts.get(tier.key) ?? 0) > 0} />
            </View>
          );
          return (
            <Pressable key={tier.key} accessibilityRole="radio" aria-checked={selected} accessibilityLabel={`Tô bằng mức ${tier.name}`}
              onPress={() => setBrush(tier.key)} style={[styles.tier, selected && { borderColor: color.stroke, backgroundColor: color.fill }]}>
              <View style={[styles.swatch, { backgroundColor: color.fill, borderColor: color.stroke }]}>
                {selected && <Ionicons name="brush" size={12} color={colors.ink} />}
              </View>
              <TextInput value={tier.name} onChangeText={name => setTier(tier.key, { name: name.slice(0, 24) })} maxLength={24}
                accessibilityLabel="Tên mức giá" style={[styles.tierName, webInputReset]} />
              {!narrow && priceInput}
              <Text style={styles.tierCount}>{counts.get(tier.key) ?? 0} ô</Text>
              <Pressable accessibilityRole="button" accessibilityLabel={`Xóa mức ${tier.name}`} hitSlop={6} onPress={() => removeTier(tier.key)} style={styles.iconButton}>
                <Ionicons name="trash-outline" size={16} color={colors.error} />
              </Pressable>
              {narrow && priceInput}
            </Pressable>
          );
        })}
        <View style={styles.tierActions}>
          <Pressable accessibilityRole="radio" aria-checked={brush === null} onPress={() => setBrush(null)}
            style={[styles.eraser, brush === null && styles.eraserOn]}>
            <Ionicons name="close-circle-outline" size={15} color={brush === null ? colors.white : colors.muted} />
            <Text style={[styles.eraserText, brush === null && styles.eraserTextOn]}>Không mở bán</Text>
          </Pressable>
          {pricing.tiers.length < MAX_TIERS && (
            <Pressable accessibilityRole="button" onPress={addTier} style={styles.add}>
              <Ionicons name="add-circle-outline" size={16} color={colors.green} />
              <Text style={styles.addText}>Thêm mức giá</Text>
            </Pressable>
          )}
        </View>
      </View>

      <View style={styles.rowBetween}>
        <Text style={styles.sectionLabel}>2. Tô các khung giờ</Text>
        <View style={styles.row}>
          <Pressable accessibilityRole="button" onPress={() => paint(allKeys, brush)} style={styles.smallButton}>
            <Text style={styles.smallButtonText}>Tô cả bảng</Text>
          </Pressable>
          <Pressable accessibilityRole="button" onPress={() => paint(allKeys, null)} style={styles.smallButton}>
            <Text style={styles.smallButtonText}>Xóa hết</Text>
          </Pressable>
        </View>
      </View>
      <Text style={styles.hint}>
        Chạm ô để tô bằng mức đang chọn, chạm lại để bỏ. Chạm tên ngày hoặc giờ để tô cả cột/hàng{mouseDrag ? ', hoặc giữ chuột rồi kéo qua nhiều ô' : ''}.
      </Text>

      <View style={styles.grid} accessibilityLabel="Lưới giá theo ngày và giờ">
        <View style={styles.gridRow}>
          <View style={styles.corner} />
          {GRID_DAYS.map(day => {
            const keys = hours.map(h => cellKey(day, h));
            return (
              <Pressable key={day} accessibilityRole="button" accessibilityLabel={`Tô cả ${dayLong(day)}`} onPress={() => paint(keys, toggleValue(keys))}
                style={[styles.dayHead, (day === 0 || day === 6) && styles.weekend]}>
                <Text style={styles.dayHeadText}>{DAY_SHORT[day]}</Text>
              </Pressable>
            );
          })}
        </View>
        {hours.map(hour => {
          const rowKeys = GRID_DAYS.map(d => cellKey(d, hour));
          return (
            <View key={hour} style={styles.gridRow}>
              <Pressable accessibilityRole="button" accessibilityLabel={`Tô cả hàng ${hourLabel(hour)}`} onPress={() => paint(rowKeys, toggleValue(rowKeys))} style={styles.hourHead}>
                <Text style={styles.hourText}>{hourLabel(hour)}</Text>
              </Pressable>
              {GRID_DAYS.map(day => {
                const key = cellKey(day, hour);
                const tier = tierOf(pricing.cells[key]);
                const color = tier ? TIER_COLORS[tier.color % TIER_COLORS.length]! : null;
                const label = `${dayLong(day)} ${hourLabel(hour)}–${hourLabel(hour + 1)}: ${tier ? `${tier.name}${tier.price !== null ? ` ${formatPrice(tier.price)}` : ''}` : 'không mở bán'}`;
                // delayPressIn 0: react-native-web mặc định trễ 50 ms nên bấm nhanh hoặc kéo ngay sẽ không nhận.
                const handlers = mouseDrag
                  ? {
                      delayPressIn: 0,
                      onPressIn: () => { const value = toggleValue([key]); drag.current = { value }; paint([key], value); },
                      onHoverIn: () => { if (drag.current) paint([key], drag.current.value); },
                    }
                  : { onPress: () => paint([key], toggleValue([key])) };
                return (
                  <Pressable key={key} accessibilityRole="button" accessibilityLabel={label} {...handlers}
                    style={[styles.cell, color ? { backgroundColor: color.fill, borderColor: color.stroke } : styles.cellEmpty]}>
                    <Text style={[styles.cellText, !tier && styles.cellTextEmpty]} numberOfLines={1}>{tier ? shortPrice(tier.price) : '–'}</Text>
                  </Pressable>
                );
              })}
            </View>
          );
        })}
      </View>
      <Text style={styles.hint}>{unsold > 0 ? `${unsold} ô để trống: khung giờ đó không mở bán.` : 'Đã mở bán toàn bộ khung giờ.'}</Text>
    </View>
  );
}

/** Lưới chỉ xem (dùng ở bước Xem lại). */
export function PriceGridPreview({ pricing, hours }: { pricing: SportPricing; hours: number[] }) {
  const tierOf = (key: string | undefined) => pricing.tiers.find(t => t.key === key);
  return (
    <View style={styles.wrap}>
      <View style={styles.legend}>
        {pricing.tiers.map(t => {
          const color = TIER_COLORS[t.color % TIER_COLORS.length]!;
          return (
            <View key={t.key} style={styles.legendItem}>
              <View style={[styles.legendDot, { backgroundColor: color.fill, borderColor: color.stroke }]} />
              <Text style={styles.legendText}>{t.name}: {t.price !== null ? `${formatPrice(t.price)}/giờ` : 'chưa có giá'}</Text>
            </View>
          );
        })}
      </View>
      <View style={styles.grid}>
        <View style={styles.gridRow}>
          <View style={styles.corner} />
          {GRID_DAYS.map(day => <View key={day} style={[styles.dayHead, (day === 0 || day === 6) && styles.weekend]}><Text style={styles.dayHeadText}>{DAY_SHORT[day]}</Text></View>)}
        </View>
        {hours.map(hour => (
          <View key={hour} style={styles.gridRow}>
            <View style={styles.hourHead}><Text style={styles.hourText}>{hourLabel(hour)}</Text></View>
            {GRID_DAYS.map(day => {
              const tier = tierOf(pricing.cells[cellKey(day, hour)]);
              const color = tier ? TIER_COLORS[tier.color % TIER_COLORS.length]! : null;
              return (
                <View key={day} style={[styles.cell, styles.cellSmall, color ? { backgroundColor: color.fill, borderColor: color.stroke } : styles.cellEmpty]}>
                  <Text style={[styles.cellText, !tier && styles.cellTextEmpty]} numberOfLines={1}>{tier ? shortPrice(tier.price) : '–'}</Text>
                </View>
              );
            })}
          </View>
        ))}
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  wrap: { gap: 10 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 6 },
  rowBetween: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 8, flexWrap: 'wrap', marginTop: 4 },
  sectionLabel: { color: colors.ink, fontSize: 13, fontWeight: '800' },
  muted: { color: colors.muted, fontWeight: '500' },
  hint: { color: colors.muted, fontSize: 12, lineHeight: 18 },
  tiers: { gap: 8 },
  tier: { flexDirection: 'row', flexWrap: 'wrap', alignItems: 'center', gap: 8, borderWidth: 2, borderColor: '#E8EAE1', borderRadius: 12, paddingHorizontal: 10, paddingVertical: 6, backgroundColor: colors.white },
  swatch: { width: 26, height: 26, borderRadius: 7, borderWidth: 2, alignItems: 'center', justifyContent: 'center' },
  tierName: { flex: 1, minWidth: 60, color: colors.ink, fontSize: 14, fontWeight: '700', paddingVertical: 6 },
  tierPrice: { width: 150 },
  tierPriceNarrow: { flexBasis: '100%', paddingLeft: 34 },
  tierCount: { color: colors.muted, fontSize: 11, minWidth: 34, textAlign: 'right' },
  iconButton: { padding: 4 },
  tierActions: { flexDirection: 'row', alignItems: 'center', gap: 8, flexWrap: 'wrap' },
  eraser: { flexDirection: 'row', alignItems: 'center', gap: 6, borderWidth: 1, borderColor: colors.line, borderStyle: 'dashed', borderRadius: 999, paddingHorizontal: 12, paddingVertical: 7 },
  eraserOn: { backgroundColor: colors.ink, borderColor: colors.ink, borderStyle: 'solid' },
  eraserText: { color: colors.muted, fontSize: 12, fontWeight: '700' },
  eraserTextOn: { color: colors.white },
  add: { flexDirection: 'row', alignItems: 'center', gap: 5, paddingVertical: 7, paddingHorizontal: 6 },
  addText: { color: colors.green, fontSize: 13, fontWeight: '700' },
  smallButton: { borderWidth: 1, borderColor: colors.line, borderRadius: 8, paddingHorizontal: 10, paddingVertical: 6, backgroundColor: colors.white },
  smallButtonText: { color: colors.ink, fontSize: 12, fontWeight: '700' },
  grid: { gap: 3, userSelect: 'none' } as object,
  gridRow: { flexDirection: 'row', gap: 3 },
  corner: { width: 46 },
  dayHead: { flex: 1, minWidth: 0, alignItems: 'center', justifyContent: 'center', paddingVertical: 6, borderRadius: 6, backgroundColor: '#F0F2EA' },
  weekend: { backgroundColor: '#E8EEF9' },
  dayHeadText: { color: colors.ink, fontSize: 12, fontWeight: '800' },
  hourHead: { width: 46, justifyContent: 'center' },
  hourText: { color: colors.muted, fontSize: 11, fontWeight: '700' },
  cell: { flex: 1, minWidth: 0, height: 32, borderRadius: 6, borderWidth: 1.5, alignItems: 'center', justifyContent: 'center' },
  cellSmall: { height: 24 },
  cellEmpty: { backgroundColor: '#FAFAF6', borderColor: '#DCE0D5', borderStyle: 'dashed' },
  cellText: { color: colors.ink, fontSize: 11, fontWeight: '700' },
  cellTextEmpty: { color: '#B9BDB2', fontWeight: '400' },
  legend: { flexDirection: 'row', flexWrap: 'wrap', gap: 10 },
  legendItem: { flexDirection: 'row', alignItems: 'center', gap: 6 },
  legendDot: { width: 14, height: 14, borderRadius: 4, borderWidth: 1.5 },
  legendText: { color: colors.ink, fontSize: 12 },
});
