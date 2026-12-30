import React from 'react';
import { Text } from 'react-native';
import ColumnChart, { chartText } from '../charts/ColumnChart';
import { OwnerRevenueDay } from '../../types/ownerReport';
import { formatAxisMoney, formatIsoDay, formatIsoShort, formatPrice } from '../../utils/format';

/** Cột "thực nhận theo ngày" của chủ sân. */
export default function RevenueChart({ days, today }: { days: OwnerRevenueDay[]; today: string }) {
  return (
    <ColumnChart
      data={days.map(d => ({
        key: d.date, value: d.net, label: formatIsoShort(d.date),
        accessibilityLabel: `${formatIsoShort(d.date)}: thực nhận ${formatPrice(d.net)}, ${d.bookings} lượt đặt`,
      }))}
      formatTick={formatAxisMoney}
      hint="Chạm vào một cột để xem số liệu của ngày đó."
      emptyText="Chưa có khoản thanh toán nào trong khoảng này."
      renderReadout={i => {
        const d = days[i]!;
        return (
          <>
            <Text style={chartText.day}>{formatIsoDay(d.date, today)}</Text>
            <Text style={chartText.value}>{formatPrice(d.net)}</Text>
            <Text style={chartText.sub}>Khách trả {formatPrice(d.gross)} · {d.bookings} lượt đặt</Text>
          </>
        );
      }}
    />
  );
}
