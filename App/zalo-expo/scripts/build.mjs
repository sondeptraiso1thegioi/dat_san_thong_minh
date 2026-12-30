// Đóng gói bản web của app Expo (App/frontend) thành Zalo Mini App trong thư mục www/.
//
// Zalo không dùng index.html của dự án: Zalo tự cấp trang khung rồi nạp các file khai báo trong
// app-config.json (listCSS, listSyncJS). Công cụ zmp gọi kiểu dự án này là "custom project"
// (zmp deploy --existing). Vì vậy script này:
//   1. Chạy `expo export --platform web` với EXPO_PUBLIC_MINIAPP=1 và địa chỉ API trong .env.
//   2. Thêm sun-boot.js chạy trước bundle: tạo thẻ #root mà Expo cần, thêm CSS nền,
//      và ghi lại thư mục gốc của Mini App (window.__SUN_BASE__).
//   3. Sửa đường dẫn tuyệt đối "/assets/..." trong bundle thành đường dẫn theo thư mục gốc đó,
//      vì trên Zalo Mini App không nằm ở gốc tên miền.
//   4. Ghi app-config.json với danh sách CSS/JS cần nạp.
import { spawnSync } from "node:child_process";
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const frontend = path.resolve(root, "..", "frontend");
const out = path.join(root, "www");
const FILE_LIMIT_MB = 3; // Giới hạn mỗi file của zmp deploy (zmp-cli-core, SIZE_LIMIT_MB.FILE).

function readEnv(file) {
  const values = {};
  if (!existsSync(file)) return values;
  for (const line of readFileSync(file, "utf8").split(/\r?\n/)) {
    const match = line.match(/^\s*([A-Z0-9_]+)\s*=\s*(.*?)\s*$/);
    if (match && !line.trimStart().startsWith("#")) values[match[1]] = match[2].replace(/^["']|["']$/g, "");
  }
  return values;
}

function listFiles(dir, base = dir) {
  return readdirSync(dir, { withFileTypes: true }).flatMap(entry => {
    const full = path.join(dir, entry.name);
    return entry.isDirectory() ? listFiles(full, base) : [path.relative(base, full).split(path.sep).join("/")];
  });
}

if (!existsSync(path.join(frontend, "package.json"))) {
  console.error(`Không thấy app Expo ở ${frontend}.`);
  process.exit(1);
}
if (!existsSync(path.join(frontend, "node_modules"))) {
  console.error("App Expo chưa cài thư viện. Chạy `npm install` trong App/frontend trước.");
  process.exit(1);
}

const env = readEnv(path.join(root, ".env"));
const apiUrl = (env.MINIAPP_API_URL ?? "").trim();
const gatewayUrl = (env.MINIAPP_PAYMENT_GATEWAY_URL ?? "").trim();

rmSync(out, { recursive: true, force: true });
console.log("1/4 Build bản web của app Expo (mất khoảng 1 phút)...");
// Đường dẫn tương đối (không có dấu cách) vì trên Windows lệnh chạy qua shell, thư mục dự án có dấu cách.
const result = spawnSync("npx", ["expo", "export", "--platform", "web", "--output-dir", path.relative(frontend, out)], {
  cwd: frontend,
  stdio: "inherit",
  shell: process.platform === "win32",
  env: {
    ...process.env,
    CI: "1",
    EXPO_PUBLIC_MINIAPP: "1",
    EXPO_PUBLIC_API_URL: apiUrl,
    EXPO_PUBLIC_PAYMENT_GATEWAY_URL: gatewayUrl,
  },
});
if (result.status !== 0) {
  console.error("Build app Expo thất bại, xem lỗi ở trên.");
  process.exit(result.status ?? 1);
}

console.log("2/4 Sửa đường dẫn tài nguyên trong bundle...");
const files = listFiles(out);
const jsFiles = files.filter(f => f.startsWith("_expo/static/js/") && f.endsWith(".js"));
const cssFiles = files.filter(f => f.startsWith("_expo/static/css/") && f.endsWith(".css"));
if (jsFiles.length !== 1) {
  console.error(`Cần đúng 1 file JS trong _expo/static/js, tìm thấy ${jsFiles.length}. Kiểm tra web.output = "single" trong app.json.`);
  process.exit(1);
}
const bundlePath = path.join(out, jsFiles[0]);
const bundle = readFileSync(bundlePath, "utf8");
const assetRefs = bundle.split('"/assets/').length - 1;
writeFileSync(bundlePath, bundle.split('"/assets/').join('(window.__SUN_BASE__||"/")+"assets/'));
console.log(`   Đã sửa ${assetRefs} đường dẫn /assets/.`);

console.log("3/4 Thêm sun-boot.js...");
writeFileSync(path.join(out, "sun-boot.js"), `(function () {
  // Thư mục gốc của Mini App = thư mục chứa file này.
  var script = document.currentScript;
  if (!script) {
    var all = document.getElementsByTagName("script");
    for (var i = 0; i < all.length; i++) if (/sun-boot\\.js(\\?|$)/.test(all[i].src)) script = all[i];
  }
  var src = script && script.src ? script.src : "";
  window.__SUN_BASE__ = src ? src.slice(0, src.lastIndexOf("/") + 1) : "/";

  // Expo gắn app vào #root; trang khung của Zalo chỉ có #app (hoặc không có gì).
  if (!document.getElementById("root")) {
    var host = document.getElementById("app") || document.body || document.documentElement;
    var rootEl = document.createElement("div");
    rootEl.id = "root";
    host.appendChild(rootEl);
  }
  var style = document.createElement("style");
  style.id = "expo-reset";
  style.textContent = "html,body{height:100%;margin:0}body{overflow:hidden}#app{height:100%;display:flex}#root{display:flex;height:100%;flex:1}";
  (document.head || document.documentElement).appendChild(style);
})();
`);
rmSync(path.join(out, "index.html"), { force: true });
rmSync(path.join(out, "metadata.json"), { force: true });

console.log("4/4 Ghi app-config.json...");
const base = JSON.parse(readFileSync(path.join(root, "app-config.base.json"), "utf8"));
const appConfig = { ...base, listCSS: cssFiles, listSyncJS: ["sun-boot.js", jsFiles[0]], listAsyncJS: [] };
writeFileSync(path.join(root, "app-config.json"), JSON.stringify(appConfig, null, 2));

const tooLarge = listFiles(out).filter(f => statSync(path.join(out, f)).size > FILE_LIMIT_MB * 1024 * 1024);
console.log(`\nXong: ${path.relative(process.cwd(), out) || out}`);
console.log(`   JS: ${jsFiles[0]} (${(statSync(bundlePath).size / 1024 / 1024).toFixed(2)} MB)`);
if (tooLarge.length) console.warn(`⚠️ File lớn hơn ${FILE_LIMIT_MB} MB, Zalo sẽ từ chối: ${tooLarge.join(", ")}`);
console.log(`   API: ${apiUrl || "(trống: gọi http://<máy đang mở>:5100/api — chỉ dùng cho npm run preview)"}`);
if (!apiUrl) console.log("   Muốn chạy trong Zalo: điền MINIAPP_API_URL (HTTPS) trong .env rồi build lại.");
console.log("Chạy thử trên máy: npm run preview");
