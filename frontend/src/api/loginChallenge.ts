import { ApiError } from './http'

/** Mã lỗi khi đăng nhập sai nhiều lần: máy chủ yêu cầu giải bài tính trước (quyết định 175). */
export const LOGIN_CHALLENGE_CODE = 'auth.challenge_required'

export interface LoginChallenge {
  salt: string
  hash: string
  signature: string
  maxNumber: number
}

export interface LoginProof {
  salt: string
  hash: string
  signature: string
  number: number
}

/** Số phép băm mỗi đợt; giữa các đợt trình duyệt vẫn vẽ được màn hình. */
const BATCH = 500

export function challengeOf(error: unknown): LoginChallenge | null {
  return error instanceof ApiError && error.code === LOGIN_CHALLENGE_CODE
    ? ((error.problem?.challenge as LoginChallenge | undefined) ?? null)
    : null
}

/** Tìm số n sao cho SHA-256(salt + n) bằng hash. Không tìm được (bài sai, trình duyệt không hỗ trợ) thì trả null. */
export async function solveLoginChallenge({ salt, hash, signature, maxNumber }: LoginChallenge): Promise<LoginProof | null> {
  if (!globalThis.crypto?.subtle) return null
  const encoder = new TextEncoder()
  for (let start = 0; start <= maxNumber; start += BATCH) {
    const numbers = Array.from({ length: Math.min(BATCH, maxNumber - start + 1) }, (_, i) => start + i)
    const digests = await Promise.all(numbers.map((n) => crypto.subtle.digest('SHA-256', encoder.encode(`${salt}${n}`))))
    const found = digests.findIndex((digest) => hex(digest) === hash)
    if (found >= 0) return { salt, hash, signature, number: start + found }
  }
  return null
}

function hex(buffer: ArrayBuffer): string {
  return Array.from(new Uint8Array(buffer), (byte) => byte.toString(16).padStart(2, '0')).join('')
}
