import { useEffect } from "react";
import { Routes, Route, useLocation } from "react-router-dom";
import { BottomNavigation, Button, Icon, Spinner, useNavigate } from "zmp-ui";
import { useAuthStore } from "../store/useAuthStore";
import LoginPage from "../pages/LoginPage";
import HomePage from "../pages/HomePage";
import BookingsPage from "../pages/BookingsPage";
import AccountPage from "../pages/AccountPage";

const tabs = [
  { path: "/", label: "Trang chủ", icon: "zi-home" },
  { path: "/lich-dat", label: "Lịch đặt", icon: "zi-calendar" },
  { path: "/tai-khoan", label: "Tài khoản", icon: "zi-user" },
] as const;

export default function Layout() {
  const status = useAuthStore(state => state.status);
  const session = useAuthStore(state => state.session);
  const initializationError = useAuthStore(state => state.initializationError);
  const initialize = useAuthStore(state => state.initialize);
  const signOut = useAuthStore(state => state.signOut);
  const navigate = useNavigate();
  const location = useLocation();

  useEffect(() => { void initialize(); }, [initialize]);

  if (status === "loading") {
    return <div className="center-screen"><Spinner visible /></div>;
  }

  if (status === "unavailable") {
    return (
      <div className="center-screen">
        <p className="muted">{initializationError ?? "Chưa kết nối được máy chủ."}</p>
        <Button onClick={() => void initialize()}>Thử lại</Button>
      </div>
    );
  }

  if (status !== "signedIn" || !session) return <LoginPage />;

  // Mini App chỉ dành cho người chơi; chủ sân và admin dùng app Sun Sport.
  if (session.user.role !== "player") {
    return (
      <div className="center-screen">
        <p>Mini App chỉ dành cho tài khoản <b>người chơi</b>.</p>
        <p className="muted">Chủ sân và quản trị viên vui lòng dùng ứng dụng Sun Sport.</p>
        <Button variant="secondary" onClick={() => void signOut()}>Đăng xuất</Button>
      </div>
    );
  }

  return (
    <div className="shell">
      <div className="shell-content">
        <Routes>
          <Route path="/" element={<HomePage />} />
          <Route path="/lich-dat" element={<BookingsPage />} />
          <Route path="/tai-khoan" element={<AccountPage />} />
          <Route path="*" element={<HomePage />} />
        </Routes>
      </div>
      <BottomNavigation fixed activeKey={location.pathname} onChange={key => navigate(key)}>
        {tabs.map(tab => (
          <BottomNavigation.Item key={tab.path} label={tab.label} icon={<Icon icon={tab.icon} />} />
        ))}
      </BottomNavigation>
    </div>
  );
}
