import { create } from "zustand";
import { getRouteParams } from "zmp-sdk";

/**
 * Tham số Mini App nhận được lúc mở. Link từ khung chat có dạng
 * https://zalo.me/s/<APP_ID>/?ctx=<token> (trong Zalo) hoặc http://localhost:3000/?ctx=<token> (trên máy tính).
 * Giữ lại trong store vì khách có thể phải đăng nhập trước, URL lúc đó đã đổi.
 */
function readLaunchParams(): Record<string, string> {
  const fromUrl = Object.fromEntries(new URLSearchParams(window.location.search).entries());
  try {
    // Trong Zalo, getRouteParams đọc đúng tham số của link mở Mini App.
    return { ...fromUrl, ...getRouteParams() };
  } catch {
    // Ngoài Zalo (trình duyệt trên máy tính) API này có thể không chạy; dùng tham số trên URL.
    return fromUrl;
  }
}

interface LaunchState {
  ctx: string | null;
  /** Đã xử lý ctx (mở đúng màn) thì xóa để lần sau vào trang chủ không mở lại. */
  consume: () => void;
}

const params = readLaunchParams();
const initialCtx = params.ctx?.trim() || null;

export const useLaunchStore = create<LaunchState>((set) => ({
  ctx: initialCtx && /^[A-Za-z0-9_-]{6,64}$/.test(initialCtx) ? initialCtx : null,
  consume: () => set({ ctx: null }),
}));
