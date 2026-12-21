import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import { VitePWA } from "vite-plugin-pwa";

export default defineConfig({
  plugins: [
    react(),
    VitePWA({
      registerType: "autoUpdate",
      includeAssets: [],
      manifest: {
        name: "AHT POS",
        short_name: "AHT POS",
        description: "نظام نقاط بيع وإدارة أعمال",
        lang: "ar",
        dir: "rtl",
        display: "standalone",
        start_url: "/",
        theme_color: "#101827",
        background_color: "#f3f5f8",
        icons: []
      },
      workbox: {
        navigateFallback: "/index.html"
      }
    })
  ],
  server: {
    port: 5173,
    proxy: {
      "/api": { target: process.env.AHT_POS_API_URL ?? "http://localhost:5000", changeOrigin: true }
    }
  }
});
