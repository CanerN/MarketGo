import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// /api isteklerini ASP.NET Core API'ye yönlendirir (aynı origin → CORS ve cookie sorunu yok)
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': { target: 'http://localhost:5273', changeOrigin: false },
      '/uploads': { target: 'http://localhost:5273', changeOrigin: false } // ürün görselleri
    }
  }
});
