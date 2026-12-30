import { useEffect, useState } from "react";
import { Button, Header, Page, useNavigate } from "zmp-ui";
import { useAuthStore } from "../store/useAuthStore";
import { useLaunchStore } from "../store/useLaunchStore";
import { playerService } from "../services/playerService";
import { UpcomingBooking } from "../types/player";
import { sportLabels } from "../constants/sports";
import { formatDay, formatPrice, formatTime, givenName, greeting } from "../utils/format";

export default function HomePage() {
  const user = useAuthStore(state => state.session?.user);
  const ctx = useLaunchStore(state => state.ctx);
  const navigate = useNavigate();
  const [upcoming, setUpcoming] = useState<UpcomingBooking | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let active = true;
    playerService.getHome()
      .then(home => { if (active) setUpcoming(home.upcoming); })
      .catch(err => { if (active) setError(err instanceof Error ? err.message : "Không tải được dữ liệu."); });
    return () => { active = false; };
  }, []);

  return (
    <Page className="page">
      <Header title="Sun Sport" showBackIcon={false} />
      <div className="content">
        <h2 className="greeting">{greeting()}, {user ? givenName(user.name) : ""}</h2>

        {ctx && (
          <div className="card highlight">
            <div className="card-title">Bạn mở Mini App từ khung chat</div>
            <div className="muted small">Mã ngữ cảnh: {ctx}</div>
            <div className="small">Phần hiện đúng nội dung theo đoạn chat sẽ có ở bước tiếp theo.</div>
          </div>
        )}

        <div className="section-title">Trận sắp tới</div>
        {error && <div className="error">{error}</div>}
        {!error && !upcoming && <div className="card muted">Bạn chưa có lịch chơi sắp tới.</div>}
        {upcoming && (
          <div className="card">
            <div className="card-title">{upcoming.venueName}</div>
            <div className="small">{upcoming.courtName} · {sportLabels[upcoming.sport]}</div>
            <div className="small">{formatDay(upcoming.startAt)} · {formatTime(upcoming.startAt)}–{formatTime(upcoming.endAt)}</div>
            <div className="small">{formatPrice(upcoming.price)}</div>
          </div>
        )}

        <Button variant="secondary" fullWidth onClick={() => navigate("/lich-dat")}>Xem lịch đặt</Button>
      </div>
    </Page>
  );
}
