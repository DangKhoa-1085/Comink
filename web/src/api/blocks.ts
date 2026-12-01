/** Gọi API chặn và bỏ chặn người dùng — `/api/blocks` (NC Bảo mật). */
import { http } from '../lib/http'
import type { BlockedUser, PagedResult } from './types'

export const blocksApi = {
  async block(userId: string): Promise<void> {
    await http.post(`/api/blocks/${userId}`)
  },

  async unblock(userId: string): Promise<void> {
    await http.delete(`/api/blocks/${userId}`)
  },

  async list(cursor?: string | null, limit = 20): Promise<PagedResult<BlockedUser>> {
    const params: Record<string, string | number> = { limit }
    if (cursor) params.cursor = cursor
    const { data } = await http.get<PagedResult<BlockedUser>>('/api/blocks', { params })
    return data
  },
}
