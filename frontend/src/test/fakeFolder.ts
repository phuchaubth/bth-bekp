/**
 * Thư mục giả cho test xuất PDF ra thư mục (File System Access API, quyết định 113). Tên file không phân biệt hoa thường như trên
 * Windows; nội dung file lưu dạng chuỗi.
 */
export class FakeFolder {
  readonly name: string
  readonly files = new Map<string, string>()
  /** Các file đã ghi, theo thứ tự. */
  readonly written: string[] = []
  /** Lỗi khi mở file để ghi (ví dụ bị thu hồi quyền, ổ đĩa đầy). */
  writeError: DOMException | null = null

  constructor(files: Record<string, string> = {}, name = 'PDF phiếu') {
    this.name = name
    for (const [fileName, content] of Object.entries(files)) {
      this.files.set(fileName, content)
    }
  }

  private find(name: string) {
    return [...this.files.keys()].find((existing) => existing.toLowerCase() === name.toLowerCase())
  }

  async getFileHandle(name: string, options?: { create?: boolean }) {
    const existing = this.find(name)
    if (!existing && !options?.create) {
      throw new DOMException(`Không có ${name}.`, 'NotFoundError')
    }
    const fileName = existing ?? name
    return {
      getFile: async () => new Blob([this.files.get(fileName) ?? '']),
      createWritable: async () => {
        if (this.writeError) {
          throw this.writeError
        }
        let pending = ''
        return {
          write: async (data: Blob) => {
            pending = await data.text()
          },
          close: async () => {
            this.files.set(fileName, pending)
            this.written.push(fileName)
          },
          abort: async () => undefined,
        }
      },
    }
  }

  get handle() {
    return this as unknown as FileSystemDirectoryHandle
  }
}
