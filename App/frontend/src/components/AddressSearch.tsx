import React, { useEffect, useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, Text, View } from 'react-native';
import { Ionicons } from '@expo/vector-icons';
import { colors } from '../constants/theme';
import { geocodeService } from '../services/geocodeService';
import { GeocodeResult } from '../types/geocode';

/**
 * Nút "Ghim theo địa chỉ": tìm tọa độ của địa chỉ đã nhập, ghim ngay kết quả khớp nhất và cho chọn kết quả khác.
 * Chỉ tìm khi bấm nút (điều khoản Nominatim không cho gợi ý-khi-gõ).
 */
export default function AddressSearch({ address, onPick }: { address: string; onPick: (result: GeocodeResult) => void }) {
  const [results, setResults] = useState<GeocodeResult[] | null>(null);
  const [picked, setPicked] = useState(0);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const query = address.trim();

  // Địa chỉ đổi thì kết quả cũ không còn đúng.
  useEffect(() => { setResults(null); setError(null); }, [query]);

  async function search() {
    setLoading(true);
    setError(null);
    try {
      const found = await geocodeService.search(query);
      setResults(found);
      setPicked(0);
      if (found[0]) onPick(found[0]);
    } catch (reason) {
      setResults(null);
      setError(reason instanceof Error ? reason.message : 'Chưa tìm được địa chỉ. Vui lòng chạm trực tiếp lên bản đồ.');
    } finally {
      setLoading(false);
    }
  }

  const choose = (index: number) => {
    const result = results?.[index];
    if (!result) return;
    setPicked(index);
    onPick(result);
  };
  const current = results?.[picked];

  return (
    <View style={styles.wrap}>
      <Pressable accessibilityRole="button" disabled={loading || query.length < 3} onPress={() => void search()}
        style={[styles.button, (loading || query.length < 3) && styles.disabled]}>
        {loading ? <ActivityIndicator size="small" color={colors.green} /> : <Ionicons name="search" size={15} color={colors.green} />}
        <Text style={styles.buttonText}>{loading ? 'Đang tìm trên bản đồ…' : 'Ghim theo địa chỉ này'}</Text>
      </Pressable>

      {!!error && <Text accessibilityRole="alert" style={styles.error}>{error}</Text>}

      {results && results.length === 0 && (
        <Text style={styles.note}>Không tìm thấy địa chỉ này trên bản đồ. Thử ghi thêm phường, quận, thành phố, hoặc chạm trực tiếp lên bản đồ.</Text>
      )}

      {current && (
        <View style={styles.result}>
          <View style={styles.row}>
            <Ionicons name="checkmark-circle" size={16} color={colors.green} />
            <Text style={styles.resultTitle} numberOfLines={2}>Đã ghim: {current.label}</Text>
          </View>
          {current.approximate && (
            <Text style={styles.warning}>Vị trí gần đúng theo tên đường/khu vực. Phóng to bản đồ và chạm lại đúng cổng nếu cần.</Text>
          )}
          {results && results.length > 1 && (
            <>
              <Text style={styles.note}>Không đúng chỗ? Chọn kết quả khác:</Text>
              {results.map((r, i) => i === picked ? null : (
                <Pressable key={`${r.lat},${r.lng},${i}`} accessibilityRole="button" onPress={() => choose(i)} style={styles.option}>
                  <Ionicons name="location-outline" size={14} color={colors.muted} />
                  <Text style={styles.optionText} numberOfLines={2}>{r.fullAddress}</Text>
                </Pressable>
              ))}
            </>
          )}
          <Text style={styles.attribution}>Dữ liệu địa chỉ © OpenStreetMap</Text>
        </View>
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  wrap: { gap: 8, marginTop: -4 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 6 },
  button: { flexDirection: 'row', alignItems: 'center', gap: 6, alignSelf: 'flex-start', borderWidth: 1, borderColor: colors.line, borderRadius: 10, paddingHorizontal: 12, paddingVertical: 8, backgroundColor: colors.white },
  buttonText: { color: colors.green, fontSize: 13, fontWeight: '700' },
  disabled: { opacity: 0.45 },
  error: { color: colors.error, fontSize: 12, lineHeight: 18 },
  note: { color: colors.muted, fontSize: 12, lineHeight: 18 },
  result: { backgroundColor: '#F7F8F2', borderRadius: 12, padding: 10, gap: 6 },
  resultTitle: { color: colors.ink, fontSize: 13, fontWeight: '700', flex: 1 },
  warning: { color: '#7A5A10', fontSize: 12, lineHeight: 18 },
  option: { flexDirection: 'row', alignItems: 'center', gap: 6, paddingVertical: 6, paddingHorizontal: 8, borderRadius: 8, backgroundColor: colors.white },
  optionText: { color: colors.ink, fontSize: 12, flex: 1 },
  attribution: { color: colors.muted, fontSize: 10 },
});
