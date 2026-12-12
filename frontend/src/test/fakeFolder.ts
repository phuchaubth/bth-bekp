/**
 * Thư mục giả cho test xuất PDF ra thư mục (File System Access API, quyết định 113, 114). Tên file, thư mục không phân biệt hoa
 * thường như trên Windows; nội dung file lưu dạng chuỗi. File trong thư mục con viết dạng `thư mục\tên file`.
 */
export class FakeFolder {
  readonly name: string
  readonly files = new Map<string, string>()
  readonly folders = new Map<string, FakeFolder>()
  /** Các file đã ghi (đường dẫn tính từ thư mục gốc), theo thứ tự. */
  readonly written: string[] = []
  /** Lỗi khi mở file để ghi (ví dụ bị thu hồi quyền, ổ đĩa đầy), ở mọi thư mục con. */
  writeError: DOMException | null = null
  private readonly root: FakeFolder
  private readonly prefix: string

  constructor(files: Record<string, string> = {}, name = 'PDF phiếu', root?: FakeFolder, prefix = '') {
    this.name = name
    this.root = root ?? this
    this.prefix = prefix
    for (const [path, content] of Object.entries(files)) {
      const parts = path.split('\\')
      const fileName = parts.pop() ?? path
      const folder = parts.reduce<FakeFolder>((current, part) => current.subfolder(part), this)
      folder.files.set(fileName, content)
    }
  }

  private findFile(name: string) {
    return [...this.files.keys()].find((existing) => existing.toLowerCase() === name.toLowerCase())
  }

  private findFolder(name: string) {
    return [...this.folders.keys()].find((existing) => existing.toLowerCase() === name.toLowerCase())
  }

  private subfolder(name: string): FakeFolder {
    const existing = this.findFolder(name)
    if (existing) {
      return this.folders.get(existing)!
    }
    const folder = new FakeFolder({}, name, this.root, `${this.prefix}${name}\\`)
    this.folders.set(name, folder)
    return folder
  }

  async getDirectoryHandle(name: string, options?: { create?: boolean }) {
    if (this.findFile(name)) {
      throw new DOMException(`${name} là file, không phải thư mục.`, 'TypeMismatchError')
    }
    if (!this.findFolder(name) && !options?.create) {
      throw new DOMException(`Không có ${name}.`, 'NotFoundError')
    }
    return this.subfolder(name).handle
  }

  async getFileHandle(name: string, options?: { create?: boolean }) {
    if (this.findFolder(name)) {
      throw new DOMException(`${name} là thư mục, không phải file.`, 'TypeMismatchError')
    }
    const existing = this.findFile(name)
    if (!existing && !options?.create) {
      throw new DOMException(`Không có ${name}.`, 'NotFoundError')
    }
    const fileName = existing ?? name
    return {
      getFile: async () => new Blob([this.files.get(fileName) ?? '']),
      createWritable: async () => {
        if (this.root.writeError) {
          throw this.root.writeError
        }
        let pending = ''
        return {
          write: async (data: Blob) => {
            pending = await data.text()
          },
          close: async () => {
            this.files.set(fileName, pending)
            this.root.written.push(`${this.prefix}${fileName}`)
          },
          abort: async () => undefined,
        }
      },
    }
  }

  /** Mọi file, kể cả trong thư mục con: đường dẫn tính từ thư mục này (`thư mục\tên file`) → nội dung. */
  tree(): Record<string, string> {
    const entries: Record<string, string> = Object.fromEntries(this.files)
    for (const [name, folder] of this.folders) {
      for (const [path, content] of Object.entries(folder.tree())) {
        entries[`${name}\\${path}`] = content
      }
    }
    return entries
  }

  get handle() {
    return this as unknown as FileSystemDirectoryHandle
  }
}
