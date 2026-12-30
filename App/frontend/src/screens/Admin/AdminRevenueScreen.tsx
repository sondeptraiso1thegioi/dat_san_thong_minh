import React, { useCallback, useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Pressable, RefreshControl, ScrollView, StyleSheet, Text, useWindowDimensions, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Ionicons } from '@expo/vector-icons';
import { useFocusEffect } from '@react-navigation/native';
import ColumnChart, { chartText } from '../../components/charts/ColumnChart';
import { WIDE_LAYOUT } from '../../components/AppTabBar';
import { colors } from '../../constants/theme';
import { Range, rangeDates, rangeLabels } from '../Owner/OwnerRevenueScreen';
import { adminRevenueService } from '../../services/adminRevenueService';
import { AdminRevenue, AdminRevenueTransaction } from '../../types/adminRevenue';
import { formatAxisMoney, formatDay, formatIsoDay, formatIsoShort, formatPrice, formatTime, todayIso } from '../../utils/format';

const statusInfo: Record<AdminRevenueTransaction['status'], { label: string; color: string; background: string }> = {
  paid: { label: 'Đã thanh toán', color: colors.green, background: colors.greenLight },
  refund_pending: { label: 'Chờ hoàn tiền', color: '#7A5A10', background: '#FFF4D6' },
  refunded: { label: 'Đã hoàn tiền', color: colors.muted, background: '#EFF0EC' },
};

/** Doanh thu của nền tảng (admin): hoa hồng các lượt đặt sân + tiền bán gói VIP, tính theo ngày thanh toán. */
export default function AdminRevenueScreen() {
  const { width } = useWindowDimensions();
  const wide = width >= WIDE_LAYOUT;
  const [range, setRange] = useState<Range>('30d');
  const [data, setData] = useState<AdminRevenue | null>(null);
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const today = todayIso();

  const load = useCallback(async () => {
    setError(null);
    try {
      const { from, to } = rangeDates(range, todayIso());
      setData(await adminRevenueService.getRevenue(from, to));
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa tải được doanh thu.');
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

  const t = data?.totals;
  const share = t && t.total > 0 ? Math.round((t.vipRevenue / t.total) * 100) : null;

  return (
    <SafeAreaView style={styles.safe} edges={wide ? [] : ['top']}>
      <ScrollView
        contentContainerStyle={[styles.scroll, wide && styles.scrollWide]}
        refreshControl={<RefreshControl refreshing={refreshing} onRefresh={async () => { setRefreshing(true); await load(); setRefreshing(false); }} tintColor={colors.green} />}
      >
        <View style={styles.page}>
          <Text style={styles.kicker}>QUẢN TRỊ VIÊN</Text>
          <Text accessibilityRole="header" style={styles.title}>Doanh thu nền tảng</Text>

          <View style={styles.filters}>
            <View style={styles.segment}>
              {(Object.keys(rangeLabels) as Range[]).map(r => (
                <Pressable key={r} accessibilityRole="tab" accessibilityState={{ selected: range === r }} onPress={() => setRange(r)}
                  style={[styles.segmentItem, range === r && styles.segmentOn]}>
                  <Text style={[styles.segmentText, range === r && styles.segmentTextOn]}>{rangeLabels[r]}</Text>
                </Pressable>
              ))}
            </View>
            {loading && data && <ActivityIndicator size="small" color={colors.green} />}
          </View>

          {loading && !data && <View style={styles.center}><ActivityIndicator color={colors.green} /></View>}
          {error && !data && (
            <View style={styles.center}>
              <Text style={styles.errorText}>{error}</Text>
              <Pressable accessibilityRole="button" onPress={() => { setLoading(true); void load(); }} style={styles.primary}><Text style={styles.primaryText}>Thử lại</Text></Pressable>
            </View>
          )}

          {data && t && (
            <>
              <Text style={styles.period}>Từ {formatIsoShort(data.from)} đến {formatIsoShort(data.to)} · tính theo ngày thanh toán</Text>

              <View style={[styles.tiles, wide && styles.tilesWide]}>
                <View style={[styles.hero, wide && styles.heroWide]}>
                  <Text style={styles.heroLabel}>Doanh thu nền tảng</Text>
                  <Text style={styles.heroValue}>{formatPrice(t.total)}</Text>
                  <Text style={styles.heroSub}>Hoa hồng đặt sân + bán gói VIP{share !== null ? ` · VIP chiếm ${share}%` : ''}</Text>
                </View>
                <View style={[styles.tileGrid, wide && styles.tileGridWide]}>
                  <Tile label="Hoa hồng đặt sân" value={formatPrice(t.bookingCommission)} sub={`${t.bookingPayments} lượt đặt sân`} />
                  <Tile label="Bán gói VIP" value={formatPrice(t.vipRevenue)} sub={`${t.vipPurchases} lượt mua`} />
                  <Tile label="Tiền chủ sân nhận" value={formatPrice(t.bookingGross - t.bookingCommission)} sub={`Khách trả ${formatPrice(t.bookingGross)}`} />
                  <Tile label="Mất do hoàn tiền" value={formatPrice(t.refundedCommission)} sub={`${t.refundCount} khoản hoàn/chờ hoàn`} />
                </View>
              </View>

              <View style={styles.card}>
                <Text style={styles.cardTitle}>Doanh thu theo ngày</Text>
                <ColumnChart
                  data={data.days.map(d => ({
                    key: d.date, value: d.total, label: formatIsoShort(d.date),
                    accessibilityLabel: `${formatIsoShort(d.date)}: ${formatPrice(d.total)}, hoa hồng ${formatPrice(d.commission)}, VIP ${formatPrice(d.vip)}`,
                  }))}
                  formatTick={formatAxisMoney}
                  hint="Chạm vào một cột để xem số liệu của ngày đó."
                  emptyText="Chưa có khoản thu nào trong khoảng này."
                  renderReadout={i => {
                    const d = data.days[i]!;
                    return (
                      <>
                        <Text style={chartText.day}>{formatIsoDay(d.date, today)}</Text>
                        <Text style={chartText.value}>{formatPrice(d.total)}</Text>
                        <Text style={chartText.sub}>Hoa hồng {formatPrice(d.commission)} · VIP {formatPrice(d.vip)}</Text>
                      </>
                    );
                  }}
                />
              </View>

              <View style={[styles.columns, wide && styles.columnsWide]}>
                <View style={[styles.card, wide && styles.flex]}>
                  <Text style={styles.cardTitle}>Theo cụm sân</Text>
                  {data.venues.length === 0 && <Text style={styles.muted}>Chưa có số liệu.</Text>}
                  {data.venues.map(v => (
                    <View key={v.venueId} style={styles.row}>
                      <View style={styles.flex}>
                        <Text style={styles.rowTitle} numberOfLines={1}>{v.venueName}</Text>
                        <Text style={styles.rowSub} numberOfLines={1}>{v.ownerName} · hoa hồng {formatPrice(v.commission)}{v.vip > 0 ? ` · VIP ${formatPrice(v.vip)}` : ''}</Text>
                      </View>
                      <Text style={styles.rowValue}>{formatPrice(v.total)}</Text>
                    </View>
                  ))}
                </View>
                <View style={[styles.card, wide && styles.flex]}>
                  <Text style={styles.cardTitle}>Theo gói VIP</Text>
                  {data.plans.length === 0 && <Text style={styles.muted}>Chưa bán gói VIP nào trong khoảng này.</Text>}
                  {data.plans.map(p => (
                    <View key={p.planName} style={styles.row}>
                      <Ionicons name="star" size={14} color="#B8860B" />
                      <Text style={[styles.rowTitle, styles.flex]} numberOfLines={1}>{p.planName}</Text>
                      <Text style={styles.rowSub}>{p.purchases} lượt</Text>
                      <Text style={styles.rowValue}>{formatPrice(p.amount)}</Text>
                    </View>
                  ))}
                </View>
              </View>

              <View style={styles.card}>
                <Text style={styles.cardTitle}>Giao dịch ({data.transactions.length}{data.transactionsTruncated ? '+' : ''})</Text>
                {data.transactions.length === 0 && <Text style={styles.muted}>Chưa có khoản thanh toán nào trong khoảng này.</Text>}
                {data.transactions.map(tx => <TransactionRow key={tx.paymentId} tx={tx} />)}
                {data.transactionsTruncated && <Text style={styles.muted}>Chỉ hiện {data.transactions.length} giao dịch mới nhất; tổng số ở trên vẫn tính đủ.</Text>}
              </View>
              {!!error && <Text accessibilityRole="alert" style={styles.errorText}>{error}</Text>}
            </>
          )}
        </View>
      </ScrollView>
    </SafeAreaView>
  );
}

function Tile({ label, value, sub }: { label: string; value: string; sub?: string }) {
  return (
    <View style={styles.tile}>
      <Text style={styles.tileLabel} numberOfLines={1}>{label}</Text>
      <Text style={styles.tileValue} numberOfLines={1}>{value}</Text>
      {!!sub && <Text style={styles.tileSub} numberOfLines={1}>{sub}</Text>}
    </View>
  );
}

function TransactionRow({ tx }: { tx: AdminRevenueTransaction }) {
  const status = statusInfo[tx.status];
  const vip = tx.type === 'vip';
  return (
    <View style={styles.tx}>
      <View style={[styles.typeIcon, vip ? styles.typeVip : styles.typeBooking]}>
        <Ionicons name={vip ? 'star' : 'tennisball-outline'} size={15} color={vip ? '#8A6400' : colors.green} />
      </View>
      <View style={styles.flex}>
        <Text style={styles.rowTitle} numberOfLines={1}>{vip ? `Gói VIP · ${tx.detail}` : `Đặt sân · ${tx.detail}`}</Text>
        <Text style={styles.rowSub} numberOfLines={1}>{tx.venueName} · {tx.ownerName}</Text>
        <Text style={styles.txMeta}>Thanh toán {formatDay(tx.paidAt)} {formatTime(tx.paidAt)}</Text>
      </View>
      <View style={styles.txRight}>
        {!vip && <View style={[styles.badge, { backgroundColor: status.background }]}><Text style={[styles.badgeText, { color: status.color }]}>{status.label}</Text></View>}
        <Text style={[styles.txValue, tx.platformAmount === 0 && styles.txStrike]}>{formatPrice(tx.platformAmount)}</Text>
        {!vip && <Text style={styles.txMeta}>Khách trả {formatPrice(tx.amount)}</Text>}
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
  primary: { backgroundColor: colors.green, borderRadius: 11, paddingHorizontal: 18, paddingVertical: 12, alignItems: 'center' },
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
  heroValue: { color: colors.white, fontSize: 30, fontWeight: '800', letterSpacing: -0.5 },
  heroSub: { color: '#CFE0D2', fontSize: 12 },
  tileGrid: { flexDirection: 'row', flexWrap: 'wrap', gap: 10 },
  tileGridWide: { flex: 1.4 },
  tile: { flexGrow: 1, flexBasis: '45%', backgroundColor: colors.white, borderRadius: 14, borderWidth: 1, borderColor: '#E8EAE1', padding: 14 },
  tileLabel: { color: colors.muted, fontSize: 12 },
  tileValue: { color: colors.ink, fontSize: 18, fontWeight: '800', marginTop: 4 },
  tileSub: { color: colors.muted, fontSize: 11, marginTop: 2 },
  columns: { gap: 12 },
  columnsWide: { flexDirection: 'row', alignItems: 'flex-start' },
  card: { backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1', padding: 16, gap: 10 },
  cardTitle: { color: colors.ink, fontSize: 15, fontWeight: '800' },
  row: { flexDirection: 'row', alignItems: 'center', gap: 10, paddingVertical: 7, borderBottomWidth: 1, borderColor: '#F0F1EA' },
  rowTitle: { color: colors.ink, fontSize: 14, fontWeight: '600' },
  rowSub: { color: colors.muted, fontSize: 12, marginTop: 1 },
  rowValue: { color: colors.ink, fontSize: 14, fontWeight: '800', minWidth: 92, textAlign: 'right' },
  tx: { flexDirection: 'row', gap: 12, paddingVertical: 10, borderBottomWidth: 1, borderColor: '#F0F1EA', alignItems: 'center' },
  typeIcon: { width: 32, height: 32, borderRadius: 10, alignItems: 'center', justifyContent: 'center' },
  typeVip: { backgroundColor: '#FFF5D6' },
  typeBooking: { backgroundColor: colors.greenLight },
  txMeta: { color: colors.muted, fontSize: 11, marginTop: 2 },
  txRight: { alignItems: 'flex-end', gap: 3 },
  txValue: { color: colors.ink, fontSize: 15, fontWeight: '800' },
  txStrike: { textDecorationLine: 'line-through', color: colors.muted },
  badge: { borderRadius: 999, paddingHorizontal: 9, paddingVertical: 3 },
  badgeText: { fontSize: 11, fontWeight: '700' },
});
