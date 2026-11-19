import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

// Dev: Vite on :5173 proxies /api to ASP.NET on :5080.
// Build: output goes straight into the backend's wwwroot, so `dotnet run` serves the app.
export default defineConfig({
  plugins: [react()],
  server: { proxy: { "/api": "http://localhost:5080" } },
  build: { outDir: "../backend/wwwroot", emptyOutDir: true },
});
