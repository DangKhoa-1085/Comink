/** Gọi API nhóm xác thực, xác minh email, đặt lại mật khẩu và quản lý phiên — `/api/auth`. */
import { http } from '../lib/http'
import type {
  AuthResponse,
  ChangePasswordPayload,
  LoginPayload,
  RegisterPayload,
  ResetPasswordPayload,
  UserSession,
} from './types'

/** Tên thiết bị gửi kèm khi đăng nhập (để quản lý phiên). */
function detectDeviceName(): string {
  const ua = navigator.userAgent
  const browser = ua.includes('Edg/')
    ? 'Edge'
    : ua.includes('Chrome/')
      ? 'Chrome'
      : ua.includes('Firefox/')
        ? 'Firefox'
        : ua.includes('Safari/')
          ? 'Safari'
          : 'Trình duyệt'
  return `${browser} trên web`
}

export const authApi = {
  async register(payload: RegisterPayload): Promise<AuthResponse> {
    const { data } = await http.post<AuthResponse>('/api/auth/register', payload)
    return data
  },

  async login(payload: LoginPayload): Promise<AuthResponse> {
    const { data } = await http.post<AuthResponse>('/api/auth/login', {
      ...payload,
      deviceName: payload.deviceName ?? detectDeviceName(),
    })
    return data
  },

  async logout(refreshToken: string): Promise<void> {
    await http.post('/api/auth/logout', { refreshToken })
  },

  async verifyEmail(userId: string, token: string): Promise<void> {
    await http.post('/api/auth/verify-email', { userId, token })
  },

  async resendVerification(): Promise<void> {
    await http.post('/api/auth/resend-verification')
  },

  async forgotPassword(email: string): Promise<void> {
    await http.post('/api/auth/forgot-password', { email })
  },

  async resetPassword(payload: ResetPasswordPayload): Promise<void> {
    await http.post('/api/auth/reset-password', payload)
  },

  async changePassword(payload: ChangePasswordPayload): Promise<void> {
    await http.post('/api/auth/change-password', payload)
  },

  async listSessions(): Promise<UserSession[]> {
    const { data } = await http.get<UserSession[]>('/api/auth/sessions')
    return data
  },

  async revokeSession(sessionId: string): Promise<void> {
    await http.delete(`/api/auth/sessions/${sessionId}`)
  },

  async revokeOtherSessions(): Promise<{ revokedCount: number }> {
    const { data } = await http.post<{ revokedCount: number }>('/api/auth/sessions/revoke-others')
    return data
  },
}
