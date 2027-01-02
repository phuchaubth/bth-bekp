/// <reference types="vitest/config" />
import react from '@vitejs/plugin-react'
import { fileURLToPath } from 'node:url'
import { defineConfig } from 'vite'
import { textReader } from './plugins/textReader.ts'
import { userGuide } from './plugins/userGuide.ts'

const apiTarget = process.env.VITE_DEV_API_PROXY ?? 'http://localhost:5080'

export default defineConfig({
  // Quyết định 79: hướng dẫn sử dụng (docs/huong-dan-su-dung.md và ảnh) đi kèm giao diện, mở ở trang Hỗ trợ.
  plugins: [
    react(),
    userGuide(fileURLToPath(new URL('../docs', import.meta.url))),
    textReader(fileURLToPath(new URL('./node_modules', import.meta.url))),
  ],
  server: {
    port: 5173,
    proxy: {
      '/api': apiTarget,
      '/health': apiTarget,
    },
  },
  build: {
    rolldownOptions: {
      output: {
        // React (ổn định, ít thay đổi) tách riêng để trình duyệt cache lâu dài. Các thư viện khác (Ant Design,
        // camera QR…) để bundler tự chia theo trang: thành phần chỉ dùng ở trang tải sau sẽ không bị tải ngay từ đầu.
        codeSplitting: {
          groups: [{ name: 'react', test: /node_modules[\\/](react|react-dom|react-router|scheduler)[\\/]/, priority: 30 }],
        },
      },
    },
  },
  test: {
    environment: 'jsdom',
    globals: false,
    setupFiles: ['./src/test/setup.ts'],
    css: false,
    // Test gõ nhiều ô antd chạm mốc 5 giây mặc định khi máy CI chậm.
    testTimeout: 15_000,
  },
})
