import React, { useCallback, useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Pressable, RefreshControl, ScrollView, StyleSheet, Text, useWindowDimensions, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Ionicons } from '@expo/vector-icons';
import { useFocusEffect } from '@react-navigation/native';
import { WIDE_LAYOUT } from '../../components/AppTabBar';
import { colors } from '../../constants/theme';
import { adminFinanceService } from '../../services/adminFinanceService';
import { AdminPayoutList, AdminPayoutOwner, AdminRefund, AdminRefundList } from '../../types/adminFinance';
import { formatDay, formatPrice, formatTime } from '../../utils/format';

type Section = 'refunds' | 'payouts';
type RefundFilter = 'refund_pending' | 'refunded';

/** Đối soát tiền: hoàn tiền cho người chơi và chuyển tiền cho chủ sân. Tiền chuyển ngoài app; app chỉ ghi trạng thái. */
export default function AdminFinanceScreen() {
  const { width } = useWindowDimensions();
  const wide = width >= WIDE_LAYOUT;
  const [section, setSection] = useState<Section>('refunds');
  const [filter, setFilter] = useState<RefundFilter>('refund_pending');
  const [refunds, setRefunds] = useState<AdminRefundList | null>(null);
  const [payouts, setPayouts] = useState<AdminPayoutList | null>(null);
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      const [r, p] = await Promise.all([adminFinanceService.listRefunds(filter), adminFinanceService.listPayouts()]);
      setRefunds(r);
      setPayouts(p);
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa tải được số liệu tài chính.');
    } finally {
      setLoading(false);
    }
  }, [filter]);

  useEffect(() => { setLoading(true); void load(); }, [load]);
  const firstFocus = useRef(true);
  useFocusEffect(useCallback(() => {
    if (firstFocus.current) { firstFocus.current = false; return; }
    void load();
  }, [load]));

  async function completeRefund(item: AdminRefund) {
    await adminFinanceService.completeRefund(item.paymentId);
    setDone(`Đã ghi nhận hoàn ${formatPrice(item.amount)} cho ${item.playerName}.`);
    await load();
  }

  async function payOwner(owner: AdminPayoutOwner, ids: string[]) {
    const result = await adminFinanceService.payOwner(owner.ownerId, ids);
    setDone(`Đã ghi nhận chuyển ${formatPrice(result.amount)} (${result.count} khoản) cho ${owner.ownerName}.`);
    await load();
  }

  return (
    <SafeAreaView style={styles.safe} edges={wide ? [] : ['top']}>
      <ScrollView
        contentContainerStyle={[styles.scroll, wide && styles.scrollWide]}
        refreshControl={<RefreshControl refreshing={refreshing} onRefresh={async () => { setRefreshing(true); await load(); setRefreshing(false); }} tintColor={colors.green} />}
      >
        <View style={styles.page}>
          <Text style={styles.kicker}>QUẢN TRỊ VIÊN</Text>
          <Text accessibilityRole="header" style={styles.title}>Tài chính</Text>
          <Text style={styles.subtitle}>Chuyển tiền ngoài app (ngân hàng, ví), rồi xác nhận tại đây để cập nhật trạng thái.</Text>

          <View style={styles.segment}>
            {(['refunds', 'payouts'] as Section[]).map(s => (
              <Pressable key={s} accessibilityRole="tab" accessibilityState={{ selected: section === s }} onPress={() => { setSection(s); setDone(null); }}
                style={[styles.segmentItem, section === s && styles.segmentOn]}>
                <Text style={[styles.segmentText, section === s && styles.segmentTextOn]}>
                  {s === 'refunds' ? `Hoàn tiền${refunds ? ` (${refunds.pendingCount})` : ''}` : `Chuyển tiền chủ sân${payouts ? ` (${payouts.owners.filter(o => o.eligibleCount > 0).length})` : ''}`}
                </Text>
              </Pressable>
            ))}
          </View>

          {!!done && (
            <View style={styles.done}>
              <Ionicons name="checkmark-circle" size={18} color={colors.green} />
              <Text style={styles.doneText}>{done}</Text>
              <Pressable accessibilityRole="button" accessibilityLabel="Đóng thông báo" onPress={() => setDone(null)} hitSlop={8}><Ionicons name="close" size={16} color={colors.green} /></Pressable>
            </View>
          )}
          {loading && !refunds && <View style={styles.center}><ActivityIndicator color={colors.green} /></View>}
          {!!error && <Text accessibilityRole="alert" style={styles.errorText}>{error}</Text>}

          {section === 'refunds' && refunds && (
            <>
              <View style={styles.filterRow}>
                {(['refund_pending', 'refunded'] as RefundFilter[]).map(f => (
                  <Pressable key={f} accessibilityRole="button" accessibilityState={{ selected: filter === f }} onPress={() => setFilter(f)}
                    style={[styles.chip, filter === f && styles.chipOn]}>
                    <Text style={[styles.chipText, filter === f && styles.chipTextOn]}>{f === 'refund_pending' ? 'Chờ hoàn' : 'Đã hoàn'}</Text>
                  </Pressable>
                ))}
                {loading && <ActivityIndicator size="small" color={colors.green} />}
              </View>
              {filter === 'refund_pending' && (
                <View style={styles.summary}>
                  <Text style={styles.summaryValue}>{formatPrice(refunds.pendingAmount)}</Text>
                  <Text style={styles.summaryLabel}>{refunds.pendingCount} khoản đang chờ hoàn cho người chơi · xử lý khoản cũ nhất trước</Text>
                </View>
              )}
              {refunds.items.length === 0 && (
                <View style={styles.card}><Text style={styles.muted}>{filter === 'refund_pending' ? 'Không có khoản nào cần hoàn.' : 'Chưa có khoản nào đã hoàn.'}</Text></View>
              )}
              <View style={[styles.grid, wide && styles.gridWide]}>
                {refunds.items.map(item => (
                  <View key={item.paymentId} style={[styles.cell, wide && styles.cellWide]}>
                    <RefundCard item={item} onComplete={() => completeRefund(item)} />
                  </View>
                ))}
              </View>
            </>
          )}

          {section === 'payouts' && payouts && (
            <>
              <View style={styles.summary}>
                <Text style={styles.summaryValue}>{formatPrice(payouts.eligibleAmount)}</Text>
                <Text style={styles.summaryLabel}>{payouts.eligibleCount} khoản đã chơi xong, chờ chuyển cho chủ sân</Text>
              </View>
              <View style={styles.rule}>
                <Ionicons name="information-circle-outline" size={16} color={colors.muted} />
                <Text style={styles.ruleText}>Chỉ chuyển tiền cho lượt đã chơi xong, vì người chơi còn được hủy và hoàn tiền tới 24 giờ trước giờ chơi.</Text>
              </View>
              {payouts.owners.length === 0 && <View style={styles.card}><Text style={styles.muted}>Không có khoản nào chờ chuyển cho chủ sân.</Text></View>}
              {payouts.owners.map(owner => <PayoutCard key={owner.ownerId} owner={owner} onPay={ids => payOwner(owner, ids)} />)}
            </>
          )}
        </View>
      </ScrollView>
    </SafeAreaView>
  );
}

function RefundCard({ item, onComplete }: { item: AdminRefund; onComplete: () => Promise<void> }) {
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const pending = item.status === 'refund_pending';

  async function confirm() {
    setBusy(true);
    setError(null);
    try { await onComplete(); }
    catch (reason) { setError(reason instanceof Error ? reason.message : 'Chưa cập nhật được.'); setBusy(false); }
  }

  return (
    <View style={styles.card}>
      <View style={styles.cardHead}>
        <Text style={styles.amount}>{formatPrice(item.amount)}</Text>
        <View style={[styles.badge, pending ? styles.badgeWarn : styles.badgeMuted]}>
          <Text style={[styles.badgeText, pending ? styles.badgeWarnText : styles.badgeMutedText]}>{pending ? 'Chờ hoàn' : 'Đã hoàn'}</Text>
        </View>
      </View>
      <Row icon="person-outline" text={`${item.playerName}${item.playerPhone ? ` · ${item.playerPhone}` : ''}`} />
      <Row icon="mail-outline" text={item.playerEmail} />
      <Row icon="tennisball-outline" text={`${item.courtName} · ${item.venueName} · chủ sân: ${item.ownerName}`} />
      <Row icon="time-outline" text={`Giờ chơi đã hủy: ${formatDay(item.startAt)} ${formatTime(item.startAt)}–${formatTime(item.endAt)}`} />
      {!!item.cancelReason && <Row icon="chatbox-ellipses-outline" text={item.cancelReason} />}
      <Text style={styles.meta}>Thanh toán {formatDay(item.paidAt)} {formatTime(item.paidAt)} · mã đơn {item.orderId}{item.transactionNo ? ` · ${item.transactionNo}` : ''}</Text>
      {pending && !confirming && (
        <Pressable accessibilityRole="button" onPress={() => setConfirming(true)} style={styles.primary}>
          <Ionicons name="checkmark-done-outline" size={16} color={colors.white} />
          <Text style={styles.primaryText}>Đã hoàn tiền</Text>
        </Pressable>
      )}
      {pending && confirming && (
        <View style={styles.confirm}>
          <Text style={styles.confirmText}>Xác nhận đã chuyển {formatPrice(item.amount)} trả {item.playerName}? Không hoàn tác được trong app.</Text>
          <View style={styles.confirmButtons}>
            <Pressable accessibilityRole="button" disabled={busy} onPress={() => setConfirming(false)} style={styles.secondary}><Text style={styles.secondaryText}>Hủy</Text></Pressable>
            <Pressable accessibilityRole="button" disabled={busy} onPress={() => void confirm()} style={[styles.primary, styles.flex, busy && styles.busy]}>
              {busy ? <ActivityIndicator color={colors.white} /> : <Text style={styles.primaryText}>Xác nhận đã hoàn</Text>}
            </Pressable>
          </View>
        </View>
      )}
      {!!error && <Text accessibilityRole="alert" style={styles.errorText}>{error}</Text>}
    </View>
  );
}

function PayoutCard({ owner, onPay }: { owner: AdminPayoutOwner; onPay: (ids: string[]) => Promise<void> }) {
  const eligibleIds = owner.items.filter(i => i.eligible).map(i => i.paymentId);
  const [open, setOpen] = useState(false);
  const [selected, setSelected] = useState<Set<string>>(new Set(eligibleIds));
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const chosen = owner.items.filter(i => i.eligible && selected.has(i.paymentId));
  const total = chosen.reduce((sum, i) => sum + i.ownerAmount, 0);

  function toggle(id: string) {
    setConfirming(false);
    setSelected(current => {
      const next = new Set(current);
      if (next.has(id)) next.delete(id); else next.add(id);
      return next;
    });
  }

  async function confirm() {
    setBusy(true);
    setError(null);
    try { await onPay(chosen.map(i => i.paymentId)); }
    catch (reason) { setError(reason instanceof Error ? reason.message : 'Chưa cập nhật được.'); setBusy(false); }
  }

  return (
    <View style={styles.card}>
      <View style={styles.cardHead}>
        <View style={styles.flex}>
          <Text style={styles.ownerName}>{owner.ownerName}</Text>
          <Text style={styles.muted}>{owner.ownerEmail}{owner.ownerPhone ? ` · ${owner.ownerPhone}` : ''}</Text>
        </View>
        <View style={styles.ownerRight}>
          <Text style={styles.amount}>{formatPrice(owner.eligibleAmount)}</Text>
          <Text style={styles.meta}>{owner.eligibleCount} khoản đủ điều kiện</Text>
        </View>
      </View>
      {owner.upcomingCount > 0 && (
        <Text style={styles.meta}>Thêm {owner.upcomingCount} khoản ({formatPrice(owner.upcomingAmount)}) chưa tới giờ chơi, sẽ đủ điều kiện sau khi chơi xong.</Text>
      )}
      <Pressable accessibilityRole="button" accessibilityState={{ expanded: open }} onPress={() => setOpen(!open)} style={styles.toggle}>
        <Text style={styles.toggleText}>{open ? 'Ẩn danh sách' : `Xem ${owner.items.length} khoản`}</Text>
        <Ionicons name={open ? 'chevron-up' : 'chevron-down'} size={16} color={colors.green} />
      </Pressable>
      {open && owner.items.map(item => {
        const on = item.eligible && selected.has(item.paymentId);
        return (
          <Pressable key={item.paymentId} accessibilityRole="checkbox" accessibilityState={{ checked: on, disabled: !item.eligible }}
            accessibilityLabel={`${item.courtName} ${formatDay(item.startAt)} ${formatTime(item.startAt)}, ${formatPrice(item.ownerAmount)}`}
            disabled={!item.eligible} onPress={() => toggle(item.paymentId)} style={[styles.item, !item.eligible && styles.itemOff]}>
            <Ionicons name={!item.eligible ? 'time-outline' : on ? 'checkbox' : 'square-outline'} size={20} color={item.eligible ? colors.green : colors.muted} />
            <View style={styles.flex}>
              <Text style={styles.itemTitle} numberOfLines={1}>{item.courtName} · {item.venueName}</Text>
              <Text style={styles.meta} numberOfLines={1}>
                {item.playerName} · {formatDay(item.startAt)} {formatTime(item.startAt)}–{formatTime(item.endAt)}{item.eligible ? '' : ' · chưa tới giờ chơi'}
              </Text>
            </View>
            <View style={styles.ownerRight}>
              <Text style={styles.itemAmount}>{formatPrice(item.ownerAmount)}</Text>
              <Text style={styles.meta}>khách trả {formatPrice(item.amount)}</Text>
            </View>
          </Pressable>
        );
      })}
      {owner.eligibleCount > 0 && !confirming && (
        <Pressable accessibilityRole="button" disabled={chosen.length === 0} onPress={() => setConfirming(true)} style={[styles.primary, chosen.length === 0 && styles.busy]}>
          <Ionicons name="send-outline" size={16} color={colors.white} />
          <Text style={styles.primaryText}>Xác nhận đã chuyển {formatPrice(total)} ({chosen.length} khoản)</Text>
        </Pressable>
      )}
      {confirming && (
        <View style={styles.confirm}>
          <Text style={styles.confirmText}>Bạn đã chuyển {formatPrice(total)} cho {owner.ownerName}? {chosen.length} khoản sẽ chuyển sang "Đã chuyển tiền" và không hoàn tác được trong app.</Text>
          <View style={styles.confirmButtons}>
            <Pressable accessibilityRole="button" disabled={busy} onPress={() => setConfirming(false)} style={styles.secondary}><Text style={styles.secondaryText}>Hủy</Text></Pressable>
            <Pressable accessibilityRole="button" disabled={busy} onPress={() => void confirm()} style={[styles.primary, styles.flex, busy && styles.busy]}>
              {busy ? <ActivityIndicator color={colors.white} /> : <Text style={styles.primaryText}>Đã chuyển</Text>}
            </Pressable>
          </View>
        </View>
      )}
      {!!error && <Text accessibilityRole="alert" style={styles.errorText}>{error}</Text>}
    </View>
  );
}

function Row({ icon, text }: { icon: React.ComponentProps<typeof Ionicons>['name']; text: string }) {
  return (
    <View style={styles.row}>
      <Ionicons name={icon} size={15} color={colors.green} />
      <Text style={styles.rowText}>{text}</Text>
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
  subtitle: { color: colors.muted, fontSize: 13, marginTop: -6 },
  center: { paddingVertical: 48, alignItems: 'center' },
  errorText: { color: colors.error, fontSize: 13 },
  muted: { color: colors.muted, fontSize: 13, lineHeight: 19 },
  meta: { color: colors.muted, fontSize: 11, lineHeight: 16 },
  segment: { flexDirection: 'row', backgroundColor: '#ECEDE5', borderRadius: 12, padding: 4, alignSelf: 'flex-start', flexWrap: 'wrap' },
  segmentItem: { paddingHorizontal: 14, paddingVertical: 8, borderRadius: 9 },
  segmentOn: { backgroundColor: colors.white },
  segmentText: { color: colors.muted, fontSize: 13, fontWeight: '700' },
  segmentTextOn: { color: colors.ink },
  done: { flexDirection: 'row', alignItems: 'center', gap: 8, padding: 12, borderRadius: 12, backgroundColor: colors.greenLight },
  doneText: { flex: 1, color: colors.green, fontSize: 13, fontWeight: '600' },
  filterRow: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  chip: { paddingHorizontal: 14, paddingVertical: 8, borderRadius: 999, borderWidth: 1, borderColor: colors.line, backgroundColor: colors.white },
  chipOn: { backgroundColor: colors.green, borderColor: colors.green },
  chipText: { color: colors.ink, fontSize: 13, fontWeight: '600' },
  chipTextOn: { color: colors.white },
  summary: { backgroundColor: colors.white, borderRadius: 14, borderWidth: 1, borderColor: '#E8EAE1', padding: 16 },
  summaryValue: { color: colors.ink, fontSize: 24, fontWeight: '800' },
  summaryLabel: { color: colors.muted, fontSize: 12, marginTop: 2 },
  rule: { flexDirection: 'row', gap: 8, alignItems: 'flex-start' },
  ruleText: { flex: 1, color: colors.muted, fontSize: 12, lineHeight: 18 },
  grid: { gap: 12 },
  gridWide: { flexDirection: 'row', flexWrap: 'wrap', marginHorizontal: -6, gap: 0 },
  cell: {},
  cellWide: { width: '50%', padding: 6 },
  card: { backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1', padding: 16, gap: 8 },
  cardHead: { flexDirection: 'row', alignItems: 'flex-start', gap: 10 },
  amount: { color: colors.ink, fontSize: 20, fontWeight: '800', flexShrink: 1 },
  badge: { borderRadius: 999, paddingHorizontal: 9, paddingVertical: 4, marginLeft: 'auto' },
  badgeWarn: { backgroundColor: '#FFF4D6' },
  badgeWarnText: { color: '#7A5A10' },
  badgeMuted: { backgroundColor: '#EFF0EC' },
  badgeMutedText: { color: colors.muted },
  badgeText: { fontSize: 11, fontWeight: '700' },
  row: { flexDirection: 'row', alignItems: 'flex-start', gap: 8 },
  rowText: { flex: 1, color: colors.ink, fontSize: 13, lineHeight: 19 },
  primary: { flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: 6, backgroundColor: colors.green, borderRadius: 11, paddingHorizontal: 16, paddingVertical: 12 },
  primaryText: { color: colors.white, fontWeight: '700', fontSize: 14 },
  secondary: { alignItems: 'center', justifyContent: 'center', borderRadius: 11, paddingHorizontal: 16, paddingVertical: 12, borderWidth: 1, borderColor: colors.line, backgroundColor: colors.white },
  secondaryText: { color: colors.ink, fontWeight: '600' },
  busy: { opacity: 0.6 },
  confirm: { backgroundColor: '#FFF8E6', borderRadius: 12, padding: 12, gap: 10 },
  confirmText: { color: '#7A5A10', fontSize: 13, lineHeight: 19 },
  confirmButtons: { flexDirection: 'row', gap: 10 },
  ownerName: { color: colors.ink, fontSize: 16, fontWeight: '800' },
  ownerRight: { alignItems: 'flex-end' },
  toggle: { flexDirection: 'row', alignItems: 'center', gap: 4, alignSelf: 'flex-start', paddingVertical: 4 },
  toggleText: { color: colors.green, fontWeight: '700', fontSize: 13 },
  item: { flexDirection: 'row', alignItems: 'center', gap: 10, paddingVertical: 8, borderTopWidth: 1, borderColor: '#F0F1EA' },
  itemOff: { opacity: 0.55 },
  itemTitle: { color: colors.ink, fontSize: 13, fontWeight: '700' },
  itemAmount: { color: colors.ink, fontSize: 14, fontWeight: '800' },
});
