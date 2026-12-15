/**
 * Trạng thái phiên phía client (Zustand chỉ dùng cho trạng thái UI/phiên — AGENTS.md mục 8.3).
 * Dữ liệu server (hồ sơ, danh sách tài khoản) do TanStack Query quản lý.
 */
import { create } from 'zustand'
import { authApi } from '../api/auth'
import { usersApi } from '../api/users'
import type { AuthUser, LoginPayload, RegisterPayload } from '../api/types'
import { ApiError } from '../lib/http'
import { queryClient } from '../lib/queryClient'
import { session } from '../lib/session'
import { e2eeManager } from '../lib/e2eeManager'

interface AuthState {
  /** Người dùng hiện tại; null nghĩa là chưa đăng nhập. */
  user: AuthUser | null
  /** Đã thử khôi phục phiên từ refresh token chưa (để tránh nhấp nháy khi tải trang). */
  initialized: boolean
  /** Đang thực hiện một thao tác xác thực. */
  loading: boolean
  /** Mã lỗi của lần thao tác gần nhất (client tự dịch — AGENTS.md mục 3). */
  errorCode: string | null
  /** Chi tiết lỗi validate theo từng trường. */
  fieldErrors: Record<string, string[]>

  login: (payload: LoginPayload) => Promise<boolean>
  register: (payload: RegisterPayload) => Promise<boolean>
  logout: () => Promise<void>
  /** Xóa phiên tại client mà KHÔNG gọi API (tài khoản bị khóa hoặc phiên bị thu hồi phía server). */
  forceLogout: () => void
  /** Khôi phục phiên khi tải lại trang bằng refresh token đã lưu. */
  restoreSession: () => Promise<void>
  /** Cập nhật thông tin người dùng sau khi sửa hồ sơ. */
  setUser: (user: AuthUser) => void
  clearError: () => void
}

export const useAuthStore = create<AuthState>((set) => ({
  user: session.getUser(),
  initialized: false,
  loading: false,
  errorCode: null,
  fieldErrors: {},

  async login(payload) {
    set({ loading: true, errorCode: null, fieldErrors: {} })
    try {
      const auth = await authApi.login(payload)
      session.set(auth)
      // Xóa toàn bộ cache truy vấn cũ để tránh hiển thị dữ liệu của tài khoản trước khi chuyển tài khoản.
      await queryClient.cancelQueries()
      queryClient.clear()

      // Đồng bộ thêm avatarUrl từ hồ sơ hiện tại vì response đăng nhập không kèm trường này.
      let user = auth.user
      try {
        const profile = await usersApi.getMe()
        queryClient.setQueryData(['profile', 'me', profile.id], profile)
        user = {
          ...auth.user,
          displayName: profile.displayName,
          avatarUrl: profile.avatarUrl,
          emailConfirmed: profile.emailConfirmed ?? auth.user.emailConfirmed,
        }
        session.setUser(user)
      } catch {
        // Không chặn đăng nhập nếu tải hồ sơ phụ thất bại.
      }

      set({ user, loading: false })
      return true
    } catch (error) {
      const apiError = error instanceof ApiError ? error : null
      set({
        loading: false,
        errorCode: apiError?.code ?? 'INTERNAL_ERROR',
        fieldErrors: apiError?.fields ?? {},
      })
      return false
    }
  },

  async register(payload) {
    set({ loading: true, errorCode: null, fieldErrors: {} })
    try {
      const auth = await authApi.register(payload)
      session.set(auth)
      // Xóa toàn bộ cache truy vấn cũ khi đăng ký tài khoản mới trên cùng phiên trình duyệt.
      await queryClient.cancelQueries()
      queryClient.clear()
      set({ user: auth.user, loading: false })
      return true
    } catch (error) {
      const apiError = error instanceof ApiError ? error : null
      set({
        loading: false,
        errorCode: apiError?.code ?? 'INTERNAL_ERROR',
        fieldErrors: apiError?.fields ?? {},
      })
      return false
    }
  },

  async logout() {
    const refreshToken = session.getRefreshToken()
    // Thu hồi refresh token ở backend; lỗi mạng không được chặn việc đăng xuất tại client.
    if (refreshToken) {
      try {
        await authApi.logout(refreshToken)
      } catch {
        // Bỏ qua: phiên phía client vẫn được xóa bên dưới.
      }
    }
    session.clear()
    await e2eeManager.clearSession()
    // Hủy các truy vấn đang chạy và xóa cache TanStack Query của phiên vừa đăng xuất.
    await queryClient.cancelQueries()
    queryClient.clear()
    set({ user: null, errorCode: null, fieldErrors: {} })
  },

  forceLogout() {
    // Không gọi /api/auth/logout: tài khoản đã bị khóa thì mọi refresh token đã bị thu hồi
    // phía server (Giai đoạn 5). Chỉ cần xóa phiên cục bộ; route bảo vệ sẽ đưa về trang đăng nhập.
    session.clear()
    void e2eeManager.clearSession()
    void queryClient.cancelQueries()
    queryClient.clear()
    set({ user: null, errorCode: null, fieldErrors: {} })
  },

  async restoreSession() {
    if (!session.hasStoredSession()) {
      set({ user: null, initialized: true })
      return
    }

    try {
      // Gọi một endpoint cần xác thực: interceptor sẽ tự dùng refresh token để lấy access token mới.
      const profile = await usersApi.getMe()
      const user: AuthUser = {
        id: profile.id,
        userName: profile.userName,
        email: profile.email,
        displayName: profile.displayName,
        avatarUrl: profile.avatarUrl,
        roles: profile.roles,
        emailConfirmed: profile.emailConfirmed,
      }
      session.setUser(user)
      queryClient.setQueryData(['profile', 'me', user.id], profile)
      set({ user, initialized: true })
    } catch {
      // Refresh token hết hiệu lực hoặc tài khoản bị khóa → coi như chưa đăng nhập.
      session.clear()
      await queryClient.cancelQueries()
      queryClient.clear()
      set({ user: null, initialized: true })
    }
  },

  setUser(user) {
    session.setUser(user)
    set({ user })
  },

  clearError() {
    set({ errorCode: null, fieldErrors: {} })
  },
}))

/** Tiện ích đọc trạng thái ngoài component (dùng trong route guard). */
export function isAuthenticated(): boolean {
  return useAuthStore.getState().user !== null
}
