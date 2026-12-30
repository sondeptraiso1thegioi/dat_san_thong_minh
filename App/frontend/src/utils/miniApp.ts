/**
 * Bản web đóng gói thành Zalo Mini App (App/zalo-expo) được build với EXPO_PUBLIC_MINIAPP=1.
 * Ở bản này chỉ người chơi được dùng; chủ sân/admin dùng app hoặc web Sun Sport.
 */
export const isMiniApp = process.env.EXPO_PUBLIC_MINIAPP === '1';

/**
 * Mã ngữ cảnh khi app được mở từ khung chat: link dạng ...?ctx=<mã>.
 * Chỉ đọc trên web (bản web và Mini App); app điện thoại trả về null.
 */
function readLaunchContext(): string | null {
  if (typeof window === 'undefined' || !window.location) return null;
  try {
    const value = new URLSearchParams(window.location.search).get('ctx')?.trim();
    return value && /^[A-Za-z0-9_-]{6,64}$/.test(value) ? value : null;
  } catch {
    return null;
  }
}

export const launchContext = readLaunchContext();
