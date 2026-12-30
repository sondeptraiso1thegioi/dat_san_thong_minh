import React, { useCallback, useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Pressable, RefreshControl, ScrollView, StyleSheet, Text, useWindowDimensions, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { useFocusEffect } from '@react-navigation/native';
import ColumnChart, { chartText } from '../../components/charts/ColumnChart';
import SportIcon from '../../components/SportIcon';
import { WIDE_LAYOUT } from '../../components/AppTabBar';
import { colors } from '../../constants/theme';
import { sportLabels } from '../../constants/sports';
import { adminStatsService } from '../../services/adminStatsService';
import { AdminStats } from '../../types/adminStats';
import { formatIsoDay, formatIsoShort, formatPrice, todayIso } from '../../utils/format';
import { Range, rangeDates, rangeLabels } from '../Owner/OwnerRevenueScreen';

const pad = (h: number) => String(h).padStart(2, '0');

/** Thống kê lưu lượng đặt sân (F13): theo ngày, khung giờ, cụm sân, môn. */
export default function AdminStatsScreen() {
  const { width } = useWindowDimensions();
  const wide = width >= WIDE_LAYOUT;
  const [range, setRange] = useState<Range>('30d');
  const [stats, setStats] = useState<AdminStats | null>(null);
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const today = todayIso();

  const load = useCallback(async () => {
    setError(null);
    try {
      const { from, to } = rangeDates(range, todayIso());
      setStats(await adminStatsService.getTraffic(from, to));
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa tải được thống kê.');
    } finally {
      setLoading(false);
    }
  }, [range]);

  useEffect(() => { setLoading(true); void load(); }, [load]);
  const firstFocus = useRef(true);
  useFocusEffect(useCallback(() => {
    if (firstFocus.current) { firstFocus.current = false; return; }
    void load();
  }, [load]));

  const t = stats?.totals;
  const peak = stats ? peakWindow(stats.hours) : null;
  const maxVenue = Math.max(1, ...(stats?.venues.map(v => v.bookings) ?? [1]));
  const sportTotal = Math.max(1, stats?.sports.reduce((sum, s) => sum + s.bookings, 0) ?? 1);

  return (
    <SafeAreaView style={styles.safe} edges={wide ? [] : ['top']}>
      <ScrollView
        contentContainerStyle={[styles.scroll, wide && styles.scrollWide]}
        refreshControl={<RefreshControl refreshing={refreshing} onRefresh={async () => { setRefreshing(true); await load(); setRefreshing(false); }} tintColor={colors.green} />}
      >
        <View style={styles.page}>
          <Text style={styles.kicker}>QUẢN TRỊ VIÊN</Text>
          <Text accessibilityRole="header" style={styles.title}>Thống kê</Text>

          <View style={styles.filters}>
            <View style={styles.segment}>
              {(Object.keys(rangeLabels) as Range[]).map(r => (
                <Pressable key={r} accessibilityRole="tab" accessibilityState={{ selected: range === r }} onPress={() => setRange(r)}
                  style={[styles.segmentItem, range === r && styles.segmentOn]}>
                  <Text style={[styles.segmentText, range === r && styles.segmentTextOn]}>{rangeLabels[r]}</Text>
                </Pressable>
              ))}
            </View>
            {loading && stats && <ActivityIndicator size="small" color={colors.green} />}
          </View>

          {loading && !stats && <View style={styles.center}><ActivityIndicator color={colors.green} /></View>}
          {error && !stats && (
            <View style={styles.center}>
              <Text style={styles.errorText}>{error}</Text>
              <Pressable accessibilityRole="button" onPress={() => { setLoading(true); void load(); }} style={styles.primary}><Text style={styles.primaryText}>Thử lại</Text></Pressable>
            </View>
          )}

          {stats && t && (
            <>
              <Text style={styles.period}>
                Từ {formatIsoShort(stats.from)} đến {formatIsoShort(stats.to)} · lượt đặt tính theo giờ chơi, tiền tính theo ngày thanh toán
              </Text>

              <View style={[styles.tiles, wide && styles.tilesWide]}>
                <View style={[styles.hero, wide && styles.heroWide]}>
                  <Text style={styles.heroLabel}>Lượt đặt đã thanh toán</Text>
                  <Text style={styles.heroValue}>{t.bookings.toLocaleString('vi-VN')}</Text>
                  <Text style={styles.heroSub}>{t.bookedHours.toLocaleString('vi-VN')} giờ sân đã bán{peak ? ` · cao điểm ${peak}` : ''}</Text>
                </View>
                <View style={[styles.tileGrid, wide && styles.tileGridWide]}>
                  <Tile label="Hoa hồng nền tảng" value={formatPrice(t.commission)} />
                  <Tile label="Khách đã trả" value={formatPrice(t.gross)} sub={`${t.payments} giao dịch`} />
                  <Tile label="Hủy sau thanh toán" value={String(t.cancelledAfterPayment)} sub="đang/đã hoàn tiền" />
                  <Tile label="Người dùng mới" value={String(t.newPlayers + t.newOwners)} sub={`${t.newPlayers} người chơi · ${t.newOwners} chủ sân`} />
                  <Tile label="Bán gói VIP" value={formatPrice(t.vipRevenue)} sub={`${t.vipPurchases} lượt mua · thuộc nền tảng`} />
                </View>
              </View>

              <View style={[styles.columns, wide && styles.columnsWide]}>
                <View style={[styles.card, wide && styles.flex]}>
                  <Text style={styles.cardTitle}>Lượt đặt theo ngày</Text>
                  <ColumnChart
                    data={stats.days.map(d => ({
                      key: d.date, value: d.bookings, label: formatIsoShort(d.date),
                      accessibilityLabel: `${formatIsoShort(d.date)}: ${d.bookings} lượt đặt, ${d.bookedHours} giờ`,
                    }))}
                    integerTicks
                    formatTick={v => String(v)}
                    hint="Chạm vào một cột để xem số liệu của ngày đó."
                    emptyText="Chưa có lượt đặt nào trong khoảng này."
                    renderReadout={i => {
                      const d = stats.days[i]!;
                      return (
                        <>
                          <Text style={chartText.day}>{formatIsoDay(d.date, today)}</Text>
                          <Text style={chartText.value}>{d.bookings} lượt đặt</Text>
                          <Text style={chartText.sub}>{d.bookedHours} giờ sân · thu {formatPrice(d.gross)} · hoa hồng {formatPrice(d.commission)}</Text>
                        </>
                      );
                    }}
                  />
                </View>
                <View style={[styles.card, wide && styles.flex]}>
                  <Text style={styles.cardTitle}>Giờ cao điểm</Text>
                  <ColumnChart
                    data={stats.hours.map(h => ({
                      key: String(h.hour), value: h.bookedHours, label: `${h.hour}h`,
                      accessibilityLabel: `${pad(h.hour)}:00 đến ${pad((h.hour + 1) % 24)}:00: ${h.bookedHours} giờ sân đã bán`,
                    }))}
                    integerTicks
                    formatTick={v => String(v)}
                    hint="Số giờ sân đã bán rơi vào từng khung giờ. Chạm vào cột để xem."
                    emptyText="Chưa có lượt đặt nào trong khoảng này."
                    renderReadout={i => {
                      const h = stats.hours[i]!;
                      return (
                        <>
                          <Text style={chartText.day}>{pad(h.hour)}:00–{pad((h.hour + 1) % 24)}:00</Text>
                          <Text style={chartText.value}>{h.bookedHours} giờ sân</Text>
                          <Text style={chartText.sub}>{t.bookedHours > 0 ? `${Math.round((h.bookedHours / t.bookedHours) * 100)}% tổng giờ đã bán` : ''}</Text>
                        </>
                      );
                    }}
                  />
                </View>
              </View>

              <View style={[styles.columns, wide && styles.columnsWide]}>
                <View style={[styles.card, wide && styles.venueCard]}>
                  <Text style={styles.cardTitle}>Theo cụm sân</Text>
                  {stats.venues.length === 0 && <Text style={styles.muted}>Chưa có lượt đặt nào.</Text>}
                  {stats.venues.map(v => (
                    <View key={v.venueId} style={styles.venueRow}>
                      <View style={styles.venueHead}>
                        <View style={styles.flex}>
                          <Text style={styles.venueName} numberOfLines={1}>{v.venueName}</Text>
                          <Text style={styles.meta} numberOfLines={1}>{v.ownerName} · {v.bookedHours} giờ · {formatPrice(v.amount)}</Text>
                        </View>
                        <Text style={styles.venueCount}>{v.bookings} lượt</Text>
                      </View>
                      <View style={styles.track}><View style={[styles.bar, { width: `${(v.bookings / maxVenue) * 100}%` }]} /></View>
                    </View>
                  ))}
                </View>
                <View style={[styles.card, wide && styles.flex]}>
                  <Text style={styles.cardTitle}>Theo môn</Text>
                  {stats.sports.length === 0 && <Text style={styles.muted}>Chưa có lượt đặt nào.</Text>}
                  {stats.sports.map(s => {
                    const share = Math.round((s.bookings / sportTotal) * 100);
                    return (
                      <View key={s.sport} style={styles.venueRow}>
                        <View style={styles.venueHead}>
                          <SportIcon sport={s.sport} size={16} color={colors.green} />
                          <Text style={[styles.venueName, styles.flex]}>{sportLabels[s.sport]}</Text>
                          <Text style={styles.venueCount}>{share}%</Text>
                        </View>
                        <View style={styles.track}><View style={[styles.bar, { width: `${share}%` }]} /></View>
                        <Text style={styles.meta}>{s.bookings} lượt · {s.bookedHours} giờ</Text>
                      </View>
                    );
                  })}
                </View>
              </View>
              {!!error && <Text accessibilityRole="alert" style={styles.errorText}>{error}</Text>}
            </>
          )}
        </View>
      </ScrollView>
    </SafeAreaView>
  );
}

/** Khung 2 giờ liền nhau bán được nhiều giờ sân nhất, ví dụ "18h–20h". */
function peakWindow(hours: AdminStats['hours']): string | null {
  let best = -1;
  let bestTotal = 0;
  for (let h = 0; h < 23; h++) {
    const total = (hours[h]?.bookedHours ?? 0) + (hours[h + 1]?.bookedHours ?? 0);
    if (total > bestTotal) { bestTotal = total; best = h; }
  }
  return best >= 0 ? `${best}h–${best + 2}h` : null;
}

function Tile({ label, value, sub }: { label: string; value: string; sub?: string }) {
  return (
    <View style={styles.tile}>
      <Text style={styles.tileLabel} numberOfLines={1}>{label}</Text>
      <Text style={styles.tileValue} numberOfLines={1}>{value}</Text>
      {!!sub && <Text style={styles.meta} numberOfLines={1}>{sub}</Text>}
    </View>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  scroll: { padding: 20, paddingBottom: 32 },
  scrollWide: { paddingHorizontal: 44, paddingTop: 36 },
  page: { width: '100%', maxWidth: 1180, alignSelf: 'center', gap: 12 },
  flex: { flex: 1, minWidth: 0 },
  kicker: { color: '#829171', fontSize: 10, fontWeight: '700', letterSpacing: 1.6 },
  title: { color: colors.ink, fontSize: 24, fontWeight: '800', letterSpacing: -0.6, marginTop: -8 },
  center: { paddingVertical: 48, alignItems: 'center', gap: 12 },
  errorText: { color: colors.error, fontSize: 13, textAlign: 'center' },
  muted: { color: colors.muted, fontSize: 13 },
  meta: { color: colors.muted, fontSize: 11, marginTop: 2 },
  primary: { backgroundColor: colors.green, borderRadius: 11, paddingHorizontal: 18, paddingVertical: 12 },
  primaryText: { color: colors.white, fontWeight: '700' },
  filters: { flexDirection: 'row', alignItems: 'center', gap: 10, flexWrap: 'wrap' },
  segment: { flexDirection: 'row', backgroundColor: '#ECEDE5', borderRadius: 12, padding: 4, flexWrap: 'wrap' },
  segmentItem: { paddingHorizontal: 12, paddingVertical: 8, borderRadius: 9 },
  segmentOn: { backgroundColor: colors.white },
  segmentText: { color: colors.muted, fontSize: 13, fontWeight: '700' },
  segmentTextOn: { color: colors.ink },
  period: { color: colors.muted, fontSize: 12 },
  tiles: { gap: 10 },
  tilesWide: { flexDirection: 'row' },
  hero: { backgroundColor: colors.green, borderRadius: 16, padding: 18, gap: 4 },
  heroWide: { flex: 1, justifyContent: 'center' },
  heroLabel: { color: '#CFE0D2', fontSize: 13, fontWeight: '700' },
  heroValue: { color: colors.white, fontSize: 34, fontWeight: '800', letterSpacing: -0.5 },
  heroSub: { color: '#CFE0D2', fontSize: 12 },
  tileGrid: { flexDirection: 'row', flexWrap: 'wrap', gap: 10 },
  tileGridWide: { flex: 1.4 },
  tile: { flexGrow: 1, flexBasis: '45%', backgroundColor: colors.white, borderRadius: 14, borderWidth: 1, borderColor: '#E8EAE1', padding: 14 },
  tileLabel: { color: colors.muted, fontSize: 12 },
  tileValue: { color: colors.ink, fontSize: 18, fontWeight: '800', marginTop: 4 },
  columns: { gap: 12 },
  columnsWide: { flexDirection: 'row', alignItems: 'flex-start' },
  venueCard: { flex: 1.4, minWidth: 0 },
  card: { backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1', padding: 16, gap: 10 },
  cardTitle: { color: colors.ink, fontSize: 15, fontWeight: '800' },
  venueRow: { gap: 5, paddingVertical: 4 },
  venueHead: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  venueName: { color: colors.ink, fontSize: 14, fontWeight: '700' },
  venueCount: { color: colors.ink, fontSize: 14, fontWeight: '800' },
  track: { height: 8, borderRadius: 4, backgroundColor: '#F0F1EA', overflow: 'hidden' },
  bar: { height: 8, borderRadius: 4, backgroundColor: colors.green },
});
