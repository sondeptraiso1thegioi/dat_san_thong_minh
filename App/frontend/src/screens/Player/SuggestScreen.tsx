import React, { useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, TextInput, useWindowDimensions, View, type ScrollViewInstance } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Ionicons } from '@expo/vector-icons';
import { CompositeScreenProps } from '@react-navigation/native';
import { BottomTabScreenProps } from '@react-navigation/bottom-tabs';
import { NativeStackScreenProps } from '@react-navigation/native-stack';
import SportIcon from '../../components/SportIcon';
import { WIDE_LAYOUT } from '../../components/AppTabBar';
import { colors } from '../../constants/theme';
import { webInputReset } from '../../constants/webStyles';
import { environmentLabels, sportLabels, sports } from '../../constants/sports';
import { ApiError } from '../../api/axiosClient';
import { PlayerTabRoutes, RootRoutes } from '../../navigation/types';
import { bookingService } from '../../services/bookingService';
import { NeedMoreInfoError, recommendationService } from '../../services/recommendationService';
import { useLocationStore } from '../../store/useLocationStore';
import { Sport } from '../../types/player';
import { ParsedQuery, RecommendationItem, RecommendationRequest, RecommendationResponse, ScoreWeights } from '../../types/recommendation';
import { currentVnHour, formatDistance, formatHour, formatIsoDay, formatPrice, todayIso, upcomingDays } from '../../utils/format';

type Props = CompositeScreenProps<BottomTabScreenProps<PlayerTabRoutes, 'Suggest'>, NativeStackScreenProps<RootRoutes>>;

const examples = ['Tối thứ bảy 7 giờ đánh tennis gần nhà', 'Mai 18h chơi cầu lông', 'Chiều nay pickleball, trong 3 km'];
const radiusOptions = [2, 5, 10, 20];
const parsedByLabels: Record<ParsedQuery['parsedBy'], string> = {
  gemini: 'Gemini hiểu câu của bạn', keywords: 'Đọc câu theo từ khóa', form: 'Theo tiêu chí bạn chọn',
};

interface FormState { sport: Sport | null; date: string; hour: number; radiusKm: number | null }

function defaultForm(): FormState {
  const next = currentVnHour() + 1;
  return next <= 22
    ? { sport: null, date: todayIso(), hour: Math.max(next, 6), radiusKm: null }
    : { sport: null, date: upcomingDays(2)[1]?.iso ?? todayIso(), hour: 18, radiusKm: null };
}

/** Gợi ý sân thông minh (mục 7): gõ câu tự nhiên hoặc chọn tiêu chí, nhận top gợi ý kèm lý do và điểm. */
export default function SuggestScreen({ navigation, route }: Props) {
  const { width } = useWindowDimensions();
  const wide = width >= WIDE_LAYOUT;
  const { position, locating, locate, error: gpsError } = useLocationStore();
  const [text, setText] = useState('');
  const [showForm, setShowForm] = useState(false);
  const [form, setForm] = useState<FormState>(defaultForm);
  const [result, setResult] = useState<RecommendationResponse | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<{ message: string; code?: string } | null>(null);
  const [needMore, setNeedMore] = useState<string | null>(null);
  /** Câu khách đã nhắn với Zalo OA khi Mini App mở từ link ?ctx=. */
  const [chatNote, setChatNote] = useState<string | null>(null);
  const days = upcomingDays(14);
  // Hàng giờ/ngày cuộn ngang: tự cuộn để giờ, ngày đang chọn (kể cả khi điền sẵn từ câu đã hiểu) luôn nhìn thấy.
  const hourScroll = useRef<ScrollViewInstance>(null);
  const dayScroll = useRef<ScrollViewInstance>(null);
  const hourX = useRef<Record<number, number>>({});
  const dayX = useRef<Record<string, number>>({});
  useEffect(() => {
    if (!showForm) return;
    const timer = setTimeout(() => {
      const hx = hourX.current[form.hour];
      if (hx !== undefined) hourScroll.current?.scrollTo({ x: Math.max(0, hx - 80), animated: true });
      const dx = dayX.current[form.date];
      if (dx !== undefined) dayScroll.current?.scrollTo({ x: Math.max(0, dx - 80), animated: true });
    }, 50);
    return () => clearTimeout(timer);
  }, [showForm, form.hour, form.date]);

  async function run(request: RecommendationRequest) {
    setLoading(true);
    setError(null);
    setNeedMore(null);
    try {
      const withLocation = position ? { ...request, lat: position.lat, lng: position.lng } : request;
      setResult(await recommendationService.recommend(withLocation));
    } catch (reason) {
      setResult(null);
      if (reason instanceof NeedMoreInfoError) {
        // Mở form, điền sẵn những gì đã hiểu để người chơi chỉ cần chọn phần còn thiếu.
        const parsed = reason.parsed;
        setForm(f => ({
          sport: parsed?.sport ?? f.sport,
          date: parsed?.date ?? f.date,
          hour: parsed?.time ? Number(parsed.time.slice(0, 2)) : f.hour,
          radiusKm: parsed?.radiusKm ?? f.radiusKm,
        }));
        setShowForm(true);
        setNeedMore(reason.message);
      } else {
        setError({ message: reason instanceof Error ? reason.message : 'Chưa gợi ý được. Vui lòng thử lại.', code: reason instanceof ApiError ? reason.code : undefined });
      }
    } finally {
      setLoading(false);
    }
  }

  const submitText = (value = text) => {
    const trimmed = value.trim();
    if (!trimmed) { setShowForm(true); return; }
    setChatNote(null);
    void run({ text: trimmed });
  };
  const submitForm = () => {
    if (!form.sport) { setNeedMore('Hãy chọn môn bạn muốn chơi.'); return; }
    void run({ sport: form.sport, date: form.date, time: formatHour(form.hour), radiusKm: form.radiusKm ?? undefined });
  };

  // Câu gõ từ Trang chủ: điền vào ô và chạy luôn. Yêu cầu từ khung chat OA: điền sẵn tiêu chí và chạy luôn.
  const nonce = route.params?.nonce;
  useEffect(() => {
    const chat = route.params?.chat;
    if (chat) {
      setText('');
      setChatNote(chat.text);
      // Link mở sau ngày khách hẹn thì bỏ ngày cũ, để backend chọn ngày gần nhất.
      const date = chat.date && chat.date >= todayIso() ? chat.date : null;
      setForm(f => ({
        sport: chat.sport ?? f.sport,
        date: date ?? f.date,
        hour: chat.time ? Number(chat.time.slice(0, 2)) : f.hour,
        radiusKm: chat.radiusKm ?? f.radiusKm,
      }));
      if (!chat.sport) { setShowForm(true); setNeedMore('Hãy chọn môn bạn muốn chơi.'); return; }
      void run({ sport: chat.sport, date: date ?? undefined, time: chat.time ?? undefined, radiusKm: chat.radiusKm ?? undefined });
      return;
    }
    const incoming = route.params?.text;
    if (incoming) { setText(incoming); submitText(incoming); }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [nonce]);

  return (
    <SafeAreaView style={styles.safe} edges={wide ? [] : ['top']}>
      <ScrollView contentContainerStyle={[styles.scroll, wide && styles.scrollWide]} keyboardShouldPersistTaps="handled">
        <View style={styles.page}>
          <Text style={styles.kicker}>GỢI Ý THÔNG MINH</Text>
          <Text accessibilityRole="header" style={styles.title}>Bạn muốn chơi gì?</Text>
          <Text style={styles.lead}>Sun Sport chấm điểm từng sân còn trống theo khoảng cách, giờ chơi, thời tiết, thói quen của bạn và giá.</Text>

          <View style={styles.ask}>
            <View style={styles.askBox}>
              <Ionicons name="sparkles" size={17} color={colors.green} />
              <TextInput
                value={text}
                onChangeText={setText}
                onSubmitEditing={() => submitText()}
                returnKeyType="search"
                maxLength={300}
                placeholder="Ví dụ: tối thứ bảy 7 giờ đánh tennis gần nhà"
                placeholderTextColor="#9AA096"
                accessibilityLabel="Mô tả nhu cầu"
                style={[styles.askInput, webInputReset]}
              />
              <Pressable accessibilityRole="button" accessibilityLabel="Gợi ý" disabled={loading} onPress={() => submitText()} style={styles.askButton}>
                {loading ? <ActivityIndicator size="small" color={colors.ink} /> : <Ionicons name="arrow-forward" size={18} color={colors.ink} />}
              </Pressable>
            </View>
            <View style={styles.examples}>
              {examples.map(example => (
                <Pressable key={example} accessibilityRole="button" onPress={() => { setText(example); submitText(example); }} style={styles.example}>
                  <Text style={styles.exampleText}>{example}</Text>
                </Pressable>
              ))}
            </View>
            <View style={styles.askFooter}>
              <LocationNote hasDevice={!!position} result={result} locating={locating} gpsError={gpsError} onLocate={() => void locate()} />
              <Pressable accessibilityRole="button" onPress={() => setShowForm(v => !v)} style={styles.formToggle}>
                <Ionicons name={showForm ? 'chevron-up' : 'options-outline'} size={15} color={colors.white} />
                <Text style={styles.formToggleText}>{showForm ? 'Ẩn tiêu chí' : 'Chọn theo tiêu chí'}</Text>
              </Pressable>
            </View>
          </View>

          {!!chatNote && (
            <View style={styles.chatNote}>
              <Ionicons name="chatbubbles-outline" size={18} color={colors.green} />
              <View style={styles.flex}>
                <Text style={styles.chatNoteTitle}>Từ khung chat Zalo OA</Text>
                <Text style={styles.chatNoteText} numberOfLines={3}>“{chatNote}”</Text>
              </View>
              <Pressable accessibilityRole="button" accessibilityLabel="Ẩn" hitSlop={8} onPress={() => setChatNote(null)}>
                <Ionicons name="close" size={16} color={colors.muted} />
              </Pressable>
            </View>
          )}

          {showForm && (
            <View style={styles.card}>
              {!!needMore && <View style={styles.notice}><Ionicons name="information-circle-outline" size={18} color="#7A5A10" /><Text style={styles.noticeText}>{needMore}</Text></View>}
              <Text style={styles.label}>Môn</Text>
              <View style={styles.chips}>
                {sports.map(s => (
                  <Pressable key={s} accessibilityRole="radio" aria-checked={form.sport === s} onPress={() => { setForm(f => ({ ...f, sport: s })); setNeedMore(null); }}
                    style={[styles.chip, form.sport === s && styles.chipOn]}>
                    <SportIcon sport={s} size={16} color={form.sport === s ? colors.white : colors.green} />
                    <Text style={[styles.chipText, form.sport === s && styles.chipTextOn]}>{sportLabels[s]}</Text>
                  </Pressable>
                ))}
              </View>
              <Text style={styles.label}>Ngày</Text>
              <ScrollView ref={dayScroll} horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={styles.hscroll}>
                {days.map(d => (
                  <Pressable key={d.iso} onLayout={e => { dayX.current[d.iso] = e.nativeEvent.layout.x; }} accessibilityRole="radio" aria-checked={form.date === d.iso} onPress={() => setForm(f => ({ ...f, date: d.iso }))}
                    style={[styles.day, form.date === d.iso && styles.chipOn]}>
                    <Text style={[styles.dayLabel, form.date === d.iso && styles.chipTextOn]}>{d.label}</Text>
                    <Text style={[styles.daySub, form.date === d.iso && styles.chipTextOn]}>{d.sub}</Text>
                  </Pressable>
                ))}
              </ScrollView>
              <Text style={styles.label}>Giờ muốn chơi</Text>
              <ScrollView ref={hourScroll} horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={styles.hscroll}>
                {Array.from({ length: 18 }, (_, i) => i + 5).map(h => {
                  const past = form.date === todayIso() && h <= currentVnHour();
                  return (
                    <Pressable key={h} onLayout={e => { hourX.current[h] = e.nativeEvent.layout.x; }} accessibilityRole="radio" aria-checked={form.hour === h} aria-disabled={past} disabled={past} onPress={() => setForm(f => ({ ...f, hour: h }))}
                      style={[styles.hourChip, form.hour === h && styles.chipOn, past && styles.disabled]}>
                      <Text style={[styles.chipText, form.hour === h && styles.chipTextOn]}>{formatHour(h)}</Text>
                    </Pressable>
                  );
                })}
              </ScrollView>
              <Text style={styles.label}>Bán kính</Text>
              <View style={styles.chips}>
                <Pressable accessibilityRole="radio" aria-checked={form.radiusKm === null} onPress={() => setForm(f => ({ ...f, radiusKm: null }))} style={[styles.chip, form.radiusKm === null && styles.chipOn]}>
                  <Text style={[styles.chipText, form.radiusKm === null && styles.chipTextOn]}>Mặc định</Text>
                </Pressable>
                {radiusOptions.map(r => (
                  <Pressable key={r} accessibilityRole="radio" aria-checked={form.radiusKm === r} onPress={() => setForm(f => ({ ...f, radiusKm: r }))} style={[styles.chip, form.radiusKm === r && styles.chipOn]}>
                    <Text style={[styles.chipText, form.radiusKm === r && styles.chipTextOn]}>{r} km</Text>
                  </Pressable>
                ))}
              </View>
              <Pressable accessibilityRole="button" disabled={loading} onPress={submitForm} style={[styles.primary, styles.fullButton, loading && styles.disabled]}>
                {loading ? <ActivityIndicator color={colors.white} /> : <Text style={styles.primaryText}>Gợi ý cho tôi</Text>}
              </Pressable>
            </View>
          )}

          {error && (
            <View accessibilityRole="alert" style={styles.errorBox}>
              <Ionicons name={error.code === 'LOCATION_REQUIRED' ? 'location-outline' : 'alert-circle-outline'} size={20} color={colors.error} />
              <Text style={styles.errorText}>{error.message}</Text>
              {error.code === 'LOCATION_REQUIRED' && (
                <View style={styles.row}>
                  <Pressable accessibilityRole="button" onPress={() => void locate()} style={styles.secondary}><Text style={styles.secondaryText}>Dùng vị trí hiện tại</Text></Pressable>
                  <Pressable accessibilityRole="button" onPress={() => navigation.navigate('Account')} style={styles.secondary}><Text style={styles.secondaryText}>Ghim trong Tài khoản</Text></Pressable>
                </View>
              )}
            </View>
          )}

          {loading && !result && <View style={styles.center}><ActivityIndicator color={colors.green} /><Text style={styles.muted}>Đang tìm sân trống, xem thời tiết và chấm điểm…</Text></View>}

          {result && <Results result={result} navigation={navigation} onWiden={radius => void run({ sport: result.parsed.sport ?? undefined, date: result.parsed.date ?? undefined, time: result.parsed.time ?? undefined, radiusKm: radius })} />}
        </View>
      </ScrollView>
    </SafeAreaView>
  );
}

function LocationNote({ hasDevice, result, locating, gpsError, onLocate }: {
  hasDevice: boolean; result: RecommendationResponse | null; locating: boolean; gpsError: string | null; onLocate: () => void;
}) {
  const source = hasDevice ? 'device' : result?.location.source;
  return (
    <View style={styles.locationRow}>
      <Ionicons name={source === 'device' ? 'navigate' : 'location-outline'} size={13} color="#CFE0C6" />
      <Text style={styles.locationText} numberOfLines={2}>
        {gpsError ?? (source === 'device' ? 'Theo vị trí hiện tại' : source === 'profile' ? `Theo vị trí trong hồ sơ${result?.location.address ? ` (${result.location.address})` : ''}` : 'Dùng vị trí trong hồ sơ nếu có')}
      </Text>
      {!hasDevice && (
        <Pressable accessibilityRole="button" disabled={locating} onPress={onLocate} hitSlop={6}>
          {locating ? <ActivityIndicator size="small" color={colors.white} /> : <Text style={styles.locationLink}>Dùng vị trí hiện tại</Text>}
        </Pressable>
      )}
    </View>
  );
}

function Results({ result, navigation, onWiden }: { result: RecommendationResponse; navigation: Props['navigation']; onWiden: (radius: number) => void }) {
  const p = result.parsed;
  const summary = [p.sport ? sportLabels[p.sport] : null, p.date ? formatIsoDay(p.date) : null, p.time, p.radiusKm ? `trong ${String(p.radiusKm).replace('.', ',')} km` : null]
    .filter(Boolean).join(' · ');
  const widerRadius = radiusOptions.find(r => r > (p.radiusKm ?? 5));
  return (
    <View style={styles.results}>
      <View style={styles.summary}>
        <View style={styles.flex}>
          <Text style={styles.summaryTitle}>{summary}</Text>
          <Text style={styles.muted}>{parsedByLabels[p.parsedBy]} · xét các giờ trong ±{result.timeWindowHours} giờ · {result.candidateCount} khung còn trống</Text>
        </View>
      </View>
      {!!result.note && <View style={styles.notice}><Ionicons name="information-circle-outline" size={18} color="#7A5A10" /><Text style={styles.noticeText}>{result.note}</Text></View>}
      {result.items.length > 0 && !result.weatherAvailable && (
        <View style={styles.notice}><Ionicons name="cloud-offline-outline" size={18} color="#7A5A10" /><Text style={styles.noticeText}>Chưa có dự báo thời tiết cho khung giờ này (lỗi mạng hoặc quá 7 ngày tới), nên điểm thời tiết của mọi sân là 0,5.</Text></View>
      )}

      {result.items.length === 0
        ? (
          <View style={styles.emptyBox}>
            <Ionicons name="calendar-clear-outline" size={24} color={colors.green} />
            <Text style={styles.emptyTitle}>Không còn sân trống phù hợp quanh giờ này</Text>
            <Text style={styles.muted}>Thử giờ khác, ngày khác hoặc mở rộng bán kính.</Text>
            {widerRadius && <Pressable accessibilityRole="button" onPress={() => onWiden(widerRadius)} style={styles.secondary}><Text style={styles.secondaryText}>Tìm trong {widerRadius} km</Text></Pressable>}
          </View>
        )
        : result.items.map((item, index) => (
          <ResultCard key={`${item.courtId}-${item.startAt}`} rank={index + 1} item={item} weights={result.weights} logId={result.suggestionLogId} navigation={navigation} />
        ))}
    </View>
  );
}

function ResultCard({ rank, item, weights, logId, navigation }: { rank: number; item: RecommendationItem; weights: ScoreWeights; logId: string; navigation: Props['navigation'] }) {
  const wide = useWindowDimensions().width >= WIDE_LAYOUT;
  const [open, setOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<{ message: string; code?: string } | null>(null);
  const slot = `${formatHour(item.startHour)}–${formatHour(item.startHour + 1)}`;

  async function book() {
    setBusy(true);
    setError(null);
    try {
      const booking = await bookingService.createHold({ courtId: item.courtId, date: item.date, startHour: item.startHour, hours: 1, suggestionLogId: logId });
      navigation.navigate('BookingHold', { bookingId: booking.id });
    } catch (reason) {
      setError({ message: reason instanceof Error ? reason.message : 'Chưa giữ được chỗ.', code: reason instanceof ApiError ? reason.code : undefined });
    } finally {
      setBusy(false);
    }
  }

  async function openActiveHold() {
    const active = await bookingService.getActiveHold().catch(() => null);
    if (active) navigation.navigate('BookingHold', { bookingId: active.id });
  }

  return (
    <View style={[styles.card, item.isVip && styles.vipCard]}>
      <View style={styles.cardHead}>
        <View style={[styles.rank, rank === 1 && styles.rankFirst]}><Text style={[styles.rankText, rank === 1 && styles.rankTextFirst]}>{rank}</Text></View>
        <View style={styles.flex}>
          <View style={styles.titleRow}>
            <Text style={styles.venueName} numberOfLines={1}>{item.venueName}</Text>
            {item.isVip && <View style={styles.vip}><Text style={styles.vipText}>★ VIP</Text></View>}
          </View>
          <Text style={styles.meta} numberOfLines={1}>{item.courtName} · {environmentLabels[item.environment]} · {item.venueAddress}</Text>
        </View>
        <View style={styles.scoreBox}>
          <Text style={styles.score}>{item.score.toFixed(2).replace('.', ',')}</Text>
          <Text style={styles.scoreLabel}>điểm</Text>
        </View>
      </View>

      <View style={styles.facts}>
        <Fact icon="time-outline" text={`${slot} · ${formatIsoDay(item.date)}`} />
        <Fact icon="navigate-outline" text={formatDistance(item.distanceKm)} />
        <Fact icon="pricetag-outline" text={formatPrice(item.price)} />
        <WeatherFact item={item} />
      </View>

      <View style={styles.reason}><Ionicons name="sparkles" size={14} color={colors.green} /><Text style={styles.reasonText}>{item.reason}</Text></View>
      {!!item.warning && <View style={styles.warning}><Ionicons name="warning-outline" size={14} color="#7A5A10" /><Text style={styles.warningText}>{item.warning}</Text></View>}

      <Pressable accessibilityRole="button" aria-expanded={open} onPress={() => setOpen(v => !v)} style={styles.why}>
        <Text style={styles.whyText}>{open ? 'Ẩn cách tính điểm' : 'Vì sao gợi ý sân này?'}</Text>
        <Ionicons name={open ? 'chevron-up' : 'chevron-down'} size={14} color={colors.green} />
      </Pressable>
      {open && <Breakdown item={item} weights={weights} />}

      {!!error && (
        <View style={styles.cardError}>
          <Text accessibilityRole="alert" style={styles.errorText}>{error.message}</Text>
          {error.code === 'HOLD_EXISTS' && <Pressable accessibilityRole="button" onPress={() => void openActiveHold()}><Text style={styles.link}>Mở chỗ đang giữ</Text></Pressable>}
        </View>
      )}
      <View style={[styles.actions, wide && styles.actionsWide]}>
        <Pressable accessibilityRole="button" onPress={() => navigation.navigate('VenueDetail', { venueId: item.venueId, name: item.venueName, sport: item.sport, date: item.date, startHour: item.startHour, hours: 1 })} style={styles.secondary}>
          <Text style={styles.secondaryText}>Xem sân</Text>
        </Pressable>
        <Pressable accessibilityRole="button" disabled={busy} onPress={() => void book()} style={[styles.primary, wide ? styles.wideButton : styles.flexButton, busy && styles.disabled]}>
          {busy ? <ActivityIndicator color={colors.white} /> : <Text style={styles.primaryText}>Giữ chỗ {slot}</Text>}
        </Pressable>
      </View>
    </View>
  );
}

function Fact({ icon, text }: { icon: React.ComponentProps<typeof Ionicons>['name']; text: string }) {
  return <View style={styles.fact}><Ionicons name={icon} size={13} color={colors.muted} /><Text style={styles.factText}>{text}</Text></View>;
}

function WeatherFact({ item }: { item: RecommendationItem }) {
  const w = item.weather;
  const icon: React.ComponentProps<typeof Ionicons>['name'] =
    w.condition === 'rain' ? 'rainy-outline' : w.condition === 'hot' ? 'thermometer-outline' : w.condition === 'windy' ? 'flag-outline' : w.condition === 'nice' ? 'partly-sunny-outline' : 'cloud-outline';
  const parts = [w.rainProb !== null ? `mưa ${Math.round(w.rainProb)}%` : null, w.tempC !== null ? `${Math.round(w.tempC)}°C` : null].filter(Boolean);
  return <Fact icon={icon} text={w.condition === 'unknown' ? 'Chưa có dự báo' : parts.join(' · ')} />;
}

/** Điểm từng thành phần (0–1) và phần đóng góp vào tổng điểm. */
function Breakdown({ item, weights }: { item: RecommendationItem; weights: ScoreWeights }) {
  const b = item.breakdown;
  const rows: { key: string; label: string; value: number; weight: number; minus?: boolean }[] = [
    { key: 'G', label: 'Gần', value: b.g, weight: weights.distance },
    { key: 'T', label: 'Khớp giờ', value: b.t, weight: weights.time },
    { key: 'W', label: 'Thời tiết', value: b.w, weight: weights.weather },
    { key: 'H', label: 'Thói quen', value: b.h, weight: weights.habit },
    { key: 'P', label: 'Giá (trừ điểm)', value: b.p, weight: weights.price, minus: true },
  ];
  const num = (v: number) => v.toFixed(2).replace('.', ',');
  return (
    <View style={styles.breakdown}>
      {rows.map(r => (
        <View key={r.key} style={styles.bRow} accessible accessibilityLabel={`${r.label}: ${num(r.value)}, đóng góp ${r.minus ? 'trừ ' : ''}${num(r.weight * r.value)}`}>
          <Text style={styles.bLabel}>{r.label} <Text style={styles.bKey}>({r.key})</Text></Text>
          <View style={styles.bTrack}><View style={[styles.bBar, r.minus && styles.bBarMinus, { width: `${Math.max(0, Math.min(1, r.value)) * 100}%` }]} /></View>
          <Text style={styles.bValue}>{num(r.value)}</Text>
          <Text style={styles.bContribution}>{r.minus ? '−' : '+'}{num(r.weight * r.value)}</Text>
        </View>
      ))}
      <Text style={styles.formula}>
        Điểm = {num(weights.distance)}·G + {num(weights.time)}·T + {num(weights.weather)}·W + {num(weights.habit)}·H − {num(weights.price)}·P = {num(item.score)}
      </Text>
    </View>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  scroll: { padding: 20, paddingBottom: 36 },
  scrollWide: { paddingHorizontal: 44, paddingTop: 36 },
  page: { width: '100%', maxWidth: 880, alignSelf: 'center', gap: 14 },
  flex: { flex: 1, minWidth: 0 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 8, flexWrap: 'wrap' },
  kicker: { color: '#829171', fontSize: 10, fontWeight: '700', letterSpacing: 1.6 },
  title: { color: colors.ink, fontSize: 24, fontWeight: '800', letterSpacing: -0.6, marginTop: -8 },
  lead: { color: colors.muted, fontSize: 13, lineHeight: 20, marginTop: -6 },
  muted: { color: colors.muted, fontSize: 12, lineHeight: 18 },
  center: { alignItems: 'center', gap: 10, paddingVertical: 36 },

  ask: { backgroundColor: colors.green, borderRadius: 20, padding: 16, gap: 12 },
  askBox: { flexDirection: 'row', alignItems: 'center', gap: 10, backgroundColor: colors.white, borderRadius: 13, paddingLeft: 14, paddingRight: 6, height: 52 },
  askInput: { flex: 1, minWidth: 0, height: '100%', fontSize: 14, color: colors.ink },
  askButton: { width: 40, height: 40, borderRadius: 10, backgroundColor: colors.yellow, alignItems: 'center', justifyContent: 'center' },
  examples: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  example: { backgroundColor: 'rgba(255,255,255,0.12)', borderRadius: 999, paddingHorizontal: 12, paddingVertical: 7 },
  exampleText: { color: colors.white, fontSize: 12 },
  askFooter: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 10, flexWrap: 'wrap' },
  locationRow: { flexDirection: 'row', alignItems: 'center', gap: 6, flexShrink: 1, flexWrap: 'wrap' },
  locationText: { color: '#CFE0C6', fontSize: 12, flexShrink: 1 },
  locationLink: { color: colors.white, fontSize: 12, fontWeight: '700', textDecorationLine: 'underline' },
  formToggle: { flexDirection: 'row', alignItems: 'center', gap: 5, paddingVertical: 4 },
  formToggleText: { color: colors.white, fontSize: 12, fontWeight: '700' },

  card: { backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1', padding: 16, gap: 10 },
  vipCard: { borderColor: colors.yellow, borderWidth: 2 },
  label: { color: colors.ink, fontSize: 13, fontWeight: '700', marginTop: 2 },
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  chip: { flexDirection: 'row', alignItems: 'center', gap: 6, borderWidth: 1, borderColor: colors.line, borderRadius: 999, paddingHorizontal: 12, paddingVertical: 8, backgroundColor: '#FCFCF8' },
  chipOn: { backgroundColor: colors.green, borderColor: colors.green },
  chipText: { color: colors.ink, fontSize: 13, fontWeight: '600' },
  chipTextOn: { color: colors.white },
  hscroll: { gap: 8, paddingVertical: 2 },
  day: { borderWidth: 1, borderColor: colors.line, borderRadius: 12, paddingHorizontal: 12, paddingVertical: 8, alignItems: 'center', backgroundColor: '#FCFCF8', minWidth: 74 },
  dayLabel: { color: colors.ink, fontSize: 12, fontWeight: '700' },
  daySub: { color: colors.muted, fontSize: 11, marginTop: 2 },
  hourChip: { borderWidth: 1, borderColor: colors.line, borderRadius: 10, paddingHorizontal: 12, paddingVertical: 8, backgroundColor: '#FCFCF8' },
  disabled: { opacity: 0.4 },
  chatNote: { flexDirection: 'row', gap: 10, alignItems: 'flex-start', backgroundColor: colors.greenLight, borderRadius: 12, padding: 12 },
  chatNoteTitle: { color: colors.green, fontSize: 12, fontWeight: '700' },
  chatNoteText: { color: colors.ink, fontSize: 14, lineHeight: 20, marginTop: 2 },
  notice: { flexDirection: 'row', gap: 8, backgroundColor: '#FFF6DF', borderRadius: 12, padding: 12, alignItems: 'flex-start' },
  noticeText: { color: '#7A5A10', fontSize: 13, lineHeight: 19, flex: 1 },
  errorBox: { alignItems: 'center', gap: 10, padding: 18, backgroundColor: colors.errorBackground, borderRadius: 16 },
  errorText: { color: colors.error, fontSize: 13, lineHeight: 19, textAlign: 'center' },

  results: { gap: 12 },
  summary: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  summaryTitle: { color: colors.ink, fontSize: 16, fontWeight: '800' },
  emptyBox: { alignItems: 'center', gap: 8, padding: 24, backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1' },
  emptyTitle: { color: colors.ink, fontSize: 15, fontWeight: '700', textAlign: 'center' },

  cardHead: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  rank: { width: 32, height: 32, borderRadius: 16, backgroundColor: '#F0F3E9', alignItems: 'center', justifyContent: 'center' },
  rankFirst: { backgroundColor: colors.green },
  rankText: { color: colors.green, fontWeight: '800', fontSize: 14 },
  rankTextFirst: { color: colors.white },
  titleRow: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  venueName: { color: colors.ink, fontSize: 16, fontWeight: '800', flexShrink: 1 },
  vip: { backgroundColor: colors.yellow, borderRadius: 6, paddingHorizontal: 6, paddingVertical: 2 },
  vipText: { color: colors.ink, fontSize: 10, fontWeight: '800' },
  meta: { color: colors.muted, fontSize: 12, marginTop: 2 },
  scoreBox: { alignItems: 'center', minWidth: 52 },
  score: { color: colors.ink, fontSize: 22, fontWeight: '800', letterSpacing: -0.5 },
  scoreLabel: { color: colors.muted, fontSize: 10 },
  facts: { flexDirection: 'row', flexWrap: 'wrap', gap: 6 },
  fact: { flexDirection: 'row', alignItems: 'center', gap: 5, backgroundColor: '#F4F5EF', borderRadius: 8, paddingHorizontal: 8, paddingVertical: 5 },
  factText: { color: colors.ink, fontSize: 12 },
  reason: { flexDirection: 'row', gap: 7, alignItems: 'flex-start' },
  reasonText: { color: colors.ink, fontSize: 14, fontWeight: '600', lineHeight: 20, flex: 1 },
  warning: { flexDirection: 'row', gap: 7, alignItems: 'center', backgroundColor: '#FFF6DF', borderRadius: 8, paddingHorizontal: 10, paddingVertical: 7 },
  warningText: { color: '#7A5A10', fontSize: 12, flex: 1 },
  why: { flexDirection: 'row', alignItems: 'center', gap: 4, alignSelf: 'flex-start', paddingVertical: 2 },
  whyText: { color: colors.green, fontSize: 13, fontWeight: '700' },
  breakdown: { backgroundColor: '#F7F8F2', borderRadius: 12, padding: 12, gap: 8 },
  bRow: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  bLabel: { color: colors.ink, fontSize: 12, width: 112 },
  bKey: { color: colors.muted },
  bTrack: { flex: 1, height: 8, borderRadius: 4, backgroundColor: '#E6E9DF', overflow: 'hidden' },
  bBar: { height: 8, borderRadius: 4, backgroundColor: colors.green },
  bBarMinus: { backgroundColor: '#B9824A' },
  bValue: { color: colors.ink, fontSize: 12, fontWeight: '700', width: 34, textAlign: 'right' },
  bContribution: { color: colors.muted, fontSize: 12, width: 44, textAlign: 'right' },
  formula: { color: colors.muted, fontSize: 11, lineHeight: 17, marginTop: 2 },
  cardError: { alignItems: 'center', gap: 4 },
  link: { color: colors.green, fontSize: 13, fontWeight: '700', textDecorationLine: 'underline' },
  actions: { flexDirection: 'row', gap: 10, marginTop: 2 },
  actionsWide: { justifyContent: 'flex-end' },
  wideButton: { minWidth: 220 },
  primary: { backgroundColor: colors.green, borderRadius: 11, paddingHorizontal: 16, paddingVertical: 12, alignItems: 'center', justifyContent: 'center', minHeight: 44 },
  primaryText: { color: colors.white, fontWeight: '700', fontSize: 14 },
  fullButton: { alignSelf: 'stretch', marginTop: 4 },
  flexButton: { flex: 1 },
  secondary: { borderWidth: 1, borderColor: colors.line, borderRadius: 11, paddingHorizontal: 16, paddingVertical: 11, alignItems: 'center', justifyContent: 'center', backgroundColor: colors.white, minHeight: 44 },
  secondaryText: { color: colors.green, fontWeight: '700', fontSize: 14 },
});
