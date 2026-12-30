import React from 'react';
import { useWindowDimensions } from 'react-native';
import { createBottomTabNavigator } from '@react-navigation/bottom-tabs';
import AppTabBar, { TabConfig, WIDE_LAYOUT } from '../components/AppTabBar';
import AdminVenuesScreen from '../screens/Admin/AdminVenuesScreen';
import AdminFinanceScreen from '../screens/Admin/AdminFinanceScreen';
import AdminRevenueScreen from '../screens/Admin/AdminRevenueScreen';
import AdminStatsScreen from '../screens/Admin/AdminStatsScreen';
import AdminSettingsScreen from '../screens/Admin/AdminSettingsScreen';
import AccountScreen from '../screens/Auth/AccountScreen';
import { AdminTabRoutes } from './types';

const Tab = createBottomTabNavigator<AdminTabRoutes>();

const tabs: TabConfig = {
  AdminVenues: { label: 'Duyệt sân', icon: 'shield-checkmark-outline', activeIcon: 'shield-checkmark' },
  Finance: { label: 'Tài chính', icon: 'wallet-outline', activeIcon: 'wallet' },
  AdminRevenue: { label: 'Doanh thu', icon: 'trending-up-outline', activeIcon: 'trending-up' },
  Stats: { label: 'Thống kê', icon: 'bar-chart-outline', activeIcon: 'bar-chart' },
  Settings: { label: 'Cấu hình', icon: 'settings-outline', activeIcon: 'settings' },
  AdminAccount: { label: 'Tài khoản', icon: 'person-circle-outline', activeIcon: 'person-circle' },
};

export default function AdminTabs() {
  const { width } = useWindowDimensions();
  const wide = width >= WIDE_LAYOUT;
  return (
    <Tab.Navigator
      tabBar={props => <AppTabBar {...props} wide={wide} tabs={tabs} />}
      screenOptions={{ headerShown: false, tabBarPosition: wide ? 'left' : 'bottom' }}
    >
      <Tab.Screen name="AdminVenues" component={AdminVenuesScreen} options={{ title: 'Duyệt sân · Sun Sport' }} />
      <Tab.Screen name="Finance" component={AdminFinanceScreen} options={{ title: 'Tài chính · Sun Sport' }} />
      <Tab.Screen name="AdminRevenue" component={AdminRevenueScreen} options={{ title: 'Doanh thu · Sun Sport' }} />
      <Tab.Screen name="Stats" component={AdminStatsScreen} options={{ title: 'Thống kê · Sun Sport' }} />
      <Tab.Screen name="Settings" component={AdminSettingsScreen} options={{ title: 'Cấu hình · Sun Sport' }} />
      <Tab.Screen name="AdminAccount" component={AccountScreen} options={{ title: 'Tài khoản · Sun Sport' }} />
    </Tab.Navigator>
  );
}
