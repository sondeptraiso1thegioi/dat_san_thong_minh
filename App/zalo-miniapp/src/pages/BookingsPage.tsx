import { useCallback, useEffect, useState } from "react";
import { Button, Header, Page, Spinner } from "zmp-ui";
import { bookingService } from "../services/bookingService";
import { BookingListItem, BookingListView } from "../types/booking";
import { sportLabels } from "../constants/sports";
import { bookingStatusView, paymentLabels } from "../constants/status";
import { formatDay, formatPrice, formatTime } from "../utils/format";

const filters: { value: BookingListView; label: string }[] = [
  { value: "all", label: "Tất cả" },
  { value: "upcoming", label: "Sắp tới" },
  { value: "history", label: "Lịch sử" },
];

export default function BookingsPage() {
  const [view, setView] = useState<BookingListView>("all");
  const [items, setItems] = useState<BookingListItem[]>([]);
  const [page, setPage] = useState(1);
  const [totalPages, setTotalPages] = useState(1);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async (nextView: BookingListView, nextPage: number) => {
    setLoading(true);
    setError(null);
    try {
      const result = await bookingService.getBookings(nextView, nextPage, 20);
      setItems(previous => (nextPage === 1 ? result.items : [...previous, ...result.items]));
      setPage(result.page);
      setTotalPages(result.totalPages);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Không tải được lịch đặt.");
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => { void load(view, 1); }, [view, load]);

  return (
    <Page className="page">
      <Header title="Lịch đặt" showBackIcon={false} />
      <div className="content">
        <div className="chips">
          {filters.map(filter => (
            <button key={filter.value} type="button"
              className={`chip${filter.value === view ? " chip-active" : ""}`}
              onClick={() => setView(filter.value)}>
              {filter.label}
            </button>
          ))}
        </div>

        {error && (
          <div className="error">
            {error} <button type="button" className="link" onClick={() => void load(view, 1)}>Thử lại</button>
          </div>
        )}

        {!loading && !error && items.length === 0 && <div className="card muted">Chưa có lượt đặt nào.</div>}

        {items.map(item => {
          const state = bookingStatusView[item.status];
          const payment = item.paymentStatus ? paymentLabels[item.paymentStatus] ?? item.paymentStatus : null;
          return (
            <div key={item.id} className="card">
              <div className="row-between">
                <div className="card-title">{item.venueName}</div>
                <span className="badge" style={{ color: state.color, background: state.background }}>{state.label}</span>
              </div>
              <div className="small">{item.courtName} · {sportLabels[item.sport]}</div>
              <div className="small">{formatDay(item.startAt)} · {formatTime(item.startAt)}–{formatTime(item.endAt)}</div>
              <div className="row-between small">
                <span>{formatPrice(item.price)}</span>
                {payment && <span className="muted">{payment}</span>}
              </div>
              {item.cancelReason && <div className="muted small">Lý do hủy: {item.cancelReason}</div>}
            </div>
          );
        })}

        {loading && <div className="center"><Spinner visible /></div>}
        {!loading && page < totalPages && (
          <Button variant="tertiary" fullWidth onClick={() => void load(view, page + 1)}>Tải thêm</Button>
        )}
      </div>
    </Page>
  );
}
