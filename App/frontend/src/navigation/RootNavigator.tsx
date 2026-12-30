import React, { useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, Text, View } from 'react-native';
import { createNavigationContainerRef, NavigationContainer } from '@react-navigation/native';
import { createNativeStackNavigator } from '@react-navigation/native-stack';
import LoginScreen from '../screens/Auth/LoginScreen';
import AccountScreen from '../screens/Auth/AccountScreen';
import RegisterScreen from '../screens/Auth/RegisterScreen';
import ForgotPasswordScreen from '../screens/Auth/ForgotPasswordScreen';
import VenueDetailScreen from '../screens/Player/VenueDetailScreen';
import BookingHoldScreen from '../screens/Player/BookingHoldScreen';
import PaymentScreen from '../screens/Player/PaymentScreen';
import PlayerTabs from './PlayerTabs';
import OwnerTabs from './OwnerTabs';
import AdminTabs from './AdminTabs';
import AdminVenueReviewScreen from '../screens/Admin/AdminVenueReviewScreen';
import OwnerVenueEditorScreen from '../screens/Owner/OwnerVenueEditorScreen';
import OwnerVipScreen from '../screens/Owner/OwnerVipScreen';
import { useAuthStore } from '../store/useAuthStore';
import { colors } from '../constants/theme';
import Brand from '../components/Brand';
import { roleLabels } from '../types/auth';
import { RootRoutes } from './types';
import { isMiniApp, launchContext } from '../utils/miniApp';
import { chatContextService } from '../services/chatContextService';

const Stack = createNativeStackNavigator<RootRoutes>();
const routeNames = { player: 'Player', owner: 'Owner', admin: 'Admin' } as const;
const navigationRef = createNavigationContainerRef<RootRoutes>();

type ChatLaunchState = { kind: 'waiting' | 'loading' | 'done' | 'error'; message?: string };

export default function RootNavigator() {
  const { session, status, initialize, signOut, initializationError } = useAuthStore();
  useEffect(() => { void initialize(); }, [initialize]);

  // Mini App mở từ link OA có ?ctx=<mã>: đăng nhập người chơi xong thì lấy yêu cầu đã nhắn và mở tab Gợi ý AI (một lần).
  const isPlayer = session?.user.role === 'player';
  const [navReady, setNavReady] = useState(false);
  const [chatLaunch, setChatLaunch] = useState<ChatLaunchState>({ kind: 'waiting' });
  const chatHandled = useRef(false);
  useEffect(() => {
    if (!launchContext || !isPlayer || !navReady || chatHandled.current) return;
    chatHandled.current = true;
    setChatLaunch({ kind: 'loading' });
    chatContextService.get(launchContext).then(chat => {
      setChatLaunch({ kind: 'done', message: chat.summary });
      if (navigationRef.isReady()) navigationRef.navigate('Player', { screen: 'Suggest', params: { chat, nonce: Date.now() } });
    }).catch(reason => {
      setChatLaunch({ kind: 'error', message: reason instanceof Error ? reason.message : 'Chưa lấy được yêu cầu từ khung chat.' });
    });
  }, [isPlayer, navReady]);
  useEffect(() => {
    if (!session) return;
    const timer = setTimeout(() => { void signOut(); }, Math.max(0, Date.parse(session.expiresAt) - Date.now()));
    return () => clearTimeout(timer);
  }, [session, signOut]);

  if (status === 'loading' || status === 'unavailable') {
    return <View style={styles.loading}>
      <Brand />
      {status === 'loading' ? <><ActivityIndicator color={colors.green} style={styles.spinner} /><Text style={styles.message}>Đang mở Sun Sport…</Text></> : <>
        <Text accessibilityRole="alert" style={styles.message}>{initializationError}</Text>
        <Pressable accessibilityRole="button" style={styles.button} onPress={() => void initialize()}><Text style={styles.buttonText}>Thử lại</Text></Pressable>
        <Pressable accessibilityRole="button" style={styles.link} onPress={() => void signOut()}><Text style={styles.message}>Về màn hình đăng nhập</Text></Pressable>
      </>}
    </View>;
  }

  // Mini App trong Zalo chỉ dành cho người chơi.
  if (isMiniApp && session && session.user.role !== 'player') {
    return <View style={styles.loading}>
      <Brand />
      <Text style={styles.message}>Mini App Sun Sport chỉ dành cho tài khoản người chơi. Chủ sân và quản trị viên vui lòng dùng ứng dụng hoặc trang web Sun Sport.</Text>
      <Pressable accessibilityRole="button" style={styles.button} onPress={() => void signOut()}><Text style={styles.buttonText}>Đăng xuất</Text></Pressable>
    </View>;
  }

  return <View style={styles.root}>
    {launchContext && <View style={styles.chatBanner}>
      <Text style={[styles.chatBannerText, chatLaunch.kind === 'error' && styles.chatBannerError]} numberOfLines={2}>
        {chatLaunchText(chatLaunch, isPlayer)}
      </Text>
    </View>}
    <NavigationContainer ref={navigationRef} onReady={() => setNavReady(true)}>
    <Stack.Navigator screenOptions={{ headerShown: false, animation: 'fade' }}>
      {session?.user.role === 'player' ? <>
          <Stack.Screen name="Player" component={PlayerTabs} navigationKey="player" />
          <Stack.Screen name="VenueDetail" component={VenueDetailScreen} options={({ route }) => ({ title: `${route.params.name} · Sun Sport` })} />
          <Stack.Screen name="BookingHold" component={BookingHoldScreen} options={{ title: 'Chi tiết đặt sân · Sun Sport' }} />
          <Stack.Screen name="Payment" component={PaymentScreen} options={{ title: 'Thanh toán · Sun Sport' }} />
        </>
        : session?.user.role === 'owner' ? <>
          <Stack.Screen name="Owner" component={OwnerTabs} navigationKey="owner" />
          <Stack.Screen name="OwnerVenueEditor" component={OwnerVenueEditorScreen} options={({ route }) => ({ title: `${route.params?.venueId ? 'Sửa' : 'Đăng ký'} cụm sân · Sun Sport` })} />
          <Stack.Screen name="OwnerVip" component={OwnerVipScreen} options={({ route }) => ({ title: `Gói VIP · ${route.params.name} · Sun Sport` })} />
        </>
        : session?.user.role === 'admin' ? <>
          <Stack.Screen name="Admin" component={AdminTabs} navigationKey="admin" />
          <Stack.Screen name="AdminVenueReview" component={AdminVenueReviewScreen} options={{ title: 'Xem xét cụm sân · Sun Sport' }} />
        </>
        : session ? <Stack.Screen name={routeNames[session.user.role]} component={AccountScreen} navigationKey={session.user.role} options={{ title: `${roleLabels[session.user.role]} · Sun Sport` }} />
        : <>
          <Stack.Screen name="Login" component={LoginScreen} options={{ title: 'Đăng nhập · Sun Sport' }} />
          <Stack.Screen name="Register" component={RegisterScreen} options={{ title: 'Đăng ký · Sun Sport' }} />
          <Stack.Screen name="ForgotPassword" component={ForgotPasswordScreen} options={{ title: 'Quên mật khẩu · Sun Sport' }} />
        </>}
    </Stack.Navigator>
  </NavigationContainer>
  </View>;
}

function chatLaunchText(state: ChatLaunchState, isPlayer: boolean): string {
  if (state.kind === 'loading') return 'Mở từ khung chat · đang lấy yêu cầu bạn vừa nhắn…';
  if (state.kind === 'done') return `Từ khung chat: ${state.message}`;
  if (state.kind === 'error') return state.message ?? 'Chưa lấy được yêu cầu từ khung chat.';
  return isPlayer ? 'Mở từ khung chat' : 'Mở từ khung chat · đăng nhập để xem gợi ý theo yêu cầu bạn vừa nhắn';
}

const styles = StyleSheet.create({
  root: { flex: 1 },
  chatBanner: { backgroundColor: colors.greenLight, paddingVertical: 6, paddingHorizontal: 12 },
  chatBannerText: { color: colors.green, fontSize: 13, textAlign: 'center' },
  chatBannerError: { color: colors.error },
  loading: { flex: 1, backgroundColor: colors.background, alignItems: 'center', justifyContent: 'center', padding: 30 },
  spinner: { marginTop: 30 },
  message: { color: colors.muted, fontSize: 14, lineHeight: 23, textAlign: 'center', marginTop: 18 },
  button: { backgroundColor: colors.green, borderRadius: 10, padding: 15, marginTop: 23 },
  buttonText: { color: colors.white, fontWeight: '600' },
  link: { padding: 8 },
});
