import React, { useCallback, useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Pressable, RefreshControl, ScrollView, StyleSheet, Text, useWindowDimensions, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Ionicons } from '@expo/vector-icons';
import { CompositeScreenProps, useFocusEffect } from '@react-navigation/native';
import { BottomTabScreenProps } from '@react-navigation/bottom-tabs';
import { NativeStackScreenProps } from '@react-navigation/native-stack';
import RevenueChart from '../../components/owner/RevenueChart';
import { WIDE_LAYOUT } from '../../components/AppTabBar';
import { colors } from '../../constants/theme';
import { OwnerTabRoutes, RootRoutes } from '../../navigation/types';
import { ownerReportService } from '../../services/ownerReportService';
import { OwnerRevenue, OwnerRevenueTransaction } from '../../types/ownerReport';
import { formatDay, formatIsoShort, formatPrice, formatTime, shiftIsoDate, todayIso } from '../../utils/format';

type Props = CompositeScreenProps<BottomTabScreenProps<OwnerTabRoutes, 'Revenue'>, NativeStackScreenProps<RootRoutes>>;
export type Range = '7d' | '30d' | 'month' | 'lastMonth';

export const rangeLabels: Record<Range, string> = { '7d': '7 ngày', '30d': '30 ngày', month: 'Tháng này', lastMonth: 'Tháng trước' };

/** Khoảng ngày (giờ Việt Nam, tính cả hai đầu) cho từng lựa chọn. */
export function rangeDates(range: Range, today: string): { from: string; to: string } {
  const monthStart = `${today.slice(0, 8)}01`;
  switch (range) {
    case '7d': return { from: shiftIsoDate(today, -6), to: today };
    case '30d': return { from: shiftIsoDate(today, -29), to: today };
    case 'month': return { from: monthStart, to: today };
    case 'lastMonth': {
      const lastEnd = shiftIsoDate(monthStart, -1);
      return { from: `${lastEnd.slice(0, 8)}01`, to: lastEnd };
    }
  }
}

const transactionStatus: Record<OwnerRevenueTransaction['status'], { label: string; color: string; background: string }> = {
  paid: { label: 'Đã thanh toán', color: colors.green, background: colors.greenLight },
  refund_pending: { label: 'Chờ hoàn tiền', color: '#7A5A10', background: '#FFF4D6' },
  refunded: { label: 'Đã hoàn tiền', color: colors.muted, background: '#EFF0EC' },
};
const payoutLabels: Record<OwnerRevenueTransaction['payoutStatus'], string> = {
  none: '', pending: 'Chờ chuyển tiền', paid: 'Đã chuyển tiền',
};

export default function OwnerRevenueScreen({ navigation }: Props) {
  const { width } = useWindowDimensions();
  const wide = width >= WIDE_LAYOUT;
  const [range, setRange] = useState<Range>('30d');
  const [venueId, setVenueId] = useState<string | null>(null);
  const [revenue, setRevenue] = useState<OwnerRevenue | null>(null);
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const today = todayIso();

  const load = useCallback(async () => {
    setError(null);
    try {
      const { from, to } = rangeDates(range, todayIso());
      setRevenue(await ownerReportService.getRevenue(from, to, venueId));
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa tải được doanh thu.');
    } finally {
      setLoading(false);
    }
  }, [range, venueId]);

  useEffect(() => { setLoading(true); void load(); }, [load]);
  const firstFocus = useRef(true);
  useFocusEffect(useCallback(() => {
    if (firstFocus.current) { firstFocus.current = false; return; }
    void load();
  }, [load]));

  const totals = revenue?.totals;
  const rate = totals && totals.gross > 0 ? Math.round((totals.commission / totals.gross) * 1000) / 10 : null;

  return (
    <SafeAreaView style={styles.safe} edges={wide ? [] : ['top']}>
      <ScrollView
        contentContainerStyle={[styles.scroll, wide && styles.scrollWide]}
        refreshControl={<RefreshControl refreshing={refreshing} onRefresh={async () => { setRefreshing(true); await load(); setRefreshing(false); }} tintColor={colors.green} />}
      >
        <View style={styles.page}>
          <Text style={styles.kicker}>CHỦ SÂN</Text>
          <Text accessibilityRole="header" style={styles.title}>Doanh thu</Text>

          <View style={styles.filters}>
            <View style={styles.segment}>
              {(Object.keys(rangeLabels) as Range[]).map(r => (
                <Pressable key={r} accessibilityRole="tab" accessibilityState={{ selected: range === r }} onPress={() => setRange(r)}
                  style={[styles.segmentItem, range === r && styles.segmentOn]}>
                  <Text style={[styles.segmentText, range === r && styles.segmentTextOn]}>{rangeLabels[r]}</Text>
                </Pressable>
              ))}
            </View>
            {loading && revenue && <ActivityIndicator size="small" color={colors.green} />}
          </View>
          {revenue && revenue.venues.length > 1 && (
            <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={styles.chips}>
              {[{ id: null as string | null, name: 'Tất cả cụm sân' }, ...revenue.venues].map(v => {
                const active = v.id === venueId;
                return (
                  <Pressable key={v.id ?? 'all'} accessibilityRole="button" accessibilityState={{ selected: active }} onPress={() => setVenueId(v.id)}
                    style={[styles.chip, active && styles.chipOn]}>
                    <Text style={[styles.chipText, active && styles.chipTextOn]} numberOfLines={1}>{v.name}</Text>
                  </Pressable>
                );
              })}
            </ScrollView>
          )}

          {loading && !revenue && <View style={styles.center}><ActivityIndicator color={colors.green} /></View>}
          {error && !revenue && (
            <View style={styles.center}>
              <Text style={styles.errorText}>{error}</Text>
              <Pressable accessibilityRole="button" onPress={() => { setLoading(true); void load(); }} style={styles.primary}><Text style={styles.primaryText}>Thử lại</Text></Pressable>
            </View>
          )}

          {revenue && totals && (
            <>
              <Text style={styles.period}>
                Từ {formatIsoShort(revenue.from)} đến {formatIsoShort(revenue.to)} · tính theo ngày khách thanh toán
              </Text>

              <View style={[styles.tiles, wide && styles.tilesWide]}>
                <View style={[styles.hero, wide && styles.heroWide]}>
                  <Text style={styles.heroLabel}>Thực nhận</Text>
                  <Text style={styles.heroValue}>{formatPrice(totals.net)}</Text>
                  <Text style={styles.heroSub}>Sau khi trừ hoa hồng nền tảng · {totals.bookings} lượt đặt đã thanh toán</Text>
                </View>
                <View style={[styles.tileGrid, wide && styles.tileGridWide]}>
                  <Tile label="Khách đã trả" value={formatPrice(totals.gross)} />
                  <Tile label={`Hoa hồng nền tảng${rate !== null ? ` (${String(rate).replace('.', ',')}%)` : ''}`} value={formatPrice(totals.commission)} />
                  <Tile label="Chờ chuyển tiền" value={formatPrice(totals.payoutPending)} />
                  <Tile label="Đã chuyển tiền" value={formatPrice(totals.payoutPaid)} />
                </View>
              </View>

              {totals.refundCount > 0 && (
                <View style={styles.notice}>
                  <Ionicons name="return-down-back-outline" size={16} color="#7A5A10" />
                  <Text style={styles.noticeText}>
                    {totals.refundCount} khoản đã hoàn hoặc chờ hoàn ({formatPrice(totals.refunds)}) không tính vào doanh thu.
                  </Text>
                </View>
              )}

              <View style={styles.card}>
                <Text style={styles.cardTitle}>Thực nhận theo ngày</Text>
                <RevenueChart days={revenue.days} today={today} />
              </View>

              {!venueId && revenue.byVenue.length > 1 && (
                <View style={styles.card}>
                  <Text style={styles.cardTitle}>Theo cụm sân</Text>
                  {revenue.byVenue.map(v => (
                    <View key={v.venueId} style={styles.venueRow}>
                      <Text style={styles.venueName} numberOfLines={1}>{v.venueName}</Text>
                      <Text style={styles.muted}>{v.bookings} lượt</Text>
                      <Text style={styles.venueNet}>{formatPrice(v.net)}</Text>
                    </View>
                  ))}
                </View>
              )}

              <View style={styles.card}>
                <Text style={styles.cardTitle}>Giao dịch ({revenue.transactions.length}{revenue.transactionsTruncated ? '+' : ''})</Text>
                {revenue.transactions.length === 0 && (
                  <View style={styles.emptyTx}>
                    <Text style={styles.muted}>Chưa có khoản thanh toán nào trong khoảng này.</Text>
                    <Pressable accessibilityRole="button" onPress={() => navigation.navigate('OwnerBookings')}><Text style={styles.link}>Xem lịch đặt sân</Text></Pressable>
                  </View>
                )}
                {revenue.transactions.map(t => <TransactionRow key={t.paymentId} t={t} />)}
                {revenue.transactionsTruncated && <Text style={styles.muted}>Chỉ hiện {revenue.transactions.length} giao dịch mới nhất; tổng số ở trên vẫn tính đủ.</Text>}
              </View>
              {!!error && <Text accessibilityRole="alert" style={styles.errorText}>{error}</Text>}
            </>
          )}
        </View>
      </ScrollView>
    </SafeAreaView>
  );
}

function Tile({ label, value }: { label: string; value: string }) {
  return (
    <View style={styles.tile}>
      <Text style={styles.tileLabel} numberOfLines={1}>{label}</Text>
      <Text style={styles.tileValue} numberOfLines={1}>{value}</Text>
    </View>
  );
}

function TransactionRow({ t }: { t: OwnerRevenueTransaction }) {
  const status = transactionStatus[t.status];
  const counted = t.status === 'paid';
  return (
    <View style={styles.tx}>
      <View style={styles.flex}>
        <Text style={styles.txTitle} numberOfLines={1}>{t.courtName} · {t.venueName}</Text>
        <Text style={styles.muted} numberOfLines={1}>
          {t.playerName} · chơi {formatDay(t.startAt)} {formatTime(t.startAt)}–{formatTime(t.endAt)}
        </Text>
        <Text style={styles.txMeta} numberOfLines={1}>
          Thanh toán {formatDay(t.paidAt)} {formatTime(t.paidAt)}{counted && payoutLabels[t.payoutStatus] ? ` · ${payoutLabels[t.payoutStatus]}` : ''}
        </Text>
      </View>
      <View style={styles.txRight}>
        <View style={[styles.badge, { backgroundColor: status.background }]}><Text style={[styles.badgeText, { color: status.color }]}>{status.label}</Text></View>
        <Text style={[styles.txNet, !counted && styles.txStrike]}>{formatPrice(t.ownerAmount)}</Text>
        <Text style={styles.txMeta}>Khách trả {formatPrice(t.amount)}</Text>
      </View>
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
  muted: { color: colors.muted, fontSize: 13, lineHeight: 19 },
  link: { color: colors.green, fontWeight: '700', fontSize: 13 },
  primary: { backgroundColor: colors.green, borderRadius: 11, paddingHorizontal: 18, paddingVertical: 12, alignItems: 'center' },
  primaryText: { color: colors.white, fontWeight: '700' },
  filters: { flexDirection: 'row', alignItems: 'center', gap: 10, flexWrap: 'wrap' },
  segment: { flexDirection: 'row', backgroundColor: '#ECEDE5', borderRadius: 12, padding: 4, flexWrap: 'wrap' },
  segmentItem: { paddingHorizontal: 12, paddingVertical: 8, borderRadius: 9 },
  segmentOn: { backgroundColor: colors.white },
  segmentText: { color: colors.muted, fontSize: 13, fontWeight: '700' },
  segmentTextOn: { color: colors.ink },
  chips: { gap: 8 },
  chip: { paddingHorizontal: 14, paddingVertical: 9, borderRadius: 999, borderWidth: 1, borderColor: colors.line, backgroundColor: colors.white, maxWidth: 240 },
  chipOn: { backgroundColor: colors.green, borderColor: colors.green },
  chipText: { color: colors.ink, fontSize: 13, fontWeight: '600' },
  chipTextOn: { color: colors.white },
  period: { color: colors.muted, fontSize: 12 },
  tiles: { gap: 10 },
  tilesWide: { flexDirection: 'row' },
  hero: { backgroundColor: colors.green, borderRadius: 16, padding: 18, gap: 4 },
  heroWide: { flex: 1, justifyContent: 'center' },
  heroLabel: { color: '#CFE0D2', fontSize: 13, fontWeight: '700' },
  heroValue: { color: colors.white, fontSize: 30, fontWeight: '800', letterSpacing: -0.5 },
  heroSub: { color: '#CFE0D2', fontSize: 12 },
  tileGrid: { flexDirection: 'row', flexWrap: 'wrap', gap: 10 },
  tileGridWide: { flex: 1.4 },
  tile: { flexGrow: 1, flexBasis: '45%', backgroundColor: colors.white, borderRadius: 14, borderWidth: 1, borderColor: '#E8EAE1', padding: 14 },
  tileLabel: { color: colors.muted, fontSize: 12 },
  tileValue: { color: colors.ink, fontSize: 18, fontWeight: '800', marginTop: 4 },
  notice: { flexDirection: 'row', alignItems: 'center', gap: 8, padding: 12, borderRadius: 12, backgroundColor: '#FFF4D6' },
  noticeText: { flex: 1, color: '#7A5A10', fontSize: 13, fontWeight: '600' },
  card: { backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1', padding: 16, gap: 10 },
  cardTitle: { color: colors.ink, fontSize: 15, fontWeight: '800' },
  venueRow: { flexDirection: 'row', alignItems: 'center', gap: 10, paddingVertical: 6, borderBottomWidth: 1, borderColor: '#F0F1EA' },
  venueName: { flex: 1, color: colors.ink, fontSize: 14, fontWeight: '600' },
  venueNet: { color: colors.ink, fontSize: 14, fontWeight: '800', minWidth: 96, textAlign: 'right' },
  emptyTx: { gap: 6 },
  tx: { flexDirection: 'row', gap: 12, paddingVertical: 10, borderBottomWidth: 1, borderColor: '#F0F1EA' },
  txTitle: { color: colors.ink, fontSize: 14, fontWeight: '700' },
  txMeta: { color: colors.muted, fontSize: 11, marginTop: 2 },
  txRight: { alignItems: 'flex-end', gap: 3 },
  txNet: { color: colors.ink, fontSize: 15, fontWeight: '800' },
  txStrike: { textDecorationLine: 'line-through', color: colors.muted },
  badge: { borderRadius: 999, paddingHorizontal: 9, paddingVertical: 3 },
  badgeText: { fontSize: 11, fontWeight: '700' },
});
