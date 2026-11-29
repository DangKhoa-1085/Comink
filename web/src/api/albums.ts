/** Gọi API Album ảnh/video — `/api/albums` & `/api/users/{userId}/albums` (docs/05_api_contract.md mục 7.6b). */
import { http } from '../lib/http'
import type { AlbumDetail, AlbumSummary, Visibility } from './types'

export const albumsApi = {
  async listByUser(userId: string): Promise<AlbumSummary[]> {
    const { data } = await http.get<AlbumSummary[]>(`/api/users/${userId}/albums`)
    return data
  },

  async getById(albumId: string): Promise<AlbumDetail> {
    const { data } = await http.get<AlbumDetail>(`/api/albums/${albumId}`)
    return data
  },

  async create(payload: {
    title: string
    description?: string | null
    visibility?: Visibility
  }): Promise<AlbumSummary> {
    const { data } = await http.post<AlbumSummary>('/api/albums', payload)
    return data
  },

  async update(
    albumId: string,
    payload: {
      title?: string
      description?: string | null
      visibility?: Visibility
      coverMediaId?: string | null
    },
  ): Promise<AlbumSummary> {
    const { data } = await http.patch<AlbumSummary>(`/api/albums/${albumId}`, payload)
    return data
  },

  async remove(albumId: string): Promise<void> {
    await http.delete(`/api/albums/${albumId}`)
  },

  async addItems(albumId: string, mediaIds: string[]): Promise<AlbumDetail> {
    const { data } = await http.post<AlbumDetail>(`/api/albums/${albumId}/items`, { mediaIds })
    return data
  },

  async removeItem(albumId: string, mediaId: string): Promise<void> {
    await http.delete(`/api/albums/${albumId}/items/${mediaId}`)
  },
}
