/** Hủy `controller` khi `signal` bị hủy (hoặc đã hủy từ trước); trả về hàm thôi theo dõi. */
export function abortWith(controller: AbortController, signal: AbortSignal | undefined): () => void {
  if (!signal) {
    return () => {}
  }
  if (signal.aborted) {
    controller.abort()
    return () => {}
  }
  const stop = () => controller.abort()
  signal.addEventListener('abort', stop, { once: true })
  return () => signal.removeEventListener('abort', stop)
}
