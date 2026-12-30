import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, useWindowDimensions, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Ionicons } from '@expo/vector-icons';
import AddressSearch from '../../components/AddressSearch';
import AuthField from '../../components/AuthField';
import LeafletMap from '../../components/map/LeafletMap';
import { isInVietnam } from '../../components/map/types';
import { Field } from '../../components/owner/FormControls';
import { WIDE_LAYOUT } from '../../components/AppTabBar';
import { colors } from '../../constants/theme';
import { accountService } from '../../services/accountService';
import { useAuthStore } from '../../store/useAuthStore';
import { useLocationStore } from '../../store/useLocationStore';
import { Profile, roleLabels } from '../../types/auth';

interface Form { name: string; phone: string; address: string; lat: number | null; lng: number | null }

const toForm = (p: Profile): Form => ({ name: p.name, phone: p.phone ?? '', address: p.address ?? '', lat: p.lat, lng: p.lng });
const sameForm = (a: Form, b: Form) =>
  a.name.trim() === b.name.trim() && a.phone.trim() === b.phone.trim() && a.address.trim() === b.address.trim()
  && a.lat === b.lat && a.lng === b.lng;

function initials(name: string): string {
  const words = name.trim().split(/\s+/).filter(Boolean);
  const last = words[words.length - 1] ?? '';
  const first = words.length > 1 ? words[0] ?? '' : '';
  return ((first[0] ?? '') + (last[0] ?? '')).toUpperCase() || '?';
}

function memberSince(iso: string): string {
  const d = new Date(iso);
  return Number.isFinite(d.getTime()) ? `Thành viên từ ${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')}/${d.getFullYear()}` : '';
}

/** Hồ sơ (tên, SĐT, địa chỉ + ghim cho người chơi), đổi mật khẩu và đăng xuất. Dùng chung ba vai trò. */
export default function AccountScreen() {
  const session = useAuthStore(state => state.session);
  const signOut = useAuthStore(state => state.signOut);
  const { width } = useWindowDimensions();
  const wide = width >= WIDE_LAYOUT;
  const [profile, setProfile] = useState<Profile | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [signingOut, setSigningOut] = useState(false);
  const [signOutError, setSignOutError] = useState('');

  const load = useCallback(async () => {
    setLoadError(null);
    try { setProfile(await accountService.getProfile()); }
    catch (reason) { setLoadError(reason instanceof Error ? reason.message : 'Chưa tải được hồ sơ.'); }
  }, []);
  useEffect(() => { void load(); }, [load]);

  if (!session) return null;
  const { user } = session;

  async function handleSignOut() {
    setSigningOut(true);
    try { await signOut(); }
    catch { setSignOutError('Chưa đăng xuất được. Vui lòng thử lại.'); setSigningOut(false); }
  }

  return (
    <SafeAreaView style={styles.safe} edges={wide ? [] : ['top']}>
      <ScrollView contentContainerStyle={[styles.scroll, wide && styles.scrollWide]} keyboardShouldPersistTaps="handled">
        <View style={styles.page}>
          <Text style={styles.kicker}>{roleLabels[user.role].toUpperCase()}</Text>
          <Text accessibilityRole="header" style={styles.title}>Tài khoản</Text>

          <View style={styles.identity}>
            <View style={styles.avatar}><Text style={styles.avatarText}>{initials(user.name)}</Text></View>
            <View style={styles.flex}>
              <Text style={styles.identityName} numberOfLines={1}>{user.name}</Text>
              <Text style={styles.meta} numberOfLines={1}>{user.email}{profile ? ` · ${memberSince(profile.createdAt)}` : ''}</Text>
            </View>
          </View>

          {!profile && !loadError && <View style={styles.center}><ActivityIndicator color={colors.green} /></View>}
          {!profile && loadError && (
            <View style={styles.center}>
              <Text style={styles.errorText}>{loadError}</Text>
              <Pressable accessibilityRole="button" onPress={() => void load()} style={styles.primary}><Text style={styles.primaryText}>Thử lại</Text></Pressable>
            </View>
          )}

          {profile && (
            <View style={[styles.columns, wide && styles.columnsWide]}>
              <ProfileCard profile={profile} onSaved={setProfile} style={wide ? styles.profileWide : undefined} />
              <View style={[styles.side, wide && styles.flex]}>
                <PasswordCard />
                <View style={styles.card}>
                  <Text style={styles.cardTitle}>Đăng xuất</Text>
                  <Text style={styles.meta}>Thoát khỏi Sun Sport trên thiết bị này.</Text>
                  {!!signOutError && <Text accessibilityRole="alert" style={styles.errorText}>{signOutError}</Text>}
                  <Pressable accessibilityRole="button" disabled={signingOut} onPress={() => void handleSignOut()} style={styles.secondary}>
                    {signingOut ? <ActivityIndicator color={colors.green} /> : <><Ionicons name="log-out-outline" size={18} color={colors.green} /><Text style={styles.secondaryText}>Đăng xuất</Text></>}
                  </Pressable>
                </View>
              </View>
            </View>
          )}
        </View>
      </ScrollView>
    </SafeAreaView>
  );
}

function ProfileCard({ profile, onSaved, style }: { profile: Profile; onSaved: (p: Profile) => void; style?: object }) {
  const updateUser = useAuthStore(state => state.updateUser);
  const { locate, locating, error: gpsError } = useLocationStore();
  const [form, setForm] = useState<Form>(() => toForm(profile));
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);
  const [mapFocus, setMapFocus] = useState(0);
  const isPlayer = profile.role === 'player';
  const phoneRequired = profile.role !== 'admin';
  const dirty = !sameForm(form, toForm(profile));
  const update = (patch: Partial<Form>) => { setForm(f => ({ ...f, ...patch })); setSaved(false); setError(null); };

  const markers = useMemo(() => (form.lat !== null && form.lng !== null
    ? [{ id: 'me', lat: form.lat, lng: form.lng, label: 'Vị trí của bạn', vip: false, selected: true }] : []), [form.lat, form.lng]);
  const pinOutside = form.lat !== null && form.lng !== null && !isInVietnam(form.lat, form.lng);

  function validate(): string | null {
    const name = form.name.trim().replace(/\s+/g, ' ');
    if (name.length < 2 || name.length > 100) return 'Họ tên từ 2 đến 100 ký tự.';
    const phone = form.phone.trim();
    if (!phone && phoneRequired) return 'Vui lòng nhập số điện thoại.';
    if (phone && !/^0\d{9}$/.test(phone)) return 'Số điện thoại gồm 10 chữ số và bắt đầu bằng 0.';
    if (pinOutside) return 'Vị trí ghim nằm ngoài khu vực hỗ trợ. Chạm lại đúng vị trí trên bản đồ.';
    return null;
  }

  async function save() {
    const problem = validate();
    if (problem) { setError(problem); return; }
    setSaving(true);
    setError(null);
    try {
      const next = await accountService.updateProfile(form);
      onSaved(next);
      setForm(toForm(next));
      updateUser(next);
      setSaved(true);
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa lưu được hồ sơ.');
    } finally {
      setSaving(false);
    }
  }

  return (
    <View style={[styles.card, style]}>
      <Text style={styles.cardTitle}>Hồ sơ</Text>
      <Field label="Họ và tên" value={form.name} onChangeText={name => update({ name })} maxLength={100} autoComplete="name" />
      <Field label={phoneRequired ? 'Số điện thoại' : 'Số điện thoại (không bắt buộc)'} value={form.phone}
        onChangeText={phone => update({ phone: phone.replace(/[^\d]/g, '') })} keyboardType="phone-pad" maxLength={10} autoComplete="tel"
        hint={profile.role === 'player' ? 'Chủ sân dùng số này để liên hệ khi bạn đặt sân.' : profile.role === 'owner' ? 'Hiển thị cho người chơi đã đặt sân của bạn.' : undefined} />
      <View>
        <Text style={styles.label}>Email đăng nhập</Text>
        <View style={styles.readonly}><Ionicons name="lock-closed-outline" size={15} color={colors.muted} /><Text selectable style={styles.readonlyText} numberOfLines={1}>{profile.email}</Text></View>
        <Text style={styles.hint}>Email dùng để đăng nhập nên không đổi được trong ứng dụng.</Text>
      </View>

      {isPlayer && (
        <>
          <Field label="Địa chỉ (không bắt buộc)" value={form.address} onChangeText={address => update({ address })} maxLength={255}
            placeholder="Ví dụ: 144 Xuân Thủy, Cầu Giấy, Hà Nội" />
          <AddressSearch address={form.address} onPick={r => { update({ lat: r.lat, lng: r.lng }); setMapFocus(k => k + 1); }} />
          <View style={styles.rowBetween}>
            <Text style={styles.label}>Vị trí trên bản đồ</Text>
            <View style={styles.row}>
              {form.lat !== null && (
                <Pressable accessibilityRole="button" onPress={() => update({ lat: null, lng: null })} style={styles.linkButton}>
                  <Ionicons name="close-circle-outline" size={14} color={colors.muted} /><Text style={styles.linkMuted}>Bỏ ghim</Text>
                </Pressable>
              )}
              <Pressable accessibilityRole="button" disabled={locating} onPress={async () => { const p = await locate(); if (p) { update({ lat: p.lat, lng: p.lng }); setMapFocus(k => k + 1); } }} style={styles.linkButton}>
                {locating ? <ActivityIndicator size="small" color={colors.green} /> : <Ionicons name="navigate-outline" size={14} color={colors.green} />}
                <Text style={styles.linkText}>Dùng vị trí hiện tại</Text>
              </Pressable>
            </View>
          </View>
          <LeafletMap markers={markers} user={null} focusKey={mapFocus} onSelect={() => undefined} onMapPress={point => update({ lat: point.lat, lng: point.lng })} style={styles.map} />
          <Text style={[styles.hint, pinOutside && styles.hintError]}>
            {gpsError ?? (form.lat !== null && form.lng !== null
              ? pinOutside ? 'Điểm này nằm ngoài khu vực hỗ trợ · chạm lại đúng vị trí.' : 'Đã ghim · chạm chỗ khác để đổi.'
              : 'Chạm vào bản đồ để ghim nơi bạn hay ở.')}
            {' '}Khi bạn không bật định vị, Sun Sport dùng điểm này để tính khoảng cách tới sân.
          </Text>
        </>
      )}

      {!!error && <Text accessibilityRole="alert" style={styles.errorText}>{error}</Text>}
      <View style={styles.actions}>
        {saved && !dirty && <View style={styles.row}><Ionicons name="checkmark-circle" size={16} color={colors.green} /><Text style={styles.savedText}>Đã lưu hồ sơ</Text></View>}
        <View style={styles.flex} />
        {dirty && <Pressable accessibilityRole="button" disabled={saving} onPress={() => { setForm(toForm(profile)); setError(null); }} style={styles.ghost}><Text style={styles.ghostText}>Hoàn tác</Text></Pressable>}
        <Pressable accessibilityRole="button" accessibilityState={{ disabled: !dirty || saving }} disabled={!dirty || saving} onPress={() => void save()} style={[styles.primary, (!dirty || saving) && styles.disabled]}>
          {saving ? <ActivityIndicator color={colors.white} /> : <Text style={styles.primaryText}>Lưu thay đổi</Text>}
        </Pressable>
      </View>
    </View>
  );
}

function PasswordCard() {
  const replaceSession = useAuthStore(state => state.replaceSession);
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const [confirm, setConfirm] = useState('');
  const [errors, setErrors] = useState<{ current?: string; next?: string; confirm?: string; form?: string }>({});
  const [busy, setBusy] = useState(false);
  const [done, setDone] = useState(false);

  async function submit() {
    const found: typeof errors = {};
    if (!current) found.current = 'Vui lòng nhập mật khẩu hiện tại.';
    if (next.length < 6) found.next = 'Mật khẩu mới từ 6 đến 72 ký tự.';
    else if (new TextEncoder().encode(next).length > 72) found.next = 'Mật khẩu mới quá dài.';
    else if (next === current) found.next = 'Mật khẩu mới phải khác mật khẩu hiện tại.';
    if (!found.next && confirm !== next) found.confirm = 'Mật khẩu nhập lại chưa khớp.';
    setErrors(found);
    if (Object.keys(found).length) return;
    setBusy(true);
    try {
      const session = await accountService.changePassword(current, next);
      await replaceSession(session);
      setCurrent(''); setNext(''); setConfirm('');
      setDone(true);
    } catch (reason) {
      const message = reason instanceof Error ? reason.message : 'Chưa đổi được mật khẩu.';
      const code = (reason as { code?: string }).code;
      setErrors(code === 'WRONG_PASSWORD' ? { current: message } : code === 'SAME_PASSWORD' ? { next: message } : { form: message });
    } finally {
      setBusy(false);
    }
  }

  const edit = (setter: (v: string) => void) => (value: string) => { setter(value); setDone(false); setErrors({}); };

  return (
    <View style={styles.card}>
      <Text style={styles.cardTitle}>Đổi mật khẩu</Text>
      <Text style={styles.meta}>Sau khi đổi, Sun Sport đăng xuất tài khoản trên mọi thiết bị khác.</Text>
      <View style={styles.gapTop}>
        <AuthField label="Mật khẩu hiện tại" icon="lock-closed-outline" password value={current} onChangeText={edit(setCurrent)} error={errors.current} autoComplete="current-password" />
        <AuthField label="Mật khẩu mới" icon="key-outline" password value={next} onChangeText={edit(setNext)} error={errors.next} autoComplete="new-password" placeholder="Ít nhất 6 ký tự" />
        <AuthField label="Nhập lại mật khẩu mới" icon="key-outline" password value={confirm} onChangeText={edit(setConfirm)} error={errors.confirm} autoComplete="new-password"
          onSubmitEditing={() => void submit()} />
      </View>
      {!!errors.form && <Text accessibilityRole="alert" style={styles.errorText}>{errors.form}</Text>}
      {done && <View style={styles.row}><Ionicons name="checkmark-circle" size={16} color={colors.green} /><Text style={styles.savedText}>Đã đổi mật khẩu. Các thiết bị khác đã bị đăng xuất.</Text></View>}
      <Pressable accessibilityRole="button" disabled={busy} onPress={() => void submit()} style={[styles.primary, styles.fullButton, busy && styles.disabled]}>
        {busy ? <ActivityIndicator color={colors.white} /> : <Text style={styles.primaryText}>Đổi mật khẩu</Text>}
      </Pressable>
    </View>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  scroll: { padding: 20, paddingBottom: 32 },
  scrollWide: { paddingHorizontal: 44, paddingTop: 36 },
  page: { width: '100%', maxWidth: 1080, alignSelf: 'center', gap: 14 },
  flex: { flex: 1, minWidth: 0 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 6 },
  rowBetween: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 8, flexWrap: 'wrap' },
  kicker: { color: '#829171', fontSize: 10, fontWeight: '700', letterSpacing: 1.6 },
  title: { color: colors.ink, fontSize: 24, fontWeight: '800', letterSpacing: -0.6, marginTop: -10 },
  identity: { flexDirection: 'row', alignItems: 'center', gap: 14, backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1', padding: 16 },
  avatar: { width: 52, height: 52, borderRadius: 26, backgroundColor: colors.greenLight, alignItems: 'center', justifyContent: 'center' },
  avatarText: { color: colors.green, fontSize: 18, fontWeight: '800' },
  identityName: { color: colors.ink, fontSize: 17, fontWeight: '800' },
  center: { paddingVertical: 48, alignItems: 'center', gap: 12 },
  columns: { gap: 14 },
  columnsWide: { flexDirection: 'row', alignItems: 'flex-start' },
  profileWide: { flex: 1.25, minWidth: 0 },
  side: { gap: 14 },
  card: { backgroundColor: colors.white, borderRadius: 16, borderWidth: 1, borderColor: '#E8EAE1', padding: 18, gap: 12 },
  cardTitle: { color: colors.ink, fontSize: 16, fontWeight: '800' },
  gapTop: { marginTop: 4 },
  label: { color: colors.ink, fontWeight: '600', fontSize: 13, marginBottom: 8 },
  meta: { color: colors.muted, fontSize: 12, marginTop: 2, lineHeight: 18 },
  hint: { color: colors.muted, fontSize: 12, marginTop: 6, lineHeight: 18 },
  hintError: { color: colors.error },
  readonly: { flexDirection: 'row', alignItems: 'center', gap: 8, backgroundColor: '#F4F5EF', borderRadius: 10, paddingHorizontal: 12, paddingVertical: 12 },
  readonlyText: { color: colors.ink, fontSize: 14, flex: 1 },
  linkButton: { flexDirection: 'row', alignItems: 'center', gap: 4, paddingVertical: 4 },
  linkText: { color: colors.green, fontSize: 13, fontWeight: '700' },
  linkMuted: { color: colors.muted, fontSize: 13, fontWeight: '600' },
  map: { height: 240, borderRadius: 14, overflow: 'hidden', borderWidth: 1, borderColor: colors.line },
  actions: { flexDirection: 'row', alignItems: 'center', gap: 10, marginTop: 4 },
  savedText: { color: colors.green, fontSize: 13, fontWeight: '600', flexShrink: 1 },
  errorText: { color: colors.error, fontSize: 13 },
  primary: { backgroundColor: colors.green, borderRadius: 11, paddingHorizontal: 18, paddingVertical: 12, alignItems: 'center', justifyContent: 'center', minHeight: 44 },
  primaryText: { color: colors.white, fontWeight: '700', fontSize: 14 },
  fullButton: { alignSelf: 'stretch' },
  disabled: { opacity: 0.45 },
  ghost: { paddingHorizontal: 14, paddingVertical: 12 },
  ghostText: { color: colors.muted, fontWeight: '700', fontSize: 14 },
  secondary: { flexDirection: 'row', gap: 8, alignItems: 'center', justifyContent: 'center', borderWidth: 1, borderColor: colors.line, borderRadius: 11, paddingVertical: 12, minHeight: 44 },
  secondaryText: { color: colors.green, fontSize: 14, fontWeight: '700' },
});
