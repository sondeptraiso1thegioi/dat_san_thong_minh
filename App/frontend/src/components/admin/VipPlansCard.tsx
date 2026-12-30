import React, { useCallback, useEffect, useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, Text, View } from 'react-native';
import { Ionicons } from '@expo/vector-icons';
import { Field, MoneyInput } from '../owner/FormControls';
import { colors } from '../../constants/theme';
import { vipService } from '../../services/vipService';
import { VipPlan } from '../../types/vip';
import { formatPrice } from '../../utils/format';

interface Draft { id: string | null; name: string; days: string; price: number | null; isActive: boolean }
const emptyDraft: Draft = { id: null, name: '', days: '30', price: null, isActive: true };

/** Admin quản lý gói VIP bán cho chủ sân. Không xóa gói đã bán; muốn ngừng bán thì tắt "Đang bán". */
export default function VipPlansCard() {
  const [plans, setPlans] = useState<VipPlan[] | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [draft, setDraft] = useState<Draft | null>(null);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoadError(null);
    try { setPlans(await vipService.listPlans()); }
    catch (reason) { setLoadError(reason instanceof Error ? reason.message : 'Chưa tải được gói VIP.'); }
  }, []);
  useEffect(() => { void load(); }, [load]);

  const edit = (plan: VipPlan | null) => {
    setError(null);
    setDraft(plan ? { id: plan.id, name: plan.name, days: String(plan.durationDays), price: plan.price, isActive: plan.isActive } : emptyDraft);
  };

  const days = Number(draft?.days);
  const nameOk = !!draft && draft.name.trim().length >= 2 && draft.name.trim().length <= 50;
  const daysOk = Number.isInteger(days) && days >= 1 && days <= 365;
  const priceOk = !!draft && draft.price !== null && draft.price >= 1000 && draft.price <= 50_000_000;

  async function save() {
    if (!draft || !nameOk || !daysOk || !priceOk || draft.price === null) return;
    setSaving(true);
    setError(null);
    try {
      await vipService.savePlan(draft.id, { name: draft.name.trim(), durationDays: days, price: draft.price, isActive: draft.isActive });
      setDraft(null);
      await load();
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa lưu được gói VIP.');
    } finally {
      setSaving(false);
    }
  }

  return (
    <View style={styles.card}>
      <View style={styles.head}>
        <Ionicons name="star-outline" size={17} color={colors.green} />
        <Text style={styles.title}>Gói VIP</Text>
        <View style={styles.flex} />
        {!draft && plans && (
          <Pressable accessibilityRole="button" onPress={() => edit(null)} style={styles.add}>
            <Ionicons name="add" size={16} color={colors.green} /><Text style={styles.addText}>Thêm gói</Text>
          </Pressable>
        )}
      </View>
      <Text style={styles.hint}>Chủ sân mua gói cho cụm sân đã duyệt; tiền VIP thuộc nền tảng. Đổi giá chỉ áp dụng cho lượt mua mới.</Text>

      {!plans && !loadError && <ActivityIndicator color={colors.green} />}
      {loadError && (
        <View style={styles.row}>
          <Text style={styles.errorText}>{loadError}</Text>
          <Pressable accessibilityRole="button" onPress={() => void load()}><Text style={styles.link}>Thử lại</Text></Pressable>
        </View>
      )}

      {plans?.map(plan => (
        draft?.id === plan.id ? null : (
          <View key={plan.id} style={styles.plan}>
            <View style={styles.flex}>
              <Text style={[styles.planName, !plan.isActive && styles.off]}>{plan.name}</Text>
              <Text style={styles.planSub}>{plan.durationDays} ngày · {formatPrice(plan.price)}{plan.isActive ? '' : ' · ngừng bán'}</Text>
            </View>
            {!draft && (
              <Pressable accessibilityRole="button" accessibilityLabel={`Sửa ${plan.name}`} onPress={() => edit(plan)} hitSlop={6}>
                <Ionicons name="create-outline" size={18} color={colors.muted} />
              </Pressable>
            )}
          </View>
        )
      ))}
      {plans && plans.length === 0 && !draft && <Text style={styles.hint}>Chưa có gói nào.</Text>}

      {draft && (
        <View style={styles.form}>
          <Text style={styles.formTitle}>{draft.id ? 'Sửa gói' : 'Gói mới'}</Text>
          <Field label="Tên gói" value={draft.name} maxLength={50} placeholder="Ví dụ: VIP 30 ngày"
            onChangeText={name => setDraft(d => (d ? { ...d, name } : d))} error={draft.name && !nameOk ? 'Tên từ 2 đến 50 ký tự.' : null} />
          <Field label="Thời hạn (ngày)" value={draft.days} keyboardType="number-pad" maxLength={3}
            onChangeText={text => setDraft(d => (d ? { ...d, days: text.replace(/\D/g, '') } : d))} error={draft.days && !daysOk ? 'Từ 1 đến 365 ngày.' : null} />
          <Text style={styles.label}>Giá</Text>
          <MoneyInput value={draft.price} accessibilityLabel="Giá gói" placeholder="299.000" invalid={draft.price !== null && !priceOk}
            onChange={price => setDraft(d => (d ? { ...d, price } : d))} />
          {draft.price !== null && !priceOk && <Text style={styles.errorText}>Giá từ 1.000đ đến 50.000.000đ.</Text>}
          <Pressable accessibilityRole="switch" aria-checked={draft.isActive} onPress={() => setDraft(d => (d ? { ...d, isActive: !d.isActive } : d))} style={styles.toggle}>
            <Ionicons name={draft.isActive ? 'checkbox' : 'square-outline'} size={20} color={draft.isActive ? colors.green : colors.muted} />
            <Text style={styles.toggleText}>Đang bán (chủ sân thấy và mua được)</Text>
          </Pressable>
          {!!error && <Text accessibilityRole="alert" style={styles.errorText}>{error}</Text>}
          <View style={styles.actions}>
            <Pressable accessibilityRole="button" disabled={saving} onPress={() => { setDraft(null); setError(null); }} style={styles.ghost}>
              <Text style={styles.ghostText}>Hủy</Text>
            </Pressable>
            <Pressable accessibilityRole="button" disabled={saving || !nameOk || !daysOk || !priceOk} onPress={() => void save()}
              style={[styles.primary, (saving || !nameOk || !daysOk || !priceOk) && styles.disabled]}>
              {saving ? <ActivityIndicator color={colors.white} /> : <Text style={styles.primaryText}>Lưu gói</Text>}
            </Pressable>
          </View>
        </View>
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  card: { backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1', padding: 16, gap: 12 },
  head: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  title: { color: colors.ink, fontSize: 15, fontWeight: '800' },
  flex: { flex: 1, minWidth: 0 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  hint: { color: colors.muted, fontSize: 12, lineHeight: 18, marginTop: -4 },
  add: { flexDirection: 'row', alignItems: 'center', gap: 4, paddingHorizontal: 10, paddingVertical: 6, borderRadius: 9, borderWidth: 1, borderColor: colors.line },
  addText: { color: colors.green, fontWeight: '700', fontSize: 13 },
  plan: { flexDirection: 'row', alignItems: 'center', gap: 10, paddingVertical: 8, borderTopWidth: 1, borderColor: '#F0F1EA' },
  planName: { color: colors.ink, fontSize: 14, fontWeight: '700' },
  off: { color: colors.muted },
  planSub: { color: colors.muted, fontSize: 12, marginTop: 2 },
  form: { gap: 10, backgroundColor: '#F7F8F2', borderRadius: 12, padding: 12 },
  formTitle: { color: colors.ink, fontSize: 14, fontWeight: '800' },
  label: { color: colors.ink, fontSize: 13, fontWeight: '600', marginBottom: -4 },
  toggle: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  toggleText: { color: colors.ink, fontSize: 13 },
  actions: { flexDirection: 'row', justifyContent: 'flex-end', gap: 8 },
  primary: { backgroundColor: colors.green, borderRadius: 10, paddingHorizontal: 16, paddingVertical: 10, minHeight: 40, justifyContent: 'center' },
  primaryText: { color: colors.white, fontWeight: '700' },
  ghost: { paddingHorizontal: 12, paddingVertical: 10 },
  ghostText: { color: colors.muted, fontWeight: '700' },
  disabled: { opacity: 0.45 },
  errorText: { color: colors.error, fontSize: 12 },
  link: { color: colors.green, fontWeight: '700' },
});
