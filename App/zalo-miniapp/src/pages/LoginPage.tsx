import { FormEvent, useState } from "react";
import { Button, Input } from "zmp-ui";
import { useAuthStore } from "../store/useAuthStore";
import { useLaunchStore } from "../store/useLaunchStore";

export default function LoginPage() {
  const signIn = useAuthStore(state => state.signIn);
  const fromChat = useLaunchStore(state => state.ctx !== null);
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (!email.trim() || !password) {
      setError("Vui lòng nhập email và mật khẩu.");
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      await signIn(email, password);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Đăng nhập không thành công.");
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <div className="login">
      <div className="brand">
        <div className="brand-mark">S</div>
        <div>
          <div className="brand-name">Sun Sport</div>
          <div className="brand-sub">Đặt sân thể thao</div>
        </div>
      </div>
      {fromChat && (
        <div className="notice">Đăng nhập một lần để xem những sân phù hợp với điều bạn vừa hỏi trong khung chat.</div>
      )}
      <form onSubmit={submit} className="form">
        <Input label="Email" type="text" inputMode="email" autoComplete="email" value={email} placeholder="ban@vidu.vn"
          onChange={event => setEmail(event.target.value)} />
        <Input.Password label="Mật khẩu" value={password} placeholder="Mật khẩu"
          onChange={event => setPassword(event.target.value)} />
        {error && <div className="error">{error}</div>}
        <Button htmlType="submit" fullWidth loading={submitting}>Đăng nhập</Button>
      </form>
      <p className="muted small">Chưa có tài khoản? Đăng ký trong ứng dụng Sun Sport, rồi quay lại đây đăng nhập.</p>
    </div>
  );
}
