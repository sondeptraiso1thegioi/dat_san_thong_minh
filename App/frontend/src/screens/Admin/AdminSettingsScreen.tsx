import React, { useCallback, useEffect, useState } from 'react';
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, useWindowDimensions, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Ionicons } from '@expo/vector-icons';
import { Stepper } from '../../components/owner/FormControls';
import VipPlansCard from '../../components/admin/VipPlansCard';
import { WIDE_LAYOUT } from '../../components/AppTabBar';
import { colors } from '../../constants/theme';
import { adminSettingsService } from '../../services/adminSettingsService';
import { AdminSettings, AdminSettingsResponse, WeatherRules, WeatherScore } from '../../types/adminSettings';
import { ScoreWeights } from '../../types/recommendation';
import { formatRelative } from '../../utils/format';

const round = (value: number, digits: number) => Number(value.toFixed(digits));
/** 0.30 → "0,3", 50 → "50" (chỉ bỏ số 0 sau dấu thập phân). */
const vn = (value: number, digits = 2) => {
  const text = value.toFixed(digits);
  return (text.includes('.') ? text.replace(/0+$/, '').replace(/\.$/, '') : text).replace('.', ',');
};
const same = (a: AdminSettings, b: AdminSettings) => JSON.stringify(a) === JSON.stringify(b);

/** Cấu hình hệ thống (F14): hoa hồng, giữ chỗ và tham số module gợi ý AI trong ai_settings. */
export default function AdminSettingsScreen() {
  const { width } = useWindowDimensions();
  const wide = width >= WIDE_LAYOUT;
  const [data, setData] = useState<AdminSettingsResponse | null>(null);
  const [form, setForm] = useState<AdminSettings | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  const load = useCallback(async () => {
    setLoadError(null);
    try {
      const result = await adminSettingsService.get();
      setData(result);
      setForm(result.settings);
    } catch (reason) {
      setLoadError(reason instanceof Error ? reason.message : 'Chưa tải được cấu hình.');
    }
  }, []);
  useEffect(() => { void load(); }, [load]);

  const update = (patch: Partial<AdminSettings>) => { setForm(f => (f ? { ...f, ...patch } : f)); setSaved(false); setError(null); };
  const setWeight = (key: keyof ScoreWeights, value: number) => form && update({ weights: { ...form.weights, [key]: value } });
  const setRule = (patch: Partial<WeatherRules>) => form && update({ weatherRules: { ...form.weatherRules, ...patch } });

  async function save() {
    if (!form) return;
    setSaving(true);
    setError(null);
    try {
      const result = await adminSettingsService.save(form);
      setData(result);
      setForm(result.settings);
      setSaved(true);
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa lưu được cấu hình.');
    } finally {
      setSaving(false);
    }
  }

  const dirty = !!(data && form && !same(data.settings, form));
  const w = form?.weights;
  const positive = w ? w.distance + w.time + w.weather + w.habit : 0;

  return (
    <SafeAreaView style={styles.safe} edges={wide ? [] : ['top']}>
      <ScrollView contentContainerStyle={[styles.scroll, wide && styles.scrollWide]}>
        <View style={styles.page}>
          <Text style={styles.kicker}>QUẢN TRỊ VIÊN</Text>
          <Text accessibilityRole="header" style={styles.title}>Cấu hình</Text>
          {data?.updatedAt && <Text style={styles.muted}>Cập nhật {formatRelative(data.updatedAt)}</Text>}

          {!form && !loadError && <View style={styles.center}><ActivityIndicator color={colors.green} /></View>}
          {!form && loadError && (
            <View style={styles.center}>
              <Text style={styles.errorText}>{loadError}</Text>
              <Pressable accessibilityRole="button" onPress={() => void load()} style={styles.primary}><Text style={styles.primaryText}>Thử lại</Text></Pressable>
            </View>
          )}

          {form && data && w && (
            <>
              <View style={[styles.columns, wide && styles.columnsWide]}>
                <View style={[styles.column, wide && styles.flex]}>
                  <Card title="Kinh doanh" icon="cash-outline">
                    <Stepper label="Hoa hồng nền tảng" value={`${vn(form.commissionRate * 100, 1)}%`}
                      canDecrease={form.commissionRate > 0} canIncrease={form.commissionRate < 0.5}
                      onDecrease={() => update({ commissionRate: round(Math.max(0, form.commissionRate - 0.005), 4) })}
                      onIncrease={() => update({ commissionRate: round(Math.min(0.5, form.commissionRate + 0.005), 4) })} />
                    <Text style={styles.hint}>Áp dụng cho lượt thanh toán mới; lượt đã thanh toán giữ tỷ lệ lúc thanh toán.</Text>
                    <Stepper label="Thời gian giữ chỗ" value={`${form.bookingHoldMinutes} phút`}
                      canDecrease={form.bookingHoldMinutes > 1} canIncrease={form.bookingHoldMinutes < 60}
                      onDecrease={() => update({ bookingHoldMinutes: form.bookingHoldMinutes - 1 })}
                      onIncrease={() => update({ bookingHoldMinutes: form.bookingHoldMinutes + 1 })} />
                  </Card>

                  <Card title="Gợi ý AI · tìm sân" icon="search-outline">
                    <Stepper label="Bán kính mặc định" value={`${vn(form.defaultRadiusKm, 1)} km`}
                      canDecrease={form.defaultRadiusKm > 0.5} canIncrease={form.defaultRadiusKm < 50}
                      onDecrease={() => update({ defaultRadiusKm: round(Math.max(0.5, form.defaultRadiusKm - 0.5), 1) })}
                      onIncrease={() => update({ defaultRadiusKm: round(Math.min(50, form.defaultRadiusKm + 0.5), 1) })} />
                    <Stepper label="Xét các giờ quanh giờ muốn chơi" value={`± ${form.timeWindowHours} giờ`}
                      canDecrease={form.timeWindowHours > 0} canIncrease={form.timeWindowHours < 6}
                      onDecrease={() => update({ timeWindowHours: form.timeWindowHours - 1 })}
                      onIncrease={() => update({ timeWindowHours: form.timeWindowHours + 1 })} />
                    <Stepper label="Số gợi ý trả về" value={`${form.topK}`}
                      canDecrease={form.topK > 1} canIncrease={form.topK < 20}
                      onDecrease={() => update({ topK: form.topK - 1 })} onIncrease={() => update({ topK: form.topK + 1 })} />
                  </Card>

                  <Card title="Hiểu câu tự nhiên" icon="chatbubble-ellipses-outline">
                    <View style={[styles.status, data.llmConfigured ? styles.statusOn : styles.statusOff]}>
                      <Ionicons name={data.llmConfigured ? 'checkmark-circle' : 'information-circle-outline'} size={18} color={data.llmConfigured ? colors.green : '#7A5A10'} />
                      <Text style={[styles.statusText, !data.llmConfigured && styles.statusTextOff]}>
                        {data.llmConfigured ? `Gemini đã cấu hình · ${data.llmModel}` : 'Chưa cấu hình Gemini: đang đọc câu bằng từ khóa.'}
                      </Text>
                    </View>
                    <Text style={styles.hint}>Khóa và tên model nằm trong backend/appsettings.Local.json (mục Llm), không chỉnh và không hiển thị ở đây.</Text>
                  </Card>

                  {/* Gói VIP lưu riêng (bảng vip_plans), không đi theo nút "Lưu cấu hình". */}
                  <VipPlansCard />
                </View>

                <View style={[styles.column, wide && styles.flex]}>
                  <Card title="Trọng số chấm điểm" icon="options-outline">
                    {([['distance', 'Gần (G)'], ['time', 'Khớp giờ (T)'], ['weather', 'Thời tiết (W)'], ['habit', 'Thói quen (H)'], ['price', 'Giá, trừ điểm (P)']] as [keyof ScoreWeights, string][]).map(([key, label]) => (
                      <Stepper key={key} label={label} value={vn(w[key])}
                        canDecrease={w[key] > 0} canIncrease={w[key] < 1}
                        onDecrease={() => setWeight(key, round(Math.max(0, w[key] - 0.05), 2))}
                        onIncrease={() => setWeight(key, round(Math.min(1, w[key] + 0.05), 2))} />
                    ))}
                    <View style={styles.formula}>
                      <Text style={styles.formulaText}>Điểm = {vn(w.distance)}·G + {vn(w.time)}·T + {vn(w.weather)}·W + {vn(w.habit)}·H − {vn(w.price)}·P</Text>
                      <Text style={[styles.hint, positive <= 0 && styles.errorInline]}>
                        {positive > 0 ? `Tổng trọng số cộng điểm: ${vn(positive)}. Không bắt buộc bằng 1.` : 'Cần ít nhất một trọng số cộng điểm lớn hơn 0.'}
                      </Text>
                    </View>
                  </Card>

                  <Card title="Ngưỡng thời tiết" icon="partly-sunny-outline">
                    <Stepper label="Mưa khi xác suất ≥" value={`${vn(form.weatherRules.rainProbThreshold, 0)}%`}
                      canDecrease={form.weatherRules.rainProbThreshold > 0} canIncrease={form.weatherRules.rainProbThreshold < 100}
                      onDecrease={() => setRule({ rainProbThreshold: Math.max(0, form.weatherRules.rainProbThreshold - 5) })}
                      onIncrease={() => setRule({ rainProbThreshold: Math.min(100, form.weatherRules.rainProbThreshold + 5) })} />
                    <Stepper label="Nắng nóng khi nhiệt độ ≥" value={`${vn(form.weatherRules.hotTempC, 1)}°C`}
                      canDecrease={form.weatherRules.hotTempC > 20} canIncrease={form.weatherRules.hotTempC < 50}
                      onDecrease={() => setRule({ hotTempC: Math.max(20, form.weatherRules.hotTempC - 1) })}
                      onIncrease={() => setRule({ hotTempC: Math.min(50, form.weatherRules.hotTempC + 1) })} />
                    <Stepper label="hoặc chỉ số UV ≥" value={vn(form.weatherRules.uvIndexThreshold, 1)}
                      canDecrease={form.weatherRules.uvIndexThreshold > 0} canIncrease={form.weatherRules.uvIndexThreshold < 15}
                      onDecrease={() => setRule({ uvIndexThreshold: Math.max(0, form.weatherRules.uvIndexThreshold - 1) })}
                      onIncrease={() => setRule({ uvIndexThreshold: Math.min(15, form.weatherRules.uvIndexThreshold + 1) })} />
                    <Stepper label="Gió mạnh khi ≥" value={`${vn(form.weatherRules.windKmhThreshold, 0)} km/h`}
                      canDecrease={form.weatherRules.windKmhThreshold > 5} canIncrease={form.weatherRules.windKmhThreshold < 150}
                      onDecrease={() => setRule({ windKmhThreshold: Math.max(5, form.weatherRules.windKmhThreshold - 5) })}
                      onIncrease={() => setRule({ windKmhThreshold: Math.min(150, form.weatherRules.windKmhThreshold + 5) })} />

                    <Text style={styles.subTitle}>Điểm thời tiết W (0–1), xét lần lượt từ trên xuống</Text>
                    <View style={styles.tableHead}>
                      <Text style={[styles.tableLabel, styles.tableHeadText]}>Điều kiện</Text>
                      <Text style={[styles.tableCell, styles.tableHeadText]}>Có mái che</Text>
                      <Text style={[styles.tableCell, styles.tableHeadText]}>Ngoài trời</Text>
                    </View>
                    {([['rain', 'Mưa'], ['hot', 'Nóng / UV cao'], ['windy', 'Gió mạnh'], ['nice', 'Trời đẹp']] as [keyof Pick<WeatherRules, 'rain' | 'hot' | 'windy' | 'nice'>, string][]).map(([key, label]) => {
                      const score = form.weatherRules[key];
                      const set = (patch: Partial<WeatherScore>) => setRule({ [key]: { ...score, ...patch } } as Partial<WeatherRules>);
                      return (
                        <View key={key} style={styles.tableRow}>
                          <Text style={styles.tableLabel}>{label}</Text>
                          {(['sheltered', 'outdoor'] as (keyof WeatherScore)[]).map(side => (
                            <Stepper key={side} value={vn(score[side], 1)} style={styles.tableCell}
                              canDecrease={score[side] > 0} canIncrease={score[side] < 1}
                              onDecrease={() => set({ [side]: round(Math.max(0, score[side] - 0.1), 1) })}
                              onIncrease={() => set({ [side]: round(Math.min(1, score[side] + 0.1), 1) })} />
                          ))}
                        </View>
                      );
                    })}
                    <Text style={styles.hint}>Không có dự báo (lỗi mạng hoặc quá 7 ngày tới): W = 0,5 cho mọi sân.</Text>
                  </Card>
                </View>
              </View>

              <View style={[styles.footer, wide && styles.footerWide]}>
                {!!error && <Text accessibilityRole="alert" style={styles.errorText}>{error}</Text>}
                {saved && !dirty && <View style={styles.row}><Ionicons name="checkmark-circle" size={16} color={colors.green} /><Text style={styles.savedText}>Đã lưu. Gợi ý và thanh toán mới dùng cấu hình này ngay.</Text></View>}
                <View style={styles.flexSpacer} />
                <Pressable accessibilityRole="button" disabled={saving || same(form, data.defaults)} onPress={() => update(data.defaults)}
                  style={[styles.secondary, (saving || same(form, data.defaults)) && styles.disabled]}>
                  <Text style={styles.secondaryText}>Khôi phục mặc định</Text>
                </Pressable>
                {dirty && <Pressable accessibilityRole="button" disabled={saving} onPress={() => { setForm(data.settings); setError(null); }} style={styles.ghost}><Text style={styles.ghostText}>Hoàn tác</Text></Pressable>}
                <Pressable accessibilityRole="button" disabled={!dirty || saving || positive <= 0} onPress={() => void save()}
                  style={[styles.primary, (!dirty || saving || positive <= 0) && styles.disabled]}>
                  {saving ? <ActivityIndicator color={colors.white} /> : <Text style={styles.primaryText}>Lưu cấu hình</Text>}
                </Pressable>
              </View>
            </>
          )}
        </View>
      </ScrollView>
    </SafeAreaView>
  );
}

function Card({ title, icon, children }: { title: string; icon: React.ComponentProps<typeof Ionicons>['name']; children: React.ReactNode }) {
  return (
    <View style={styles.card}>
      <View style={styles.cardHead}><Ionicons name={icon} size={17} color={colors.green} /><Text style={styles.cardTitle}>{title}</Text></View>
      {children}
    </View>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  scroll: { padding: 20, paddingBottom: 36 },
  scrollWide: { paddingHorizontal: 44, paddingTop: 36 },
  page: { width: '100%', maxWidth: 1080, alignSelf: 'center', gap: 12 },
  flex: { flex: 1, minWidth: 0 },
  flexSpacer: { flex: 1 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 6, flexShrink: 1 },
  kicker: { color: '#829171', fontSize: 10, fontWeight: '700', letterSpacing: 1.6 },
  title: { color: colors.ink, fontSize: 24, fontWeight: '800', letterSpacing: -0.6, marginTop: -8 },
  muted: { color: colors.muted, fontSize: 12, marginTop: -6 },
  center: { paddingVertical: 48, alignItems: 'center', gap: 12 },
  columns: { gap: 12 },
  columnsWide: { flexDirection: 'row', alignItems: 'flex-start' },
  column: { gap: 12 },
  card: { backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1', padding: 16, gap: 12 },
  cardHead: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  cardTitle: { color: colors.ink, fontSize: 15, fontWeight: '800' },
  subTitle: { color: colors.ink, fontSize: 13, fontWeight: '700', marginTop: 4 },
  hint: { color: colors.muted, fontSize: 12, lineHeight: 18, marginTop: -4 },
  errorInline: { color: colors.error },
  formula: { backgroundColor: '#F7F8F2', borderRadius: 12, padding: 12, gap: 6 },
  formulaText: { color: colors.ink, fontSize: 13, fontWeight: '700' },
  status: { flexDirection: 'row', alignItems: 'center', gap: 8, borderRadius: 12, padding: 12 },
  statusOn: { backgroundColor: colors.greenLight },
  statusOff: { backgroundColor: '#FFF6DF' },
  statusText: { color: colors.green, fontSize: 13, fontWeight: '700', flex: 1 },
  statusTextOff: { color: '#7A5A10' },
  tableHead: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  tableHeadText: { color: colors.muted, fontSize: 11, fontWeight: '700' },
  tableRow: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  tableLabel: { color: colors.ink, fontSize: 13, width: 96 },
  tableCell: { flex: 1, minWidth: 0 },
  footer: { flexDirection: 'row', alignItems: 'center', gap: 10, flexWrap: 'wrap', backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1', padding: 12 },
  footerWide: { paddingHorizontal: 16 },
  savedText: { color: colors.green, fontSize: 13, fontWeight: '600', flexShrink: 1 },
  errorText: { color: colors.error, fontSize: 13 },
  primary: { backgroundColor: colors.green, borderRadius: 11, paddingHorizontal: 18, paddingVertical: 12, alignItems: 'center', justifyContent: 'center', minHeight: 44 },
  primaryText: { color: colors.white, fontWeight: '700', fontSize: 14 },
  secondary: { borderWidth: 1, borderColor: colors.line, borderRadius: 11, paddingHorizontal: 14, paddingVertical: 11, minHeight: 44, justifyContent: 'center' },
  secondaryText: { color: colors.green, fontWeight: '700', fontSize: 14 },
  ghost: { paddingHorizontal: 12, paddingVertical: 11 },
  ghostText: { color: colors.muted, fontWeight: '700', fontSize: 14 },
  disabled: { opacity: 0.45 },
});
