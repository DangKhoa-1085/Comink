/** Gọi API nhóm quản trị & kiểm duyệt — `/api/admin` (docs/05_api_contract.md mục 4). */
import { http } from '../lib/http'
import type {
  AdminAuditLog,
  AdminCommentItem,
  AdminDashboard,
  AdminPostItem,
  AdminReportItem,
  AdminUserSummary,
  BannedKeyword,
  KeywordAction,
  PagedResult,
  ReportContentAction,
  ReportResolutionDecision,
  ReportStatus,
  ReportTargetType,
} from './types'

export const adminApi = {
  async listUsers(params: { cursor?: string; limit?: number; search?: string }): Promise<PagedResult<AdminUserSummary>> {
    const { data } = await http.get<PagedResult<AdminUserSummary>>('/api/admin/users', { params })
    return data
  },

  /** Khóa tài khoản; `reason` tùy chọn (≤ 500 ký tự). Trả về dòng tài khoản sau khi khóa. */
  async lockUser(id: string, reason?: string): Promise<AdminUserSummary> {
    const { data } = await http.post<AdminUserSummary>(`/api/admin/users/${id}/lock`, {
      reason: reason?.trim() ? reason.trim() : null,
    })
    return data
  },

  /** Mở khóa tài khoản (idempotent). */
  async unlockUser(id: string): Promise<AdminUserSummary> {
    const { data } = await http.post<AdminUserSummary>(`/api/admin/users/${id}/unlock`)
    return data
  },

  // --- Dashboard & Thống kê ---
  async getDashboard(days = 14): Promise<AdminDashboard> {
    const { data } = await http.get<AdminDashboard>('/api/admin/dashboard', { params: { days } })
    return data
  },

  async rebuildStats(days = 30): Promise<{ updatedDays: number }> {
    const { data } = await http.post<{ updatedDays: number }>('/api/admin/stats/rebuild', null, {
      params: { days },
    })
    return data
  },

  // --- Quản lý bài viết ---
  async listPosts(params: {
    search?: string
    status?: 'Active' | 'Hidden' | ''
    cursor?: string
    limit?: number
  }): Promise<PagedResult<AdminPostItem>> {
    const { data } = await http.get<PagedResult<AdminPostItem>>('/api/admin/posts', {
      params: {
        search: params.search || undefined,
        status: params.status || undefined,
        cursor: params.cursor,
        limit: params.limit,
      },
    })
    return data
  },

  async hidePost(id: string, reason?: string): Promise<AdminPostItem> {
    const { data } = await http.post<AdminPostItem>(`/api/admin/posts/${id}/hide`, {
      reason: reason?.trim() ? reason.trim() : null,
    })
    return data
  },

  async restorePost(id: string, reason?: string): Promise<AdminPostItem> {
    const { data } = await http.post<AdminPostItem>(`/api/admin/posts/${id}/restore`, {
      reason: reason?.trim() ? reason.trim() : null,
    })
    return data
  },

  async deletePost(id: string, reason?: string): Promise<void> {
    await http.delete(`/api/admin/posts/${id}`, {
      params: { reason: reason?.trim() ? reason.trim() : undefined },
    })
  },

  // --- Quản lý bình luận ---
  async listComments(params: {
    search?: string
    status?: 'Active' | 'Hidden' | ''
    cursor?: string
    limit?: number
  }): Promise<PagedResult<AdminCommentItem>> {
    const { data } = await http.get<PagedResult<AdminCommentItem>>('/api/admin/comments', {
      params: {
        search: params.search || undefined,
        status: params.status || undefined,
        cursor: params.cursor,
        limit: params.limit,
      },
    })
    return data
  },

  async hideComment(id: string, reason?: string): Promise<AdminCommentItem> {
    const { data } = await http.post<AdminCommentItem>(`/api/admin/comments/${id}/hide`, {
      reason: reason?.trim() ? reason.trim() : null,
    })
    return data
  },

  async restoreComment(id: string, reason?: string): Promise<AdminCommentItem> {
    const { data } = await http.post<AdminCommentItem>(`/api/admin/comments/${id}/restore`, {
      reason: reason?.trim() ? reason.trim() : null,
    })
    return data
  },

  async deleteComment(id: string, reason?: string): Promise<void> {
    await http.delete(`/api/admin/comments/${id}`, {
      params: { reason: reason?.trim() ? reason.trim() : undefined },
    })
  },

  // --- Hàng đợi báo cáo vi phạm ---
  async listReports(params: {
    status?: ReportStatus | ''
    targetType?: ReportTargetType | ''
    cursor?: string
    limit?: number
  }): Promise<PagedResult<AdminReportItem>> {
    const { data } = await http.get<PagedResult<AdminReportItem>>('/api/admin/reports', {
      params: {
        status: params.status || undefined,
        targetType: params.targetType || undefined,
        cursor: params.cursor,
        limit: params.limit,
      },
    })
    return data
  },

  async handleReport(
    id: string,
    payload: {
      decision: ReportResolutionDecision
      contentAction: ReportContentAction
      note?: string
    },
  ): Promise<AdminReportItem> {
    const { data } = await http.post<AdminReportItem>(`/api/admin/reports/${id}/handle`, {
      decision: payload.decision,
      contentAction: payload.contentAction,
      note: payload.note?.trim() ? payload.note.trim() : null,
    })
    return data
  },

  // --- Nhật ký quản trị ---
  async listAuditLogs(params: {
    action?: string
    adminId?: string
    cursor?: string
    limit?: number
  }): Promise<PagedResult<AdminAuditLog>> {
    const { data } = await http.get<PagedResult<AdminAuditLog>>('/api/admin/audit-logs', {
      params: {
        action: params.action || undefined,
        adminId: params.adminId || undefined,
        cursor: params.cursor,
        limit: params.limit,
      },
    })
    return data
  },

  // --- Từ khóa kiểm duyệt ---
  async listKeywords(search?: string): Promise<BannedKeyword[]> {
    const { data } = await http.get<BannedKeyword[]>('/api/admin/keywords', {
      params: { search: search?.trim() ? search.trim() : undefined },
    })
    return data
  },

  async createKeyword(payload: { keyword: string; action: KeywordAction }): Promise<BannedKeyword> {
    const { data } = await http.post<BannedKeyword>('/api/admin/keywords', payload)
    return data
  },

  async deleteKeyword(id: string): Promise<void> {
    await http.delete(`/api/admin/keywords/${id}`)
  },
}
