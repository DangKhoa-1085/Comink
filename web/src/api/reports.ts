/** Gọi API gửi báo cáo vi phạm cho người dùng cộng đồng — `/api/reports`. */
import { http } from '../lib/http'
import type { AdminReportItem, ReportReason, ReportTargetType } from './types'

export const reportsApi = {
  async create(payload: {
    targetType: ReportTargetType
    targetId: string
    reason: ReportReason
    description?: string
  }): Promise<AdminReportItem> {
    const { data } = await http.post<AdminReportItem>('/api/reports', {
      targetType: payload.targetType,
      targetId: payload.targetId,
      reason: payload.reason,
      description: payload.description?.trim() ? payload.description.trim() : null,
    })
    return data
  },
}
