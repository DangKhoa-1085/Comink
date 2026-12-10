import { Navigate, createBrowserRouter } from 'react-router-dom'
import { AppLayout } from '../components/layout/AppLayout'
import { ProtectedRoute, RequireRole } from '../components/layout/ProtectedRoute'
import { HomePage } from '../pages/HomePage'
import { LoginPage } from '../pages/LoginPage'
import { RegisterPage } from '../pages/RegisterPage'
import { VerifyEmailPage } from '../pages/VerifyEmailPage'
import { ForgotPasswordPage } from '../pages/ForgotPasswordPage'
import { ResetPasswordPage } from '../pages/ResetPasswordPage'
import { ProfilePage } from '../pages/ProfilePage'
import { AdminLayout } from '../components/admin/AdminLayout'
import { AdminDashboardPage } from '../pages/AdminDashboardPage'
import { AdminUsersPage } from '../pages/AdminUsersPage'
import { AdminContentPage } from '../pages/AdminContentPage'
import { AdminReportsPage } from '../pages/AdminReportsPage'
import { AdminAuditLogsPage } from '../pages/AdminAuditLogsPage'
import { AdminModerationPage } from '../pages/AdminModerationPage'
import { NotFoundPage } from '../pages/NotFoundPage'
import { FeedPage } from '../pages/FeedPage'
import { SearchPage } from '../pages/SearchPage'
import { FriendsPage } from '../pages/FriendsPage'
import { UserProfilePage } from '../pages/UserProfilePage'
import { MessagesPage } from '../pages/MessagesPage'
import { ChatPage } from '../pages/ChatPage'
import { CallPage } from '../pages/CallPage'
import { NotificationsPage } from '../pages/NotificationsPage'
import { AiChatPage } from '../pages/AiChatPage'

/**
 * Bảng định tuyến của web.
 * - `/login`, `/register`: công khai.
 * - `/` (bảng tin khi đã đăng nhập), `/feed`, `/profile`, `/search`, `/friends`, `/users/:id`:
 *   yêu cầu đăng nhập.
 * - `/admin/users`: yêu cầu role `Admin` (backend vẫn kiểm tra lại — AGENTS.md mục 9.2).
 */
export const router = createBrowserRouter([
  {
    path: '/',
    element: <AppLayout />,
    children: [
      { index: true, element: <HomePage /> },
      { path: 'login', element: <LoginPage /> },
      { path: 'register', element: <RegisterPage /> },
      { path: 'verify-email', element: <VerifyEmailPage /> },
      { path: 'forgot-password', element: <ForgotPasswordPage /> },
      { path: 'reset-password', element: <ResetPasswordPage /> },
      {
        element: <ProtectedRoute />,
        children: [
          { path: 'profile', element: <ProfilePage /> },
          { path: 'search', element: <SearchPage /> },
          { path: 'friends', element: <FriendsPage /> },
          { path: 'users/:id', element: <UserProfilePage /> },
          { path: 'feed', element: <FeedPage /> },
          { path: 'messages', element: <MessagesPage /> },
          { path: 'messages/:conversationId', element: <ChatPage /> },
          { path: 'notifications', element: <NotificationsPage /> },
          { path: 'ai', element: <AiChatPage /> },
          // Lịch sử cuộc gọi đã được ẩn; link cũ quay về Tin nhắn. Trang đang gọi vẫn ở bên dưới.
          { path: 'calls', element: <Navigate to="/messages" replace /> },
          { path: 'calls/:callId', element: <CallPage /> },
        ],
      },
      {
        path: 'admin',
        element: <RequireRole role="Admin" />,
        children: [
          {
            element: <AdminLayout />,
            children: [
              { index: true, element: <AdminDashboardPage /> },
              { path: 'users', element: <AdminUsersPage /> },
              { path: 'content', element: <AdminContentPage /> },
              { path: 'reports', element: <AdminReportsPage /> },
              { path: 'audit-logs', element: <AdminAuditLogsPage /> },
              { path: 'moderation', element: <AdminModerationPage /> },
            ],
          },
        ],
      },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
])
