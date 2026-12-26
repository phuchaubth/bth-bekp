import { useQuery } from '@tanstack/react-query'
import { apiBlob, apiRequest } from './http'
import type { AnnouncementContent, AnnouncementKind, AnnouncementStatus } from '../features/announcements/announcementTypes'

export type * from '../features/announcements/announcementTypes'

export interface ActiveAnnouncement extends AnnouncementContent {
  id: string
  kind: AnnouncementKind
  publishedAtUtc: string
}

export interface Announcement extends AnnouncementContent {
  id: string
  kind: AnnouncementKind
  status: AnnouncementStatus
  startsAtUtc: string
  endsAtUtc: string
  releaseThrough: number | null
  createdBy: string
  createdAtUtc: string
  publishedBy: string | null
  publishedAtUtc: string | null
  readCount: number
}

export interface SaveAnnouncementInput extends AnnouncementContent {
  kind: AnnouncementKind
  startsAtUtc: string
  endsAtUtc: string
  releaseThrough: number | null
  showAgain: boolean
}

const base = '/api/v1/announcements'

export const announcementsApi = {
  active: (signal?: AbortSignal) => apiRequest<ActiveAnnouncement[]>(`${base}/active`, { signal }),
  read: (id: string) => apiRequest<void>(`${base}/${id}/read`, { method: 'POST' }),
  image: (id: string, signal?: AbortSignal) => apiBlob(`${base}/images/${id}`, signal),
  list: (signal?: AbortSignal) => apiRequest<Announcement[]>(base, { signal }),
  uploadImage: (image: string) => apiRequest<{ id: string }>(`${base}/images`, { method: 'POST', body: { image } }),
  create: (input: SaveAnnouncementInput) => apiRequest<Announcement>(base, { method: 'POST', body: input }),
  update: (id: string, input: SaveAnnouncementInput) => apiRequest<Announcement>(`${base}/${id}`, { method: 'PUT', body: input }),
  publish: (id: string) => apiRequest<Announcement>(`${base}/${id}/publish`, { method: 'POST' }),
  stop: (id: string) => apiRequest<Announcement>(`${base}/${id}/stop`, { method: 'POST' }),
  remove: (id: string) => apiRequest<void>(`${base}/${id}`, { method: 'DELETE' }),
}

export const announcementKeys = {
  all: ['announcements'] as const,
  active: (userId: string | undefined) => ['announcements', 'active', userId] as const,
  list: ['announcements', 'list'] as const,
  image: (id: string) => ['announcement-image', id] as const,
}

/** Bao lâu hỏi máy chủ một lần có thông báo mới không. */
export const ANNOUNCEMENT_POLL_MS = 2 * 60_000

export function useActiveAnnouncements(userId: string | undefined, enabled: boolean) {
  return useQuery({
    queryKey: announcementKeys.active(userId),
    queryFn: ({ signal }) => announcementsApi.active(signal),
    enabled,
    refetchInterval: ANNOUNCEMENT_POLL_MS,
  })
}

export function useAnnouncements() {
  return useQuery({ queryKey: announcementKeys.list, queryFn: ({ signal }) => announcementsApi.list(signal) })
}

/** Hình không đổi theo mã nên giữ trong bộ nhớ, không tải lại. */
export function useAnnouncementImage(id: string) {
  return useQuery({ queryKey: announcementKeys.image(id), queryFn: ({ signal }) => announcementsApi.image(id, signal), staleTime: Infinity })
}
