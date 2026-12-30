import React from 'react';
import { Image, View, Text, StyleSheet } from 'react-native';
import { colors } from '../constants/theme';

export default function Brand() {
  return (
    <View style={styles.brand} accessibilityLabel="Sun Sport">
      <Image source={require('../../assets/logo.png')} style={styles.logo} accessibilityIgnoresInvertColors />
      <View><Text style={styles.name}>SUN SPORT</Text><Text style={styles.tag}>CÙNG NHAU RA SÂN</Text></View>
    </View>
  );
}

const styles = StyleSheet.create({
  brand: { flexDirection: 'row', alignItems: 'center', gap: 11 },
  // Logo đặt sân (frontend/assets/logo.png, đã bo góc sẵn).
  logo: { width: 46, height: 46, borderRadius: 12 },
  name: { fontSize: 21, fontWeight: '900', letterSpacing: 1.5, color: colors.ink },
  tag: { fontSize: 8, letterSpacing: 2.2, fontWeight: '700', color: colors.green, marginTop: 3 },
});
