import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Vite proxies all /api requests to the ASP.NET Core Web API backend.
// This keeps cookie authentication and CSRF tokens working seamlessly.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: process.env.VITE_API_TARGET || 'http://localhost:5202',
        changeOrigin: true,
        secure: false,
      },
    },
  },
})
