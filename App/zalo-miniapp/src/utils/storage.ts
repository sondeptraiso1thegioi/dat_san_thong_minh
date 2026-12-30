import { SavedSession } from "../types/auth";

// App Expo dùng SecureStore/sessionStorage; Mini App dùng localStorage để giữ phiên giữa các lần mở.
// Một số môi trường chặn localStorage (chế độ riêng tư), khi đó coi như chưa lưu phiên.
const key = "sun-sport.miniapp.session.v1";

function safeGet(): string | null {
  try {
    return window.localStorage.getItem(key);
  } catch {
    return null;
  }
}

export const storage = {
  async read(): Promise<SavedSession | null> {
    const raw = safeGet();
    if (!raw) return null;
    try {
      const value: unknown = JSON.parse(raw);
      if (typeof value === "object" && value !== null
        && "accessToken" in value && typeof value.accessToken === "string"
        && "expiresAt" in value && typeof value.expiresAt === "string"
        && Number.isFinite(Date.parse(value.expiresAt))) {
        return { accessToken: value.accessToken, expiresAt: value.expiresAt };
      }
    } catch { /* Dữ liệu hỏng thì xóa bên dưới. */ }
    await storage.clear();
    return null;
  },

  async write(value: SavedSession): Promise<void> {
    try {
      window.localStorage.setItem(key, JSON.stringify({ accessToken: value.accessToken, expiresAt: value.expiresAt }));
    } catch { /* Không lưu được thì phiên chỉ sống tới khi đóng Mini App. */ }
  },

  async clear(): Promise<void> {
    try {
      window.localStorage.removeItem(key);
    } catch { /* bỏ qua */ }
  },
};
