import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import zaloMiniApp from "zmp-vite-plugin";

// Cấu trúc theo template chính thức của Zalo (zaui-coffee): mã nguồn trong src/, index.html ở gốc src.
export default defineConfig({
  root: "./src",
  base: "",
  envDir: "..",
  plugins: [react(), zaloMiniApp()],
  server: { port: 3000, strictPort: true },
});
