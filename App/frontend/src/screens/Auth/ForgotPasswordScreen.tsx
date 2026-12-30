import React, { useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Keyboard, KeyboardAvoidingView, Platform, Pressable, ScrollView, StyleSheet, Text, type TextInputInstance, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Ionicons } from '@expo/vector-icons';
import { NativeStackScreenProps } from '@react-navigation/native-stack';
import Brand from '../../components/Brand';
import AuthField from '../../components/AuthField';
import { colors } from '../../constants/theme';
import { RootRoutes } from '../../navigation/types';
import { authService } from '../../services/authService';
import { ApiError } from '../../api/axiosClient';

type Props = NativeStackScreenProps<RootRoutes, 'ForgotPassword'>;
type Step = 'email' | 'reset' | 'done';

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const passwordBytes = (value: string) => new TextEncoder().encode(value).length;

/** Quên mật khẩu: (1) nhập email nhận mã 6 số, (2) nhập mã và mật khẩu mới, (3) quay lại đăng nhập. */
export default function ForgotPasswordScreen({ navigation, route }: Props) {
  const [step, setStep] = useState<Step>('email');
  const [email, setEmail] = useState(route.params?.email ?? '');
  const [code, setCode] = useState('');
  const [password, setPassword] = useState('');
  const [confirm, setConfirm] = useState('');
  const [submitted, setSubmitted] = useState(false);
  const [busy, setBusy] = useState<'send' | 'reset' | null>(null);
  const [error, setError] = useState<string | null>(null);
  /** Lỗi của chính ô email từ backend, ví dụ "Tài khoản không tồn tại trong hệ thống." */
  const [emailServerError, setEmailServerError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [resendAt, setResendAt] = useState(0);
  const [now, setNow] = useState(Date.now());
  const passwordInput = useRef<TextInputInstance>(null);
  const confirmInput = useRef<TextInputInstance>(null);

  useEffect(() => {
    if (step !== 'reset' || resendAt <= Date.now()) return;
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, [step, resendAt]);
  const resendIn = Math.max(0, Math.ceil((resendAt - now) / 1000));

  const emailError = submitted && step === 'email' ? (!email.trim() ? 'Vui lòng nhập email.' : !EMAIL.test(email.trim()) ? 'Email không đúng định dạng.' : '') : '';
  const codeError = submitted && step === 'reset' && !/^\d{6}$/.test(code) ? 'Mã xác nhận gồm 6 chữ số.' : '';
  const passwordError = submitted && step === 'reset' && (password.length < 6 || passwordBytes(password) > 72) ? 'Mật khẩu mới từ 6 đến 72 ký tự.' : '';
  const confirmError = submitted && step === 'reset' && confirm !== password ? 'Mật khẩu nhập lại không khớp.' : '';

  async function sendCode() {
    if (busy) return;
    setSubmitted(true);
    setError(null);
    if (!EMAIL.test(email.trim())) return;
    Keyboard.dismiss();
    setBusy('send');
    try {
      const result = await authService.forgotPassword(email);
      setNotice(result.message);
      setResendAt(Date.now() + result.resendAfterSeconds * 1000);
      setNow(Date.now());
      setSubmitted(false);
      setStep('reset');
    } catch (reason) {
      if (reason instanceof ApiError && reason.code === 'ACCOUNT_NOT_FOUND') {
        setEmailServerError(reason.message);
        if (step !== 'email') { setStep('email'); setSubmitted(false); }
      } else {
        setError(reason instanceof Error ? reason.message : 'Chưa gửi được mã. Vui lòng thử lại.');
      }
    } finally {
      setBusy(null);
    }
  }

  async function reset() {
    if (busy) return;
    setSubmitted(true);
    setError(null);
    if (!/^\d{6}$/.test(code) || password.length < 6 || passwordBytes(password) > 72 || confirm !== password) return;
    Keyboard.dismiss();
    setBusy('reset');
    try {
      const result = await authService.resetPassword(email, code, password);
      setNotice(result.message);
      setStep('done');
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Chưa đặt lại được mật khẩu. Vui lòng thử lại.');
    } finally {
      setBusy(null);
    }
  }

  const backToLogin = () => navigation.navigate('Login', { email: email.trim() });

  return (
    <SafeAreaView style={styles.safe}>
      <KeyboardAvoidingView style={styles.safe} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
        <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={styles.scroll}>
          <View style={styles.page}>
            <Brand />
            <View style={styles.card}>
              <View style={styles.icon}>
                <Ionicons name={step === 'done' ? 'checkmark-circle-outline' : step === 'reset' ? 'mail-open-outline' : 'key-outline'} size={26} color={colors.green} />
              </View>
              <Text style={styles.kicker}>{step === 'email' ? 'BƯỚC 1/2' : step === 'reset' ? 'BƯỚC 2/2' : 'HOÀN TẤT'}</Text>
              <Text accessibilityRole="header" style={styles.title}>
                {step === 'email' ? 'Quên mật khẩu?' : step === 'reset' ? 'Nhập mã xác nhận' : 'Đã đổi mật khẩu'}
              </Text>

              {step === 'email' && (
                <>
                  <Text style={styles.subtitle}>Nhập email bạn đã dùng để đăng ký. Sun Sport sẽ gửi mã 6 số để bạn đặt mật khẩu mới.</Text>
                  <AuthField label="Email" icon="mail-outline" placeholder="Nhập địa chỉ email của bạn" keyboardType="email-address" autoComplete="email"
                    textContentType="username" value={email} maxLength={150} editable={!busy} returnKeyType="send"
                    onChangeText={value => { setEmail(value); setError(null); setEmailServerError(null); }} onSubmitEditing={() => void sendCode()} error={emailError || emailServerError || undefined} />
                </>
              )}

              {step === 'reset' && (
                <>
                  {!!notice && <View style={styles.notice}><Ionicons name="information-circle-outline" size={18} color={colors.green} /><Text style={styles.noticeText}>{notice} Nhớ xem cả thư mục Spam.</Text></View>}
                  <AuthField label="Mã xác nhận" icon="keypad-outline" placeholder="6 chữ số trong email" keyboardType="number-pad" autoComplete="one-time-code"
                    textContentType="oneTimeCode" value={code} maxLength={6} editable={!busy} returnKeyType="next"
                    onChangeText={value => { setCode(value.replace(/\D/g, '')); setError(null); }} onSubmitEditing={() => passwordInput.current?.focus()} error={codeError || undefined} />
                  <AuthField ref={passwordInput} label="Mật khẩu mới" icon="lock-closed-outline" placeholder="Từ 6 ký tự" autoComplete="new-password" textContentType="newPassword"
                    value={password} maxLength={72} editable={!busy} returnKeyType="next" password
                    onChangeText={value => { setPassword(value); setError(null); }} onSubmitEditing={() => confirmInput.current?.focus()} error={passwordError || undefined} />
                  <AuthField ref={confirmInput} label="Nhập lại mật khẩu mới" icon="lock-closed-outline" placeholder="Nhập lại mật khẩu mới" autoComplete="new-password" textContentType="newPassword"
                    value={confirm} maxLength={72} editable={!busy} returnKeyType="go" password
                    onChangeText={value => { setConfirm(value); setError(null); }} onSubmitEditing={() => void reset()} error={confirmError || undefined} />
                </>
              )}

              {step === 'done' && <Text style={styles.subtitle}>{notice}</Text>}

              {!!error && <View accessibilityRole="alert" style={styles.error}><Ionicons name="alert-circle-outline" size={19} color={colors.error} /><Text style={styles.errorText}>{error}</Text></View>}

              {step === 'email' && (
                <Pressable accessibilityRole="button" disabled={!!busy} onPress={() => void sendCode()} style={({ pressed }) => [styles.primary, pressed && styles.pressed, !!busy && styles.loading]}>
                  {busy ? <ActivityIndicator color={colors.white} /> : <><Text style={styles.primaryText}>Gửi mã xác nhận</Text><Ionicons name="send-outline" size={17} color={colors.white} /></>}
                </Pressable>
              )}
              {step === 'reset' && (
                <>
                  <Pressable accessibilityRole="button" disabled={!!busy} onPress={() => void reset()} style={({ pressed }) => [styles.primary, pressed && styles.pressed, !!busy && styles.loading]}>
                    {busy === 'reset' ? <ActivityIndicator color={colors.white} /> : <Text style={styles.primaryText}>Đặt lại mật khẩu</Text>}
                  </Pressable>
                  <View style={styles.links}>
                    <Pressable accessibilityRole="button" disabled={!!busy} onPress={() => { setStep('email'); setCode(''); setError(null); setSubmitted(false); }} hitSlop={6}>
                      <Text style={styles.link}>Đổi email</Text>
                    </Pressable>
                    <Pressable accessibilityRole="button" disabled={!!busy || resendIn > 0} onPress={() => void sendCode()} hitSlop={6}>
                      {busy === 'send' ? <ActivityIndicator size="small" color={colors.green} />
                        : <Text style={[styles.link, resendIn > 0 && styles.linkOff]}>{resendIn > 0 ? `Gửi lại mã sau ${resendIn}s` : 'Gửi lại mã'}</Text>}
                    </Pressable>
                  </View>
                </>
              )}
              {step === 'done' && (
                <Pressable accessibilityRole="button" onPress={backToLogin} style={({ pressed }) => [styles.primary, pressed && styles.pressed]}>
                  <Text style={styles.primaryText}>Đăng nhập</Text><Ionicons name="arrow-forward" size={19} color={colors.white} />
                </Pressable>
              )}

              {step !== 'done' && (
                <Pressable accessibilityRole="button" onPress={backToLogin} style={styles.back}>
                  <Ionicons name="arrow-back" size={16} color={colors.muted} /><Text style={styles.backText}>Quay lại đăng nhập</Text>
                </Pressable>
              )}
            </View>
          </View>
        </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  scroll: { flexGrow: 1 },
  page: { flex: 1, width: '100%', maxWidth: 470, alignSelf: 'center', paddingHorizontal: 22, paddingVertical: 28, gap: 28, justifyContent: 'center' },
  card: { backgroundColor: colors.white, paddingHorizontal: 26, paddingVertical: 28, borderRadius: 21, borderWidth: 1, borderColor: '#E8EAE1', boxShadow: '0px 16px 50px rgba(40, 64, 34, 0.045)' },
  icon: { backgroundColor: '#F0F3E9', width: 49, height: 49, borderRadius: 15, alignItems: 'center', justifyContent: 'center', marginBottom: 22 },
  kicker: { color: '#829171', fontSize: 9, fontWeight: '700', letterSpacing: 1.8, marginBottom: 10 },
  title: { fontSize: 27, fontWeight: '700', color: colors.ink, letterSpacing: -0.8 },
  subtitle: { color: colors.muted, fontSize: 13, marginTop: 10, marginBottom: 24, lineHeight: 21 },
  notice: { flexDirection: 'row', gap: 8, alignItems: 'flex-start', backgroundColor: colors.greenLight, borderRadius: 10, padding: 12, marginTop: 16, marginBottom: 20 },
  noticeText: { color: colors.green, fontSize: 12, lineHeight: 19, flex: 1 },
  error: { backgroundColor: colors.errorBackground, borderRadius: 9, padding: 12, gap: 8, flexDirection: 'row', alignItems: 'center', marginBottom: 15 },
  errorText: { color: colors.error, fontSize: 12, lineHeight: 19, flex: 1 },
  primary: { backgroundColor: colors.green, minHeight: 53, flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: 10, borderRadius: 11, marginTop: 4 },
  pressed: { backgroundColor: '#1B3F2A' },
  loading: { opacity: 0.7 },
  primaryText: { color: colors.white, fontWeight: '600', fontSize: 14 },
  links: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', marginTop: 16 },
  link: { color: colors.green, fontWeight: '600', fontSize: 13 },
  linkOff: { color: colors.muted },
  back: { flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: 6, marginTop: 22, paddingVertical: 6 },
  backText: { color: colors.muted, fontSize: 13, fontWeight: '600' },
});
