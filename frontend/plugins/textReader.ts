import fs from 'node:fs'
import path from 'node:path'
import type { Plugin } from 'vite'

/** Thư mục chứa bộ đọc chữ trong hình; deploy/iis/web.nhan-chu.config và nginx.conf đặt riêng Content-Security-Policy cho nó. */
export const TEXT_READER_DIR = 'nhan-chu'

/** Tên phục vụ → file trong node_modules. Chỉ một bản lõi (SIMD, chỉ LSTM) và dữ liệu tiếng Việt bản gọn. */
const FILES: Record<string, string> = {
  'worker.min.js': 'tesseract.js/dist/worker.min.js',
  'core.wasm.js': 'tesseract.js-core/tesseract-core-simd-lstm.wasm.js',
  'vie.traineddata.gz': '@tesseract.js-data/vie/4.0.0_best_int/vie.traineddata.gz',
}

/**
 * Bộ đọc chữ trong hình (quyết định 153) phục vụ từ chính máy chủ của bệnh viện, không tải từ Internet: mặc định thư viện lấy các file
 * này từ dịch vụ ngoài.
 */
export function textReader(modulesDir: string): Plugin {
  return {
    name: 'text-reader',
    configureServer(server) {
      server.middlewares.use(`/${TEXT_READER_DIR}/`, (req, res, next) => {
        const file = Object.entries(FILES).find(([name]) => (req.url ?? '').split('?')[0] === `/${name}`)
        if (!file) {
          next()
          return
        }
        res.setHeader('Content-Type', file[0].endsWith('.js') ? 'text/javascript' : 'application/gzip')
        fs.createReadStream(path.join(modulesDir, file[1])).pipe(res)
      })
    },
    generateBundle() {
      for (const [name, file] of Object.entries(FILES)) {
        this.emitFile({ type: 'asset', fileName: `${TEXT_READER_DIR}/${name}`, source: fs.readFileSync(path.join(modulesDir, file)) })
      }
    },
  }
}
