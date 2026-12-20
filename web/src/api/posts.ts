/** Gọi API bài viết, bảng tin, cảm xúc và chia sẻ — `/api/posts`, `/api/feed` (docs/05_api_contract.md mục 7.4–7.5). */
import { http } from '../lib/http'
import type {
  CreatePostPayload,
  PagedResult,
  Post,
  PostReactionsResponse,
  PostReactionType,
  UpdatePostPayload,
} from './types'

export const postsApi = {
  async feed(cursor?: string | null): Promise<PagedResult<Post>> {
    const { data } = await http.get<PagedResult<Post>>('/api/feed', {
      params: cursor ? { cursor } : undefined,
    })
    return data
  },

  async userPosts(userId: string, cursor?: string | null): Promise<PagedResult<Post>> {
    const { data } = await http.get<PagedResult<Post>>(`/api/users/${userId}/posts`, {
      params: cursor ? { cursor } : undefined,
    })
    return data
  },

  async get(postId: string): Promise<Post> {
    const { data } = await http.get<Post>(`/api/posts/${postId}`)
    return data
  },

  async create(payload: CreatePostPayload): Promise<Post> {
    const { data } = await http.post<Post>('/api/posts', payload)
    return data
  },

  async update(postId: string, payload: UpdatePostPayload): Promise<Post> {
    const { data } = await http.patch<Post>(`/api/posts/${postId}`, payload)
    return data
  },

  async remove(postId: string): Promise<void> {
    await http.delete(`/api/posts/${postId}`)
  },

  async like(postId: string, reactionType?: PostReactionType): Promise<void> {
    await http.post(`/api/posts/${postId}/likes`, reactionType ? { reactionType } : undefined)
  },

  async unlike(postId: string): Promise<void> {
    await http.delete(`/api/posts/${postId}/likes`)
  },

  async reactions(
    postId: string,
    params?: { type?: PostReactionType | null; cursor?: string | null; limit?: number },
  ): Promise<PostReactionsResponse> {
    const query: Record<string, string | number> = {}
    if (params?.type) {
      query.type = params.type
    }
    if (params?.cursor) {
      query.cursor = params.cursor
    }
    if (params?.limit) {
      query.limit = params.limit
    }
    const { data } = await http.get<PostReactionsResponse>(`/api/posts/${postId}/reactions`, {
      params: Object.keys(query).length > 0 ? query : undefined,
    })
    return data
  },
}
