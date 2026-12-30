// Chạy thử Mini App trên máy, giả lập cách Zalo nạp app:
// - app nằm dưới một thư mục con (/zapps/sun-sport/), không ở gốc tên miền;
// - không dùng index.html của dự án, chỉ có trang khung với <div id="app"> rồi nạp
//   các file trong app-config.json theo thứ tự.
// Mở http://localhost:3000/?ctx=thu123456 để giả lập mở từ khung chat.
import { createServer } from "node:http";
import { existsSync, readFileSync, statSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const out = path.join(root, "www");
const prefix = "/zapps/sun-sport/";
const port = Number(process.env.PORT || 3000);

if (!existsSync(path.join(root, "app-config.json")) || !existsSync(out)) {
  console.error("Chưa có bản build. Chạy `npm run build` trước.");
  process.exit(1);
}
const config = JSON.parse(readFileSync(path.join(root, "app-config.json"), "utf8"));
const types = { ".js": "text/javascript", ".css": "text/css", ".png": "image/png", ".jpg": "image/jpeg", ".svg": "image/svg+xml", ".ttf": "font/ttf", ".woff": "font/woff", ".woff2": "font/woff2", ".json": "application/json" };

function shell() {
  const css = config.listCSS.map(f => `<link rel="stylesheet" href="${prefix}${f}">`).join("\n");
  const js = config.listSyncJS.map(f => `<script src="${prefix}${f}"></script>`).join("\n");
  return `<!doctype html><html lang="vi"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=1, user-scalable=no, viewport-fit=cover">
<title>${config.app.title} (chạy thử)</title>${css}</head>
<body><div id="app"></div>
${js}
</body></html>`;
}

createServer((req, res) => {
  const url = new URL(req.url ?? "/", `http://localhost:${port}`);
  if (url.pathname === "/" || url.pathname === prefix.slice(0, -1)) {
    res.writeHead(302, { Location: prefix + url.search });
    return res.end();
  }
  if (url.pathname === prefix) {
    res.writeHead(200, { "Content-Type": "text/html; charset=utf-8" });
    return res.end(shell());
  }
  if (url.pathname.startsWith(prefix)) {
    const file = path.normalize(path.join(out, decodeURIComponent(url.pathname.slice(prefix.length))));
    if (file.startsWith(out) && existsSync(file) && statSync(file).isFile()) {
      res.writeHead(200, { "Content-Type": types[path.extname(file)] ?? "application/octet-stream" });
      return res.end(readFileSync(file));
    }
  }
  res.writeHead(404);
  res.end("Không tìm thấy");
}).listen(port, () => {
  console.log(`Mini App chạy thử: http://localhost:${port}/`);
  console.log(`Giả lập mở từ khung chat: http://localhost:${port}/?ctx=thu123456`);
});
