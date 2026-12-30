import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { ActivityIndicator, Linking, Pressable, RefreshControl, ScrollView, type ScrollViewInstance, StyleSheet, Text, useWindowDimensions, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Ionicons } from '@expo/vector-icons';
import { CompositeScreenProps, useFocusEffect } from '@react-navigation/native';
import { BottomTabScreenProps } from '@react-navigation/bottom-tabs';
import { NativeStackScreenProps } from '@react-navigation/native-stack';
import SportIcon from '../../components/SportIcon';
import { WIDE_LAYOUT } from '../../components/AppTabBar';
import { colors } from '../../constants/theme';
import { environmentLabels, sportLabels } from '../../constants/sports';
import { OwnerTabRoutes, RootRoutes } from '../../navigation/types';
import { ownerReportService } from '../../services/ownerReportService';
import { OwnerBookingStatus, OwnerSchedule, OwnerScheduleBooking, OwnerScheduleCourt, OwnerUpcomingBooking } from '../../types/ownerReport';
import { formatDay, formatHour, formatIsoDay, formatPrice, formatTime, givenName, shiftIsoDate, todayIso } from '../../utils/format';
import { statusInfo } from './OwnerVenuesScreen';

type Props = CompositeScreenProps<BottomTabScreenProps<OwnerTabRoutes, 'OwnerBookings'>, NativeStackScreenProps<RootRoutes>>;
type Mode = 'day' | 'upcoming';

const CELL = 64;
const NAME_COL = 124;

export const bookingStatusInfo: Record<OwnerBookingStatus, { label: string; color: string; background: string }> = {
  pending: { label: 'Đang giữ chỗ', color: '#7A5A10', background: '#FFF4D6' },
  confirmed: { label: 'Đã thanh toán', color: colors.white, background: colors.green },
  completed: { label: 'Đã chơi', color: colors.ink, background: '#DDE5D9' },
};

export default function OwnerBookingsScreen({ navigation }: Props) {
  const { width } = useWindowDimensions();
  const wide = width >= WIDE_LAYOUT;
  const [mode, setMode] = useState<Mode>('day');
  const [venueId, setVenueId] = useState<string | null>(null);
  const [date, setDate] = useState<string>(todayIso());
  const [schedule, setSchedule] = useState<OwnerSchedule | null>(null);
  const [upcoming, setUpcoming] = useState<OwnerUpcomingBooking[] | null>(null);
  const [selected, setSelected] = useState<OwnerScheduleBooking | null>(null);
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const today = schedule ? todayIso(new Date(schedule.serverNow)) : todayIso();

  const load = useCallback(async () => {
    setError(null);
    try {
      const [day, next] = await Promise.all([
        ownerReportService.getSchedule(venueId, date),
        ownerReportService.getUpcoming(venueId),
      ]);
      setSchedule(day);
      setUpcoming(next);
      if (!venueId && day.venueId) setVenueId(day.venueId);
      setSelected(current => current && day.courts.flatMap(c => c.bookings).find(b => b.id === current.id) || null);
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa tải được lịch đặt sân.');
    } finally {
      setLoading(false);
    }
  }, [venueId, date]);

  useEffect(() => { setLoading(true); void load(); }, [load]);
  // Quay lại tab này thì tải lại, vì người chơi có thể vừa đặt hoặc hủy.
  const firstFocus = useRef(true);
  useFocusEffect(useCallback(() => {
    if (firstFocus.current) { firstFocus.current = false; return; }
    void load();
  }, [load]));

  const venue = schedule?.venues.find(v => v.id === (venueId ?? schedule.venueId)) ?? null;
  const fill = schedule && schedule.summary.openHours > 0 ? Math.round((schedule.summary.bookedHours / schedule.summary.openHours) * 100) : 0;
  const upcomingForVenue = useMemo(() => upcoming ?? [], [upcoming]);

  function chooseVenue(id: string) {
    if (id === venueId) return;
    setSelected(null);
    setVenueId(id);
  }

  function moveDay(days: number) {
    setSelected(null);
    setDate(current => shiftIsoDate(current, days));
  }

  return (
    <SafeAreaView style={styles.safe} edges={wide ? [] : ['top']}>
      <ScrollView
        contentContainerStyle={[styles.scroll, wide && styles.scrollWide]}
        refreshControl={<RefreshControl refreshing={refreshing} onRefresh={async () => { setRefreshing(true); await load(); setRefreshing(false); }} tintColor={colors.green} />}
      >
        <View style={styles.page}>
          <Text style={styles.kicker}>CHỦ SÂN</Text>
          <Text accessibilityRole="header" style={styles.title}>Lịch đặt sân</Text>

          {loading && !schedule && <View style={styles.center}><ActivityIndicator color={colors.green} /></View>}
          {error && !schedule && (
            <View style={styles.center}>
              <Text style={styles.errorText}>{error}</Text>
              <Pressable accessibilityRole="button" onPress={() => { setLoading(true); void load(); }} style={styles.primary}><Text style={styles.primaryText}>Thử lại</Text></Pressable>
            </View>
          )}

          {schedule && schedule.venues.length === 0 && (
            <View style={styles.empty}>
              <Ionicons name="calendar-outline" size={36} color={colors.muted} />
              <Text style={styles.emptyTitle}>Bạn chưa có cụm sân nào</Text>
              <Text style={styles.muted}>Đăng ký cụm sân và chờ quản trị viên duyệt, người chơi đặt sân sẽ hiện ở đây.</Text>
              <Pressable accessibilityRole="button" onPress={() => navigation.navigate('Venues')} style={styles.primary}><Text style={styles.primaryText}>Đến Cụm sân của tôi</Text></Pressable>
            </View>
          )}

          {schedule && schedule.venues.length > 0 && (
            <>
              {schedule.venues.length > 1 && (
                <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={styles.chips}>
                  {schedule.venues.map(v => {
                    const active = v.id === venue?.id;
                    return (
                      <Pressable key={v.id} accessibilityRole="button" accessibilityState={{ selected: active }} onPress={() => chooseVenue(v.id)}
                        style={[styles.chip, active && styles.chipOn]}>
                        <Text style={[styles.chipText, active && styles.chipTextOn]} numberOfLines={1}>{v.name}</Text>
                      </Pressable>
                    );
                  })}
                </ScrollView>
              )}
              {venue && venue.status !== 'approved' && (
                <View style={[styles.notice, { backgroundColor: statusInfo[venue.status].background }]}>
                  <Ionicons name={statusInfo[venue.status].icon} size={16} color={statusInfo[venue.status].color} />
                  <Text style={[styles.noticeText, { color: statusInfo[venue.status].color }]}>
                    {statusInfo[venue.status].label}: người chơi chưa đặt được cụm sân này.
                  </Text>
                </View>
              )}

              <View style={styles.segment}>
                {(['day', 'upcoming'] as Mode[]).map(m => (
                  <Pressable key={m} accessibilityRole="tab" accessibilityState={{ selected: mode === m }} onPress={() => setMode(m)}
                    style={[styles.segmentItem, mode === m && styles.segmentOn]}>
                    <Text style={[styles.segmentText, mode === m && styles.segmentTextOn]}>
                      {m === 'day' ? 'Theo ngày' : `Sắp tới${upcoming ? ` (${upcomingForVenue.length})` : ''}`}
                    </Text>
                  </Pressable>
                ))}
              </View>

              {mode === 'day' && (
                <>
                  <View style={styles.dateRow}>
                    <Pressable accessibilityRole="button" accessibilityLabel="Ngày trước" onPress={() => moveDay(-1)} style={styles.dateArrow}>
                      <Ionicons name="chevron-back" size={18} color={colors.green} />
                    </Pressable>
                    <Text style={styles.dateLabel}>{formatIsoDay(schedule.date, today)}</Text>
                    <Pressable accessibilityRole="button" accessibilityLabel="Ngày sau" onPress={() => moveDay(1)} style={styles.dateArrow}>
                      <Ionicons name="chevron-forward" size={18} color={colors.green} />
                    </Pressable>
                    {schedule.date !== today && (
                      <Pressable accessibilityRole="button" onPress={() => { setSelected(null); setDate(today); }} style={styles.todayButton}>
                        <Text style={styles.todayText}>Hôm nay</Text>
                      </Pressable>
                    )}
                    {loading && <ActivityIndicator size="small" color={colors.green} />}
                  </View>

                  <View style={styles.stats}>
                    <Stat value={String(schedule.summary.bookings)} label="Lượt đặt" />
                    <Stat value={`${fill}%`} label={`Lấp đầy · ${schedule.summary.bookedHours}/${schedule.summary.openHours} giờ`} />
                    <Stat value={formatPrice(schedule.summary.confirmedAmount)} label="Đã thanh toán" />
                    {schedule.summary.pendingHolds > 0 && <Stat value={String(schedule.summary.pendingHolds)} label="Đang giữ chỗ" />}
                  </View>

                  <View style={styles.card}>
                    <View style={styles.legend}>
                      {(['confirmed', 'pending', 'completed'] as OwnerBookingStatus[]).map(s => (
                        <View key={s} style={styles.legendItem}>
                          <View style={[styles.legendBox, { backgroundColor: bookingStatusInfo[s].background }]} />
                          <Text style={styles.legendText}>{bookingStatusInfo[s].label}</Text>
                        </View>
                      ))}
                    </View>
                    {schedule.courts.length === 0
                      ? <Text style={styles.muted}>Cụm sân chưa có sân con đang hoạt động.</Text>
                      : <Grid schedule={schedule} selectedId={selected?.id ?? null} onSelect={setSelected} />}
                    {schedule.summary.bookings === 0 && schedule.courts.length > 0 && (
                      <Text style={styles.muted}>Chưa có lượt đặt nào trong ngày này.</Text>
                    )}
                  </View>

                  {selected && (
                    <BookingCard
                      booking={selected}
                      court={schedule.courts.find(c => c.bookings.some(b => b.id === selected.id)) ?? null}
                      onClose={() => setSelected(null)}
                    />
                  )}
                </>
              )}

              {mode === 'upcoming' && (
                <View style={styles.list}>
                  {upcomingForVenue.length === 0 && <View style={styles.card}><Text style={styles.muted}>Chưa có lượt đặt nào sắp tới ở cụm sân này.</Text></View>}
                  {upcomingForVenue.map(b => <UpcomingRow key={b.id} booking={b} />)}
                </View>
              )}
              {!!error && <Text accessibilityRole="alert" style={styles.errorText}>{error}</Text>}
            </>
          )}
        </View>
      </ScrollView>
    </SafeAreaView>
  );
}

function Stat({ value, label }: { value: string; label: string }) {
  return (
    <View style={styles.stat}>
      <Text style={styles.statValue} numberOfLines={1}>{value}</Text>
      <Text style={styles.statLabel} numberOfLines={2}>{label}</Text>
    </View>
  );
}

/** Lưới giờ × sân con; mỗi booking là một khối trải đúng số giờ đã đặt. */
function Grid({ schedule, selectedId, onSelect }: { schedule: OwnerSchedule; selectedId: string | null; onSelect: (b: OwnerScheduleBooking) => void }) {
  const first = schedule.hours[0] ?? 0;
  const index = (hour: number) => schedule.hours.indexOf(hour) >= 0 ? schedule.hours.indexOf(hour) : hour - first;
  // Đổi ngày/cụm sân thì cuộn tới booking sớm nhất trong ngày để màn hẹp không giấu mất lượt đặt buổi tối.
  const scroller = useRef<ScrollViewInstance>(null);
  const key = `${schedule.venueId}|${schedule.date}`;
  const earliest = Math.min(...schedule.courts.flatMap(c => c.bookings.map(b => b.startHour)));
  useEffect(() => {
    const x = Number.isFinite(earliest) ? Math.max(0, index(earliest) - 1) * CELL : 0;
    const timer = setTimeout(() => scroller.current?.scrollTo({ x, animated: false }), 0);
    return () => clearTimeout(timer);
    // Chỉ cuộn khi đổi ngày/cụm sân, không cuộn lại mỗi lần tải lại cùng ngày.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key]);
  return (
    <View style={styles.grid}>
      <View style={{ width: NAME_COL }}>
        <View style={styles.headCell} />
        {schedule.courts.map(c => (
          <View key={c.id} style={styles.nameCell}>
            <View style={styles.row}>
              <SportIcon sport={c.sport} size={14} color={colors.green} />
              <Text style={styles.courtName} numberOfLines={1}>{c.name}</Text>
            </View>
            <Text style={styles.courtEnv} numberOfLines={1}>{c.isActive ? environmentLabels[c.environment] : 'Đã ngừng hoạt động'}</Text>
          </View>
        ))}
      </View>
      <ScrollView ref={scroller} horizontal showsHorizontalScrollIndicator>
        <View>
          <View style={styles.gridRow}>
            {schedule.hours.map(h => <View key={h} style={styles.headCell}><Text style={styles.headText}>{formatHour(h)}</Text></View>)}
          </View>
          {schedule.courts.map(court => (
            <View key={court.id} style={[styles.gridRow, styles.courtRow]}>
              {schedule.hours.map(h => <View key={h} style={styles.emptyCell} />)}
              {court.bookings.map(b => {
                const info = bookingStatusInfo[b.status];
                const active = b.id === selectedId;
                return (
                  <Pressable key={b.id} accessibilityRole="button"
                    accessibilityLabel={`${court.name} ${formatHour(b.startHour)}–${formatHour(b.startHour + b.hours)}, ${b.playerName}, ${info.label}`}
                    onPress={() => onSelect(b)}
                    style={[styles.block, { left: index(b.startHour) * CELL, width: b.hours * CELL - 6, backgroundColor: info.background }, active && styles.blockActive]}>
                    <Text style={[styles.blockName, { color: info.color }]} numberOfLines={1}>{b.hours > 1 ? b.playerName : givenName(b.playerName)}</Text>
                    <Text style={[styles.blockTime, { color: info.color }]} numberOfLines={1}>{b.hours > 1 ? `${formatHour(b.startHour)}–${formatHour(b.startHour + b.hours)}` : formatHour(b.startHour)}</Text>
                  </Pressable>
                );
              })}
            </View>
          ))}
        </View>
      </ScrollView>
    </View>
  );
}

const paymentLabels: Record<string, string> = {
  pending: 'Chờ thanh toán', paid: 'Đã thanh toán', failed: 'Thanh toán thất bại', refund_pending: 'Chờ hoàn tiền', refunded: 'Đã hoàn tiền',
};

function BookingCard({ booking, court, onClose }: { booking: OwnerScheduleBooking; court: OwnerScheduleCourt | null; onClose: () => void }) {
  const info = bookingStatusInfo[booking.status];
  return (
    <View style={styles.card}>
      <View style={styles.cardHead}>
        <Text style={styles.cardTitle}>Lượt đặt #{booking.id}</Text>
        <View style={[styles.badge, { backgroundColor: info.background }]}><Text style={[styles.badgeText, { color: info.color }]}>{info.label}</Text></View>
        <Pressable accessibilityRole="button" accessibilityLabel="Đóng" onPress={onClose} hitSlop={8}><Ionicons name="close" size={20} color={colors.muted} /></Pressable>
      </View>
      <Detail icon="person-outline" label="Người đặt" value={booking.playerName} />
      {booking.playerPhone && (
        <View style={styles.detailRow}>
          <Ionicons name="call-outline" size={16} color={colors.green} />
          <Text style={styles.detailLabel}>SĐT</Text>
          <Text style={styles.detailValue}>{booking.playerPhone}</Text>
          <Pressable accessibilityRole="link" onPress={() => void Linking.openURL(`tel:${booking.playerPhone}`)} style={styles.callButton}>
            <Text style={styles.callText}>Gọi</Text>
          </Pressable>
        </View>
      )}
      {court && <Detail icon="tennisball-outline" label="Sân" value={`${court.name} · ${sportLabels[court.sport]}`} />}
      <Detail icon="time-outline" label="Giờ" value={`${formatDay(booking.startAt)} · ${formatTime(booking.startAt)}–${formatTime(booking.endAt)} (${booking.hours} giờ)`} />
      <Detail icon="cash-outline" label="Tiền" value={`${formatPrice(booking.price)}${booking.paymentStatus ? ` · ${paymentLabels[booking.paymentStatus] ?? booking.paymentStatus}` : ''}`} />
      {booking.status === 'pending' && booking.holdExpiresAt && (
        <Text style={styles.muted}>Người chơi đang giữ chỗ tới {formatTime(booking.holdExpiresAt)}; không thanh toán thì khung giờ sẽ tự nhả.</Text>
      )}
    </View>
  );
}

function Detail({ icon, label, value }: { icon: React.ComponentProps<typeof Ionicons>['name']; label: string; value: string }) {
  return (
    <View style={styles.detailRow}>
      <Ionicons name={icon} size={16} color={colors.green} />
      <Text style={styles.detailLabel}>{label}</Text>
      <Text style={styles.detailValue}>{value}</Text>
    </View>
  );
}

function UpcomingRow({ booking }: { booking: OwnerUpcomingBooking }) {
  const info = bookingStatusInfo[booking.status];
  return (
    <View style={styles.upcoming}>
      <View style={styles.when}>
        <Text style={styles.whenDay}>{formatDay(booking.startAt)}</Text>
        <Text style={styles.whenTime}>{formatTime(booking.startAt)}–{formatTime(booking.endAt)}</Text>
      </View>
      <View style={styles.flex}>
        <View style={styles.row}>
          <SportIcon sport={booking.sport} size={14} color={colors.green} />
          <Text style={styles.upTitle} numberOfLines={1}>{booking.courtName} · {booking.venueName}</Text>
        </View>
        <Text style={styles.muted} numberOfLines={1}>{booking.playerName}{booking.playerPhone ? ` · ${booking.playerPhone}` : ''}</Text>
      </View>
      <View style={styles.upRight}>
        <View style={[styles.badge, { backgroundColor: info.background }]}><Text style={[styles.badgeText, { color: info.color }]}>{info.label}</Text></View>
        <Text style={styles.upPrice}>{formatPrice(booking.price)}</Text>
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
  row: { flexDirection: 'row', alignItems: 'center', gap: 6 },
  kicker: { color: '#829171', fontSize: 10, fontWeight: '700', letterSpacing: 1.6 },
  title: { color: colors.ink, fontSize: 24, fontWeight: '800', letterSpacing: -0.6, marginTop: -8 },
  center: { paddingVertical: 48, alignItems: 'center', gap: 12 },
  errorText: { color: colors.error, fontSize: 13, textAlign: 'center' },
  muted: { color: colors.muted, fontSize: 13, lineHeight: 19 },
  primary: { backgroundColor: colors.green, borderRadius: 11, paddingHorizontal: 18, paddingVertical: 12, alignItems: 'center' },
  primaryText: { color: colors.white, fontWeight: '700' },
  empty: { alignItems: 'center', gap: 10, backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1', padding: 28 },
  emptyTitle: { color: colors.ink, fontSize: 16, fontWeight: '800' },
  chips: { gap: 8 },
  chip: { paddingHorizontal: 14, paddingVertical: 9, borderRadius: 999, borderWidth: 1, borderColor: colors.line, backgroundColor: colors.white, maxWidth: 240 },
  chipOn: { backgroundColor: colors.green, borderColor: colors.green },
  chipText: { color: colors.ink, fontSize: 13, fontWeight: '600' },
  chipTextOn: { color: colors.white },
  notice: { flexDirection: 'row', alignItems: 'center', gap: 8, padding: 12, borderRadius: 12 },
  noticeText: { flex: 1, fontSize: 13, fontWeight: '600' },
  segment: { flexDirection: 'row', backgroundColor: '#ECEDE5', borderRadius: 12, padding: 4, alignSelf: 'flex-start' },
  segmentItem: { paddingHorizontal: 16, paddingVertical: 8, borderRadius: 9 },
  segmentOn: { backgroundColor: colors.white },
  segmentText: { color: colors.muted, fontSize: 13, fontWeight: '700' },
  segmentTextOn: { color: colors.ink },
  dateRow: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  dateArrow: { width: 36, height: 36, borderRadius: 10, borderWidth: 1, borderColor: colors.line, backgroundColor: colors.white, alignItems: 'center', justifyContent: 'center' },
  dateLabel: { color: colors.ink, fontSize: 16, fontWeight: '800', minWidth: 120, textAlign: 'center' },
  todayButton: { paddingHorizontal: 12, paddingVertical: 8, borderRadius: 10, backgroundColor: colors.greenLight },
  todayText: { color: colors.green, fontWeight: '700', fontSize: 13 },
  stats: { flexDirection: 'row', gap: 10, flexWrap: 'wrap' },
  stat: { flexGrow: 1, flexBasis: 140, backgroundColor: colors.white, borderRadius: 14, borderWidth: 1, borderColor: '#E8EAE1', padding: 14 },
  statValue: { color: colors.ink, fontSize: 20, fontWeight: '800' },
  statLabel: { color: colors.muted, fontSize: 12, marginTop: 2 },
  card: { backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1', padding: 16, gap: 10 },
  legend: { flexDirection: 'row', flexWrap: 'wrap', gap: 14 },
  legendItem: { flexDirection: 'row', alignItems: 'center', gap: 6 },
  legendBox: { width: 14, height: 14, borderRadius: 4 },
  legendText: { color: colors.muted, fontSize: 12 },
  grid: { flexDirection: 'row' },
  headCell: { width: CELL, height: 26, justifyContent: 'center' },
  headText: { color: colors.muted, fontSize: 11, fontWeight: '700' },
  nameCell: { height: 54, justifyContent: 'center', paddingRight: 8, marginBottom: 6 },
  courtName: { color: colors.ink, fontSize: 13, fontWeight: '700', flexShrink: 1 },
  courtEnv: { color: colors.muted, fontSize: 11, marginTop: 2 },
  gridRow: { flexDirection: 'row' },
  courtRow: { height: 54, marginBottom: 6 },
  emptyCell: { width: CELL - 6, height: 54, marginRight: 6, borderRadius: 10, backgroundColor: '#F5F6F1' },
  block: { position: 'absolute', top: 0, height: 54, borderRadius: 10, paddingHorizontal: 8, justifyContent: 'center' },
  blockActive: { borderWidth: 2, borderColor: colors.ink },
  blockName: { fontSize: 12, fontWeight: '800' },
  blockTime: { fontSize: 11, marginTop: 1, opacity: 0.9 },
  cardHead: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  cardTitle: { flex: 1, color: colors.ink, fontSize: 16, fontWeight: '800' },
  badge: { borderRadius: 999, paddingHorizontal: 9, paddingVertical: 4 },
  badgeText: { fontSize: 11, fontWeight: '700' },
  detailRow: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  detailLabel: { color: colors.muted, fontSize: 13, width: 72 },
  detailValue: { flex: 1, color: colors.ink, fontSize: 14, fontWeight: '600' },
  callButton: { backgroundColor: colors.greenLight, borderRadius: 8, paddingHorizontal: 12, paddingVertical: 6 },
  callText: { color: colors.green, fontWeight: '700', fontSize: 13 },
  list: { gap: 8 },
  upcoming: { flexDirection: 'row', alignItems: 'center', gap: 12, backgroundColor: colors.white, borderRadius: 14, borderWidth: 1, borderColor: '#E8EAE1', padding: 12 },
  when: { width: 92 },
  whenDay: { color: colors.ink, fontSize: 13, fontWeight: '800' },
  whenTime: { color: colors.muted, fontSize: 12, marginTop: 2 },
  upTitle: { color: colors.ink, fontSize: 14, fontWeight: '700', flexShrink: 1 },
  upRight: { alignItems: 'flex-end', gap: 4 },
  upPrice: { color: colors.ink, fontSize: 13, fontWeight: '700' },
});
