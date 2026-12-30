import React, { useCallback, useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Image, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Ionicons } from '@expo/vector-icons';
import { NativeStackScreenProps } from '@react-navigation/native-stack';
import { colors } from '../../constants/theme';
import { sportLabels } from '../../constants/sports';
import { RootRoutes } from '../../navigation/types';
import { bookingService } from '../../services/bookingService';
import { paymentService } from '../../services/paymentService';
import { BookingDetail } from '../../types/booking';
import { CheckoutResult } from '../../types/payment';
import { formatDay, formatPrice, formatTime } from '../../utils/format';

type Props = NativeStackScreenProps<RootRoutes, 'Payment'>;
/** waiting: đang chờ quét QR; failed: lần thanh toán vừa rồi thất bại (vẫn còn giữ chỗ). */
type Phase = 'loading' | 'waiting' | 'paid' | 'failed' | 'expired' | 'error';

const POLL_MS = 3000;

export default function PaymentScreen({ navigation, route }: Props) {
  const { bookingId } = route.params;
  const [phase, setPhase] = useState<Phase>('loading');
  const [checkout, setCheckout] = useState<CheckoutResult | null>(null);
  const [booking, setBooking] = useState<BookingDetail | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [simulating, setSimulating] = useState<'success' | 'fail' | null>(null);
  const [qrFailed, setQrFailed] = useState(false);
  const skew = useRef(0);
  const [now, setNow] = useState(Date.now());
  const phaseRef = useRef<Phase>('loading');
  phaseRef.current = phase;

  /** Đọc trạng thái booking (giống Cinema hỏi trạng thái mỗi 3 giây) và suy ra màn đang ở bước nào. */
  const refresh = useCallback(async () => {
    const detail = await bookingService.getBooking(bookingId);
    skew.current = Date.parse(detail.serverNow) - Date.now();
    setBooking(detail);
    if (detail.status === 'confirmed' || detail.status === 'completed') setPhase('paid');
    else if (detail.status === 'expired' || detail.status === 'cancelled') setPhase('expired');
    else if (detail.paymentStatus === 'failed' && phaseRef.current === 'waiting') setPhase('failed');
    return detail;
  }, [bookingId]);

  const start = useCallback(async () => {
    setPhase('loading');
    setError(null);
    setQrFailed(false);
    try {
      const result = await paymentService.startCheckout(bookingId);
      skew.current = Date.parse(result.serverNow) - Date.now();
      setCheckout(result);
      setPhase('waiting');
      await refresh();
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa tạo được hóa đơn thanh toán.');
      try {
        const detail = await refresh();
        if (detail.status === 'pending') setPhase('error');
      } catch {
        setPhase('error');
      }
    }
  }, [bookingId, refresh]);

  useEffect(() => { void start(); }, [start]);

  useEffect(() => {
    if (phase !== 'waiting') return;
    const poll = setInterval(() => { void refresh().catch(() => undefined); }, POLL_MS);
    const tick = setInterval(() => setNow(Date.now()), 1000);
    return () => { clearInterval(poll); clearInterval(tick); };
  }, [phase, refresh]);

  const expiresAt = checkout?.expiresAt ?? booking?.holdExpiresAt ?? null;
  const remainingMs = expiresAt ? Date.parse(expiresAt) - (now + skew.current) : 0;
  useEffect(() => {
    if (phase === 'waiting' && expiresAt && remainingMs <= 0) setPhase('expired');
  }, [phase, expiresAt, remainingMs]);

  async function simulate(success: boolean) {
    if (!checkout) return;
    setSimulating(success ? 'success' : 'fail');
    setError(null);
    try {
      await paymentService.simulate(checkout.billId, success);
      if (!success) setPhase('failed');
      await refresh();
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa giả lập được thanh toán.');
    } finally {
      setSimulating(null);
    }
  }

  function backToBooking() {
    const routes = navigation.getState().routes;
    if (routes.some(r => r.name === 'BookingHold')) navigation.popTo('BookingHold', { bookingId });
    else navigation.replace('BookingHold', { bookingId });
  }

  function chooseAgain() {
    if (!booking) return navigation.goBack();
    navigation.navigate('VenueDetail', { venueId: booking.venueId, name: booking.venueName, sport: booking.sport, date: booking.startAt.slice(0, 10) });
  }

  const seconds = Math.max(0, Math.ceil(remainingMs / 1000));
  const countdown = `${String(Math.floor(seconds / 60)).padStart(2, '0')}:${String(seconds % 60).padStart(2, '0')}`;
  const amount = checkout?.amount ?? booking?.price ?? 0;

  return (
    <SafeAreaView style={styles.safe}>
      <View style={styles.topBar}>
        <Pressable accessibilityRole="button" accessibilityLabel="Quay lại" hitSlop={8} style={styles.back}
          onPress={() => navigation.canGoBack() ? navigation.goBack() : navigation.navigate('Player')}>
          <Ionicons name="arrow-back" size={20} color={colors.green} />
        </Pressable>
        <Text accessibilityRole="header" style={styles.topTitle}>Thanh toán</Text>
      </View>

      <ScrollView contentContainerStyle={styles.scroll}>
        <View style={styles.page}>
          {booking && (
            <View style={styles.summary}>
              <View style={styles.flex}>
                <Text style={styles.venue} numberOfLines={1}>{booking.venueName}</Text>
                <Text style={styles.summaryText} numberOfLines={1}>
                  {booking.courtName} · {sportLabels[booking.sport]} · {formatDay(booking.startAt)} · {formatTime(booking.startAt)}–{formatTime(booking.endAt)}
                </Text>
              </View>
              <Text style={styles.summaryPrice}>{formatPrice(booking.price)}</Text>
            </View>
          )}

          {phase === 'loading' && (
            <View style={styles.card}><ActivityIndicator color={colors.green} /><Text style={styles.muted}>Đang tạo hóa đơn thanh toán…</Text></View>
          )}

          {phase === 'error' && (
            <View style={styles.card}>
              <Ionicons name="cloud-offline-outline" size={36} color={colors.error} />
              <Text accessibilityRole="alert" style={styles.errorTitle}>{error ?? 'Chưa tạo được hóa đơn thanh toán.'}</Text>
              <Pressable accessibilityRole="button" onPress={() => void start()} style={styles.primary}>
                <Text style={styles.primaryText}>Thử lại</Text>
              </Pressable>
            </View>
          )}

          {phase === 'waiting' && checkout && (
            <>
              <View style={styles.card}>
                <Text style={styles.label}>Số tiền cần trả</Text>
                <Text style={styles.amount}>{formatPrice(amount)}</Text>
                {qrFailed
                  ? <View style={styles.qrFallback}><Ionicons name="qr-code-outline" size={64} color={colors.muted} /><Text style={styles.muted}>Không tải được ảnh QR (cần Internet).</Text></View>
                  : <Image source={{ uri: checkout.qrUrl }} style={styles.qr} resizeMode="contain" accessibilityLabel="Mã QR thanh toán" onError={() => setQrFailed(true)} />}
                <Text style={styles.bill}>Mã hóa đơn: {checkout.billId}</Text>
                <View style={styles.waitingRow}>
                  <ActivityIndicator size="small" color={colors.green} />
                  <Text style={styles.muted}>Đang chờ thanh toán · còn </Text>
                  <Text accessibilityRole="timer" style={[styles.timer, seconds < 60 && styles.timerLow]}>{countdown}</Text>
                </View>
              </View>
              <View style={styles.demo}>
                <Text style={styles.demoLabel}>Dành cho demo (cổng thanh toán giả lập)</Text>
                <Pressable accessibilityRole="button" disabled={!!simulating} onPress={() => void simulate(true)} style={[styles.primary, !!simulating && styles.disabled]}>
                  {simulating === 'success' ? <ActivityIndicator color={colors.white} />
                    : <><Ionicons name="scan-outline" size={18} color={colors.white} /><Text style={styles.primaryText}>Giả lập khách đã quét QR</Text></>}
                </Pressable>
                <Pressable accessibilityRole="button" disabled={!!simulating} onPress={() => void simulate(false)} style={[styles.secondary, !!simulating && styles.disabled]}>
                  {simulating === 'fail' ? <ActivityIndicator color={colors.error} /> : <Text style={styles.failText}>Giả lập thanh toán thất bại</Text>}
                </Pressable>
              </View>
            </>
          )}

          {phase === 'paid' && (
            <View style={styles.card}>
              <Ionicons name="checkmark-circle" size={56} color={colors.green} />
              <Text style={styles.successTitle}>Thanh toán thành công</Text>
              <Text style={styles.muted}>Sân đã được xác nhận. Hẹn gặp bạn ở sân!</Text>
              <Text style={styles.amount}>{formatPrice(amount)}</Text>
              <Pressable accessibilityRole="button" onPress={backToBooking} style={styles.primary}>
                <Text style={styles.primaryText}>Xem chi tiết đặt sân</Text>
              </Pressable>
              {/* popTo: quay về bộ tab đang có thay vì chồng thêm một bộ tab mới lên màn thanh toán. */}
              <View style={styles.secondaryRow}>
                <Pressable accessibilityRole="button" onPress={() => navigation.popTo('Player', { screen: 'Home' })} style={[styles.secondary, styles.half]}>
                  <Ionicons name="home-outline" size={17} color={colors.ink} />
                  <Text style={styles.secondaryText}>Về trang chủ</Text>
                </Pressable>
                <Pressable accessibilityRole="button" onPress={() => navigation.popTo('Player', { screen: 'Bookings' })} style={[styles.secondary, styles.half]}>
                  <Ionicons name="calendar-outline" size={17} color={colors.ink} />
                  <Text style={styles.secondaryText}>Lịch đặt của tôi</Text>
                </Pressable>
              </View>
            </View>
          )}

          {phase === 'failed' && (
            <View style={styles.card}>
              <Ionicons name="close-circle" size={56} color={colors.error} />
              <Text style={styles.errorTitle}>Thanh toán không thành công</Text>
              <Text style={styles.muted}>Chỗ vẫn được giữ cho bạn tới khi hết giờ. Bạn có thể thanh toán lại.</Text>
              <Pressable accessibilityRole="button" onPress={() => void start()} style={styles.primary}>
                <Text style={styles.primaryText}>Thanh toán lại</Text>
              </Pressable>
            </View>
          )}

          {phase === 'expired' && (
            <View style={styles.card}>
              <Ionicons name="time-outline" size={56} color="#7A5A10" />
              <Text style={styles.warnTitle}>{booking?.status === 'cancelled' ? 'Lượt giữ chỗ đã hủy' : 'Đã hết thời gian giữ chỗ'}</Text>
              <Text style={styles.muted}>Khung giờ đã được nhả cho người khác. Bạn có thể chọn lại giờ chơi.</Text>
              <Pressable accessibilityRole="button" onPress={chooseAgain} style={styles.primary}>
                <Text style={styles.primaryText}>Chọn giờ khác</Text>
              </Pressable>
            </View>
          )}

          {!!error && phase !== 'error' && <Text accessibilityRole="alert" style={styles.errorText}>{error}</Text>}
        </View>
      </ScrollView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  flex: { flex: 1, minWidth: 0 },
  topBar: { flexDirection: 'row', alignItems: 'center', gap: 10, paddingHorizontal: 16, paddingVertical: 12, borderBottomWidth: 1, borderColor: colors.line, backgroundColor: colors.white },
  back: { padding: 4 },
  topTitle: { flex: 1, color: colors.ink, fontSize: 17, fontWeight: '800' },
  scroll: { padding: 18, paddingBottom: 40 },
  page: { width: '100%', maxWidth: 480, alignSelf: 'center', gap: 14 },
  summary: { flexDirection: 'row', alignItems: 'center', gap: 12, backgroundColor: colors.white, borderRadius: 14, borderWidth: 1, borderColor: '#E8EAE1', padding: 14 },
  venue: { color: colors.ink, fontSize: 15, fontWeight: '800' },
  summaryText: { color: colors.muted, fontSize: 13, marginTop: 2 },
  summaryPrice: { color: colors.ink, fontSize: 15, fontWeight: '800' },
  muted: { color: colors.muted, fontSize: 13, lineHeight: 19, textAlign: 'center' },
  card: { alignItems: 'center', gap: 10, backgroundColor: colors.white, borderRadius: 18, borderWidth: 1, borderColor: '#E8EAE1', padding: 22 },
  label: { color: colors.muted, fontSize: 13 },
  amount: { color: colors.ink, fontSize: 30, fontWeight: '800' },
  qr: { width: 220, height: 220, marginVertical: 6 },
  qrFallback: { width: 220, height: 220, alignItems: 'center', justifyContent: 'center', gap: 8, borderRadius: 12, backgroundColor: '#F5F5F1', padding: 16 },
  bill: { color: colors.ink, fontSize: 13, fontWeight: '600', fontVariant: ['tabular-nums'] },
  waitingRow: { flexDirection: 'row', alignItems: 'center', gap: 6 },
  timer: { color: colors.ink, fontSize: 15, fontWeight: '800', fontVariant: ['tabular-nums'] },
  timerLow: { color: colors.error },
  demo: { gap: 10, borderWidth: 1, borderStyle: 'dashed', borderColor: '#CBD8C9', borderRadius: 16, padding: 14 },
  demoLabel: { color: colors.muted, fontSize: 12, fontWeight: '700', textAlign: 'center' },
  primary: { alignSelf: 'stretch', flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: 8, backgroundColor: colors.green, borderRadius: 12, paddingVertical: 14, paddingHorizontal: 20 },
  primaryText: { color: colors.white, fontWeight: '700', fontSize: 15 },
  secondaryRow: { alignSelf: 'stretch', flexDirection: 'row', flexWrap: 'wrap', gap: 10 },
  half: { flex: 1, minWidth: 150, flexDirection: 'row', gap: 6 },
  secondary: { alignSelf: 'stretch', alignItems: 'center', justifyContent: 'center', borderRadius: 12, paddingVertical: 13, paddingHorizontal: 20, borderWidth: 1, borderColor: colors.line, backgroundColor: colors.white },
  secondaryText: { color: colors.ink, fontWeight: '600' },
  failText: { color: colors.error, fontWeight: '700' },
  disabled: { opacity: 0.6 },
  successTitle: { color: colors.green, fontSize: 19, fontWeight: '800' },
  errorTitle: { color: colors.error, fontSize: 16, fontWeight: '800', textAlign: 'center' },
  warnTitle: { color: '#7A5A10', fontSize: 17, fontWeight: '800', textAlign: 'center' },
  errorText: { color: colors.error, fontSize: 13, textAlign: 'center' },
});
