import { Button, Header, Page } from "zmp-ui";
import { useAuthStore } from "../store/useAuthStore";
import { apiBaseUrl } from "../api/config";

export default function AccountPage() {
  const user = useAuthStore(state => state.session?.user);
  const signOut = useAuthStore(state => state.signOut);

  return (
    <Page className="page">
      <Header title="Tài khoản" showBackIcon={false} />
      <div className="content">
        <div className="card">
          <div className="card-title">{user?.name}</div>
          <div className="small">{user?.email}</div>
          <div className="muted small">Người chơi</div>
        </div>
        <p className="muted small">Sửa hồ sơ, đổi mật khẩu và ghim địa chỉ trong ứng dụng Sun Sport.</p>
        <Button variant="secondary" type="danger" fullWidth onClick={() => void signOut()}>Đăng xuất</Button>
        <p className="muted tiny">Máy chủ: {apiBaseUrl}</p>
      </div>
    </Page>
  );
}
