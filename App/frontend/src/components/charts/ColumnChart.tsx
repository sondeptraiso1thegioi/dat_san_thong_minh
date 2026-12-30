import React, { useState } from 'react';
import { LayoutChangeEvent, Pressable, StyleSheet, Text, View } from 'react-native';
import { colors } from '../../constants/theme';

export interface ColumnDatum {
  key: string;
  value: number;
  /** Nhãn dưới trục (ví dụ "28/11", "18h"). */
  label: string;
  /** Câu đọc cho trình đọc màn hình. */
  accessibilityLabel: string;
}

const AXIS_WIDTH = 44;
const PLOT_HEIGHT = 170;
const GRID = '#EEF0EA';

/** Bước chia trục tròn: 1, 2, 2,5, 5 × 10^k. */
function niceStep(raw: number): number {
  const power = 10 ** Math.floor(Math.log10(raw));
  const fraction = raw / power;
  const nice = fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 2.5 ? 2.5 : fraction <= 5 ? 5 : 10;
  return nice * power;
}

/**
 * Biểu đồ cột một dãy số liệu (không cần chú giải: tiêu đề thẻ đã nói cột là gì).
 * Cột ≤ 24px, đầu cột bo 4px, cách nhau 2px, lưới mảnh; chạm (hoặc rê chuột trên web) để xem số liệu ở phần đọc phía trên.
 */
export default function ColumnChart({ data, formatTick, renderReadout, emptyText, hint, integerTicks = false }: {
  data: ColumnDatum[];
  formatTick: (value: number) => string;
  renderReadout: (index: number) => React.ReactNode;
  emptyText: string;
  hint: string;
  /** Trục đếm (lượt, giờ): bước chia là số nguyên. */
  integerTicks?: boolean;
}) {
  const [width, setWidth] = useState(0);
  const [active, setActive] = useState<number | null>(null);
  const max = Math.max(0, ...data.map(d => d.value));
  const step = max > 0 ? (integerTicks ? Math.max(1, Math.ceil(niceStep(max / 3))) : niceStep(max / 3)) : 1;
  const top = max > 0 ? Math.ceil(max / step) * step : 0;
  const ticks = max > 0 ? Array.from({ length: Math.round(top / step) + 1 }, (_, i) => i * step) : [0];
  const plotWidth = Math.max(0, width - AXIS_WIDTH);
  const slot = data.length > 0 ? plotWidth / data.length : 0;
  const barWidth = Math.max(2, Math.min(24, slot - 2));
  const radius = barWidth >= 8 ? 4 : barWidth / 2;
  const labelEvery = data.length <= 8 ? 1 : Math.ceil(data.length / 6);

  return (
    <View onLayout={(e: LayoutChangeEvent) => setWidth(e.nativeEvent.layout.width)}>
      <View style={styles.readout}>
        {active !== null && data[active] ? renderReadout(active) : <Text style={styles.hint}>{max > 0 ? hint : emptyText}</Text>}
      </View>
      <View style={{ height: PLOT_HEIGHT }}>
        {ticks.map(t => (
          <View key={t} style={[styles.gridLine, { top: top > 0 ? PLOT_HEIGHT - (t / top) * PLOT_HEIGHT : PLOT_HEIGHT }]}>
            <Text style={styles.tick}>{formatTick(t)}</Text>
          </View>
        ))}
        {width > 0 && data.map((d, i) => {
          const h = top > 0 ? (d.value / top) * PLOT_HEIGHT : 0;
          return (
            <Pressable key={d.key} accessibilityRole="button" accessibilityLabel={d.accessibilityLabel}
              // Luôn chọn (không đảo): trên web, rê chuột đã chọn cột trước khi bấm.
              onPress={() => setActive(i)} onHoverIn={() => setActive(i)}
              style={[styles.hit, { left: AXIS_WIDTH + i * slot, width: slot }]}>
              {h > 0 && (
                <View style={{
                  width: barWidth, height: Math.max(2, h), backgroundColor: colors.green,
                  opacity: active !== null && active !== i ? 0.35 : 1, borderTopLeftRadius: radius, borderTopRightRadius: radius,
                }} />
              )}
            </Pressable>
          );
        })}
      </View>
      <View style={[styles.xAxis, { marginLeft: AXIS_WIDTH }]}>
        {width > 0 && data.map((d, i) => (i % labelEvery === 0 || i === data.length - 1) && (
          <Text key={d.key} style={[styles.xLabel, { left: i * slot + slot / 2 - 20 }]}>{d.label}</Text>
        ))}
      </View>
    </View>
  );
}

export const chartText = StyleSheet.create({
  day: { color: colors.muted, fontSize: 12, fontWeight: '700' },
  value: { color: colors.ink, fontSize: 20, fontWeight: '800', marginTop: 1 },
  sub: { color: colors.muted, fontSize: 12, marginTop: 1 },
});

const styles = StyleSheet.create({
  readout: { minHeight: 56, justifyContent: 'center', marginBottom: 16 },
  hint: { color: colors.muted, fontSize: 12 },
  gridLine: { position: 'absolute', left: AXIS_WIDTH, right: 0, height: 1, backgroundColor: GRID },
  tick: { position: 'absolute', left: -AXIS_WIDTH, width: AXIS_WIDTH - 8, top: -7, textAlign: 'right', color: colors.muted, fontSize: 10 },
  hit: { position: 'absolute', top: 0, bottom: 0, alignItems: 'center', justifyContent: 'flex-end' },
  xAxis: { height: 18, marginTop: 4 },
  xLabel: { position: 'absolute', width: 40, textAlign: 'center', color: colors.muted, fontSize: 10 },
});
