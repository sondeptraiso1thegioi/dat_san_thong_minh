import React, { useCallback, useEffect, useState } from 'react';
import { ActivityIndicator, Image, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Ionicons } from '@expo/vector-icons';
import { NativeStackScreenProps } from '@react-navigation/native-stack';
import { colors } from '../../constants/theme';
import { RootRoutes } from '../../navigation/types';
import { paymentService } from '../../services/paymentService';
import { vipService } from '../../services/vipService';
import { OwnerVipOverview, OwnerVipPurchase, VipCheckout, VipPaymentStatus } from '../../types/vip';
import { formatDateTime, formatPrice } from '../../utils/format';

type Props = NativeStackScreenProps<RootRoutes, 'OwnerVip'>;
/** choose: chọn gói; waiting: đã có hóa đơn, chờ quét QR. */
type Phase = 'loading' | 'choose' | 'creating' | 'waiting' | 'paid' | 'failed' | 'error';

const POLL_MS = 3000;
const benefits = [
  'Hiện ở mục "Sân nổi bật" trên Trang chủ của người chơi trong bán kính mặc định.',
  'Có huy hiệu VIP trên thẻ sân, bản đồ Tìm sân và kết quả Gợi ý AI.',
  'Thứ tự xếp hạng của Gợi ý AI giữ nguyên để công bằng với người chơi.',
];

/** Chủ sân mua hoặc gia hạn gói VIP cho một cụm sân; thanh toán qua cổng giả lập giống đặt sân. */
export default function OwnerVipScreen({ navigation, route }: Props) {
  const { venueId, name } = route.params;
  const [phase, setPhase] = useState<Phase>('loading');
  const [overview, setOverview] = useState<OwnerVipOverview | null>(null);
  const [planId, setPlanId] = useState<string | null>(null);
  const [checkout, setCheckout] = useState<VipCheckout | null>(null);
  const [result, setResult] = useState<VipPaymentStatus | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [simulating, setSimulating] = useState<'success' | 'fail' | null>(null);
  const [qrFailed, setQrFailed] = useState(false);

  const load = useCallback(async () => {
    setError(null);
    try {
      const data = await vipService.getOverview(venueId);
      setOverview(data);
      setPlanId(current => (current && data.plans.some(p => p.id === current) ? current : data.plans[data.plans.length - 1]?.id ?? null));
      setPhase(p => (p === 'loading' || p === 'error' ? 'choose' : p));
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa tải được thông tin VIP.');
      setPhase(p => (p === 'loading' ? 'error' : p));
    }
  }, [venueId]);
  useEffect(() => { void load(); }, [load]);

  /** Hỏi trạng thái mỗi 3 giây khi đang chờ khách quét QR. */
  const refresh = useCallback(async () => {
    if (!checkout) return;
    const status = await vipService.getPayment(checkout.paymentId);
    if (status.status === 'paid') { setResult(status); setPhase('paid'); void load(); }
    else if (status.status === 'failed') { setResult(status); setPhase('failed'); }
  }, [checkout, load]);

  useEffect(() => {
    if (phase !== 'waiting') return;
    const poll = setInterval(() => { void refresh().catch(() => undefined); }, POLL_MS);
    return () => clearInterval(poll);
  }, [phase, refresh]);

  async function buy() {
    if (!planId) return;
    setPhase('creating');
    setError(null);
    setQrFailed(false);
    try {
      setCheckout(await vipService.purchase(venueId, planId));
      setPhase('waiting');
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa tạo được hóa đơn VIP.');
      setPhase('choose');
    }
  }

  async function simulate(success: boolean) {
    if (!checkout) return;
    setSimulating(success ? 'success' : 'fail');
    setError(null);
    try {
      await paymentService.simulate(checkout.billId, success);
      await refresh();
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa giả lập được thanh toán.');
    } finally {
      setSimulating(null);
    }
  }

  function backToPlans() {
    setCheckout(null);
    setResult(null);
    setError(null);
    setPhase('choose');
    void load();
  }

  const plan = overview?.plans.find(p => p.id === planId) ?? null;

  return (
    <SafeAreaView style={styles.safe}>
      <View style={styles.topBar}>
        <Pressable accessibilityRole="button" accessibilityLabel="Quay lại" hitSlop={8} style={styles.back}
          onPress={() => navigation.canGoBack() ? navigation.goBack() : navigation.navigate('Owner')}>
          <Ionicons name="arrow-back" size={20} color={colors.green} />
        </Pressable>
        <Text accessibilityRole="header" style={styles.topTitle} numberOfLines={1}>Gói VIP · {overview?.venueName ?? name}</Text>
      </View>

      <ScrollView contentContainerStyle={styles.scroll}>
        <View style={styles.page}>
          {phase === 'loading' && <View style={styles.card}><ActivityIndicator color={colors.green} /></View>}

          {phase === 'error' && (
            <View style={styles.card}>
              <Ionicons name="cloud-offline-outline" size={36} color={colors.error} />
              <Text accessibilityRole="alert" style={styles.errorTitle}>{error}</Text>
              <Pressable accessibilityRole="button" onPress={() => { setPhase('loading'); void load(); }} style={styles.primary}>
                <Text style={styles.primaryText}>Thử lại</Text>
              </Pressable>
            </View>
          )}

          {overview && (phase === 'choose' || phase === 'creating') && (
            <>
              <VipStatus overview={overview} />

              <View style={styles.panel}>
                <Text style={styles.panelTitle}>Quyền lợi</Text>
                {benefits.map(text => (
                  <View key={text} style={styles.benefit}>
                    <Ionicons name="star" size={13} color="#B8860B" style={styles.benefitIcon} />
                    <Text style={styles.benefitText}>{text}</Text>
                  </View>
                ))}
              </View>

              {!overview.canBuy ? (
                <View style={styles.notice}>
                  <Ionicons name="information-circle-outline" size={18} color="#7A5A10" />
                  <Text style={styles.noticeText}>Cụm sân cần được quản trị viên duyệt trước khi mua gói VIP.</Text>
                </View>
              ) : overview.plans.length === 0 ? (
                <View style={styles.notice}>
                  <Ionicons name="information-circle-outline" size={18} color="#7A5A10" />
                  <Text style={styles.noticeText}>Hiện chưa có gói VIP nào đang bán.</Text>
                </View>
              ) : (
                <View style={styles.panel}>
                  <Text style={styles.panelTitle}>{overview.paidUntil ? 'Gia hạn thêm' : 'Chọn gói'}</Text>
                  {overview.plans.map(p => {
                    const selected = p.id === planId;
                    return (
                      <Pressable key={p.id} accessibilityRole="radio" aria-checked={selected} onPress={() => setPlanId(p.id)}
                        style={[styles.plan, selected && styles.planOn]}>
                        <Ionicons name={selected ? 'radio-button-on' : 'radio-button-off'} size={20} color={selected ? colors.green : colors.muted} />
                        <View style={styles.flex}>
                          <Text style={styles.planName}>{p.name}</Text>
                          <Text style={styles.planSub}>{p.durationDays} ngày · khoảng {formatPrice(Math.round(p.price / p.durationDays))}/ngày</Text>
                        </View>
                        <Text style={styles.planPrice}>{formatPrice(p.price)}</Text>
                      </Pressable>
                    );
                  })}
                  {overview.paidUntil && <Text style={styles.hint}>Gói mới sẽ nối tiếp sau ngày {formatDateTime(overview.paidUntil)}.</Text>}
                  <Pressable accessibilityRole="button" disabled={!plan || phase === 'creating'} onPress={() => void buy()}
                    style={[styles.primary, (!plan || phase === 'creating') && styles.disabled]}>
                    {phase === 'creating' ? <ActivityIndicator color={colors.white} />
                      : <><Ionicons name="qr-code-outline" size={18} color={colors.white} /><Text style={styles.primaryText}>Thanh toán {plan ? formatPrice(plan.price) : ''}</Text></>}
                  </Pressable>
                </View>
              )}

              <History purchases={overview.purchases} now={overview.serverNow} />
            </>
          )}

          {phase === 'waiting' && checkout && (
            <>
              <View style={styles.card}>
                <Text style={styles.label}>{checkout.planName} · {checkout.venueName}</Text>
                <Text style={styles.amount}>{formatPrice(checkout.amount)}</Text>
                {qrFailed
                  ? <View style={styles.qrFallback}><Ionicons name="qr-code-outline" size={64} color={colors.muted} /><Text style={styles.muted}>Không tải được ảnh QR (cần Internet).</Text></View>
                  : <Image source={{ uri: checkout.qrUrl }} style={styles.qr} resizeMode="contain" accessibilityLabel="Mã QR thanh toán" onError={() => setQrFailed(true)} />}
                <Text style={styles.bill}>Mã hóa đơn: {checkout.billId}</Text>
                <View style={styles.waitingRow}>
                  <ActivityIndicator size="small" color={colors.green} />
                  <Text style={styles.muted}>Đang chờ thanh toán…</Text>
                </View>
              </View>
              <View style={styles.demo}>
                <Text style={styles.demoLabel}>Dành cho demo (cổng thanh toán giả lập)</Text>
                <Pressable accessibilityRole="button" disabled={!!simulating} onPress={() => void simulate(true)} style={[styles.primary, !!simulating && styles.disabled]}>
                  {simulating === 'success' ? <ActivityIndicator color={colors.white} />
                    : <><Ionicons name="scan-outline" size={18} color={colors.white} /><Text style={styles.primaryText}>Giả lập đã quét QR</Text></>}
                </Pressable>
                <Pressable accessibilityRole="button" disabled={!!simulating} onPress={() => void simulate(false)} style={[styles.secondary, !!simulating && styles.disabled]}>
                  {simulating === 'fail' ? <ActivityIndicator color={colors.error} /> : <Text style={styles.failText}>Giả lập thanh toán thất bại</Text>}
                </Pressable>
              </View>
              <Pressable accessibilityRole="button" onPress={backToPlans} style={styles.ghost}><Text style={styles.ghostText}>Chọn gói khác</Text></Pressable>
            </>
          )}

          {phase === 'paid' && (
            <View style={styles.card}>
              <Ionicons name="star" size={52} color="#B8860B" />
              <Text style={styles.successTitle}>Đã kích hoạt VIP</Text>
              {result?.startAt && result.endAt && (
                <Text style={styles.muted}>{checkout?.venueName} là sân VIP từ {formatDateTime(result.startAt)} đến {formatDateTime(result.endAt)}.</Text>
              )}
              <Pressable accessibilityRole="button" onPress={backToPlans} style={styles.primary}><Text style={styles.primaryText}>Xong</Text></Pressable>
            </View>
          )}

          {phase === 'failed' && (
            <View style={styles.card}>
              <Ionicons name="close-circle" size={52} color={colors.error} />
              <Text style={styles.errorTitle}>Thanh toán không thành công</Text>
              <Text style={styles.muted}>Gói VIP chưa được kích hoạt. Bạn có thể chọn gói và thanh toán lại.</Text>
              <Pressable accessibilityRole="button" onPress={backToPlans} style={styles.primary}><Text style={styles.primaryText}>Chọn lại gói</Text></Pressable>
            </View>
          )}

          {!!error && phase !== 'error' && <Text accessibilityRole="alert" style={styles.errorText}>{error}</Text>}
        </View>
      </ScrollView>
    </SafeAreaView>
  );
}

function VipStatus({ overview }: { overview: OwnerVipOverview }) {
  const { activeUntil, paidUntil } = overview;
  const queued = !!(paidUntil && activeUntil && paidUntil !== activeUntil);
  return (
    <View style={[styles.status, activeUntil ? styles.statusOn : styles.statusOff]}>
      <Ionicons name={activeUntil ? 'star' : 'star-outline'} size={22} color={activeUntil ? '#B8860B' : colors.muted} />
      <View style={styles.flex}>
        <Text style={styles.statusTitle}>{activeUntil ? 'Đang là sân VIP' : paidUntil ? 'Đã mua VIP, chưa tới ngày bắt đầu' : 'Chưa có VIP'}</Text>
        <Text style={styles.statusText}>
          {activeUntil ? `Hết hạn ${formatDateTime(activeUntil)}${queued && paidUntil ? ` · đã gia hạn đến ${formatDateTime(paidUntil)}` : ''}`
            : paidUntil ? `VIP đến ${formatDateTime(paidUntil)}` : 'Mua gói để sân được ưu tiên hiển thị với người chơi.'}
        </Text>
      </View>
    </View>
  );
}

const statusLabels: Record<OwnerVipPurchase['status'], string> = {
  pending: 'Chờ thanh toán', active: 'Đang hiệu lực', expired: 'Đã hết hạn', cancelled: 'Đã hủy',
};

function History({ purchases, now }: { purchases: OwnerVipPurchase[]; now: string }) {
  if (purchases.length === 0) return null;
  return (
    <View style={styles.panel}>
      <Text style={styles.panelTitle}>Lịch sử mua</Text>
      {purchases.map(p => {
        const upcoming = p.status === 'active' && !!p.startAt && Date.parse(p.startAt) > Date.parse(now);
        return (
          <View key={p.subscriptionId} style={styles.historyRow}>
            <View style={styles.flex}>
              <Text style={styles.historyName}>{p.planName}{p.amount ? ` · ${formatPrice(p.amount)}` : ''}</Text>
              <Text style={styles.historySub}>
                {p.startAt && p.endAt ? `${formatDateTime(p.startAt)} → ${formatDateTime(p.endAt)}` : `Tạo lúc ${formatDateTime(p.createdAt)}`}
              </Text>
            </View>
            <Text style={[styles.historyStatus, p.status === 'active' && styles.historyActive]}>{upcoming ? 'Chờ tới lượt' : statusLabels[p.status]}</Text>
          </View>
        );
      })}
    </View>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  flex: { flex: 1, minWidth: 0 },
  topBar: { flexDirection: 'row', alignItems: 'center', gap: 10, paddingHorizontal: 16, paddingVertical: 12, borderBottomWidth: 1, borderColor: colors.line, backgroundColor: colors.white },
  back: { padding: 4 },
  topTitle: { flex: 1, color: colors.ink, fontSize: 17, fontWeight: '800' },
  scroll: { padding: 18, paddingBottom: 40 },
  page: { width: '100%', maxWidth: 560, alignSelf: 'center', gap: 14 },
  status: { flexDirection: 'row', alignItems: 'center', gap: 12, borderRadius: 16, padding: 16 },
  statusOn: { backgroundColor: '#FFF5D6' },
  statusOff: { backgroundColor: colors.white, borderWidth: 1, borderColor: '#E8EAE1' },
  statusTitle: { color: colors.ink, fontSize: 16, fontWeight: '800' },
  statusText: { color: colors.muted, fontSize: 13, lineHeight: 19, marginTop: 2 },
  panel: { backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1', padding: 16, gap: 10 },
  panelTitle: { color: colors.ink, fontSize: 15, fontWeight: '800' },
  benefit: { flexDirection: 'row', gap: 8, alignItems: 'flex-start' },
  benefitIcon: { marginTop: 3 },
  benefitText: { color: colors.ink, fontSize: 13, lineHeight: 19, flex: 1 },
  notice: { flexDirection: 'row', gap: 8, backgroundColor: '#FFF6DF', borderRadius: 12, padding: 12, alignItems: 'flex-start' },
  noticeText: { color: '#7A5A10', fontSize: 13, lineHeight: 19, flex: 1 },
  plan: { flexDirection: 'row', alignItems: 'center', gap: 10, borderWidth: 1, borderColor: colors.line, borderRadius: 12, padding: 12 },
  planOn: { borderColor: colors.green, backgroundColor: colors.greenLight },
  planName: { color: colors.ink, fontSize: 15, fontWeight: '700' },
  planSub: { color: colors.muted, fontSize: 12, marginTop: 2 },
  planPrice: { color: colors.ink, fontSize: 15, fontWeight: '800' },
  hint: { color: colors.muted, fontSize: 12, lineHeight: 18 },
  card: { alignItems: 'center', gap: 10, backgroundColor: colors.white, borderRadius: 18, borderWidth: 1, borderColor: '#E8EAE1', padding: 22 },
  label: { color: colors.muted, fontSize: 13, textAlign: 'center' },
  amount: { color: colors.ink, fontSize: 30, fontWeight: '800' },
  qr: { width: 220, height: 220, marginVertical: 6 },
  qrFallback: { width: 220, height: 220, alignItems: 'center', justifyContent: 'center', gap: 8, borderRadius: 12, backgroundColor: '#F5F5F1', padding: 16 },
  bill: { color: colors.ink, fontSize: 13, fontWeight: '600', fontVariant: ['tabular-nums'] },
  waitingRow: { flexDirection: 'row', alignItems: 'center', gap: 6 },
  muted: { color: colors.muted, fontSize: 13, lineHeight: 19, textAlign: 'center' },
  demo: { gap: 10, borderWidth: 1, borderStyle: 'dashed', borderColor: '#CBD8C9', borderRadius: 16, padding: 14 },
  demoLabel: { color: colors.muted, fontSize: 12, fontWeight: '700', textAlign: 'center' },
  primary: { alignSelf: 'stretch', flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: 8, backgroundColor: colors.green, borderRadius: 12, paddingVertical: 14, paddingHorizontal: 20 },
  primaryText: { color: colors.white, fontWeight: '700', fontSize: 15 },
  secondary: { alignSelf: 'stretch', alignItems: 'center', justifyContent: 'center', borderRadius: 12, paddingVertical: 13, paddingHorizontal: 20, borderWidth: 1, borderColor: colors.line, backgroundColor: colors.white },
  failText: { color: colors.error, fontWeight: '700' },
  ghost: { alignSelf: 'center', padding: 10 },
  ghostText: { color: colors.muted, fontWeight: '700' },
  disabled: { opacity: 0.6 },
  successTitle: { color: colors.green, fontSize: 19, fontWeight: '800' },
  errorTitle: { color: colors.error, fontSize: 16, fontWeight: '800', textAlign: 'center' },
  errorText: { color: colors.error, fontSize: 13, textAlign: 'center' },
  historyRow: { flexDirection: 'row', alignItems: 'center', gap: 10, paddingVertical: 8, borderTopWidth: 1, borderColor: '#F0F1EA' },
  historyName: { color: colors.ink, fontSize: 14, fontWeight: '600' },
  historySub: { color: colors.muted, fontSize: 12, marginTop: 2 },
  historyStatus: { color: colors.muted, fontSize: 12, fontWeight: '700' },
  historyActive: { color: colors.green },
});
