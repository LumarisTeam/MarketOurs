import { Suspense, lazy, useEffect } from "react"
import { useDispatch, useSelector } from "react-redux"
import { BrowserRouter, Navigate, Outlet, Route, Routes } from "react-router"
import { ThemeProvider } from "./components/theme-provider"
import { Toaster } from "./components/ui/sonner"
import { MainLayout } from "./components/layout/MainLayout"
import { PageLoading } from "./components/layout/PageLoading"
import { ReadableContent, RequireFeature, RequireMember, SchoolGate } from "./components/school/SchoolGate"
import { basename, rememberMember, scope } from "./multischool/runtime"
import { authService } from "./services/authService"
import { hasSession } from "./services/authSession"
import { userService } from "./services/userService"
import type { RootState } from "./stores"
import { markHydrated, setUser } from "./stores/authSlice"

// Admin shell (Guard + Layout) is lazy-loaded — only downloaded for admin users
const AdminShell = lazy(() => import("./components/auth/AdminShell").then(m => ({ default: m.AdminShell })))
const AdminOnly = lazy(() => import("./components/auth/AdminShell").then(m => ({ default: m.AdminOnly })))

// Route-level code splitting — each page is loaded on demand
const HomePage = lazy(() => import("./pages/home"))
const HotPage = lazy(() => import("./pages/hot"))
const TeacherCommentsPage = lazy(() => import("./pages/teacher-comments"))
const AdminDashboard = lazy(() => import("./pages/admin/dashboard"))
const AdminUsersPage = lazy(() => import("./pages/admin/users"))
const AdminInvitationsPage = lazy(() => import("./pages/admin/invitations"))
const AdminPostsPage = lazy(() => import("./pages/admin/posts"))
const AdminTagsPage = lazy(() => import("./pages/admin/tags"))
const AdminWordsPage = lazy(() => import("./pages/admin/words"))
const AdminCommentsPage = lazy(() => import("./pages/admin/comments"))
const AdminTeacherCommentsPage = lazy(() => import("./pages/admin/teacher-comments"))
const AdminReportsPage = lazy(() => import("./pages/admin/reports"))
const LoginPage = lazy(() => import("./pages/login"))
const LoginCallbackPage = lazy(() => import("./pages/login/callback"))
const RegisterPage = lazy(() => import("./pages/register"))
const PostDetailPage = lazy(() => import("./pages/post/detail"))
const CreatePostPage = lazy(() => import("./pages/post/create"))
const NotificationsPage = lazy(() => import("./pages/notifications"))
const ProfilePage = lazy(() => import("./pages/profile"))
const PublicProfilePage = lazy(() => import("./pages/profile/public"))
const FollowingPage = lazy(() => import("./pages/profile/following"))
const ForgotPasswordPage = lazy(() => import("./pages/forgot-password"))
const ResetPasswordPage = lazy(() => import("./pages/profile/reset-password"))
const TermsPage = lazy(() => import("./pages/legal/terms"))
const PrivacyPage = lazy(() => import("./pages/legal/privacy"))
const TagPage = lazy(() => import("./pages/tag"))
const DirectoryPage = lazy(() => import("./pages/school/directory"))
const JoinSchoolPage = lazy(() => import("./pages/school/join"))
const BoundElsewherePage = lazy(() => import("./pages/school/bound-elsewhere"))
const AcceptAdminPage = lazy(() => import("./pages/school/accept-admin"))
const AccountPage = lazy(() => import("./pages/account"))
const CredentialLogin = lazy(() => import("./pages/account/login").then(m => ({ default: m.CredentialLogin })))
const PlatformShell = lazy(() => import("./pages/platform/shell").then(m => ({ default: m.PlatformShell })))
const PlatformSchoolsPage = lazy(() => import("./pages/platform/schools"))
const PlatformSchoolPage = lazy(() => import("./pages/platform/school"))
const PlatformAuditPage = lazy(() => import("./pages/platform/audit"))
const PlatformTransfersPage = lazy(() => import("./pages/platform/governance").then(m => ({ default: m.PlatformTransfersPage })))
const PlatformAppealsPage = lazy(() => import("./pages/platform/governance").then(m => ({ default: m.PlatformAppealsPage })))
const PlatformAccountsPage = lazy(() => import("./pages/platform/governance").then(m => ({ default: m.PlatformAccountsPage })))
const PlatformLogsPage = lazy(() => import("./pages/admin/logs"))
const PlatformBlacklistPage = lazy(() => import("./pages/admin/blacklist"))

/** 载入本校成员资料。断网时保留会话，恢复连接后重试；会话失效由请求层统一清除。 */
function useMember() {
  const dispatch = useDispatch()
  const { isAuthenticated, user } = useSelector((state: RootState) => state.auth)
  const needed = isAuthenticated && !user

  useEffect(() => {
    if (!needed) return
    let active = true
    const load = () => userService.getProfile().then(
      ({ data }) => {
        if (!active || !hasSession()) return
        rememberMember(data.id)
        dispatch(setUser(data))
      },
      () => { if (active) dispatch(markHydrated()) },
    )
    void load()
    addEventListener("online", load)
    return () => {
      active = false
      removeEventListener("online", load)
    }
  }, [dispatch, needed])
}

const member = (page: React.ReactNode) => <RequireMember>{page}</RequireMember>

function SchoolRoutes() {
  useMember()
  return (
    <Routes>
      {/* 筹备中的学校只开放管理员接任，不经过学校状态检查 */}
      <Route path="/admin-invitation" element={<AcceptAdminPage />} />
      <Route element={<SchoolGate><Outlet /></SchoolGate>}>
        <Route element={<MainLayout><Outlet /></MainLayout>}>
          <Route element={<ReadableContent><Outlet /></ReadableContent>}>
            <Route path="/" element={<HomePage />} />
            <Route path="/hot" element={<RequireFeature feature="hotList"><HotPage /></RequireFeature>} />
            <Route path="/teacher-comments" element={<RequireFeature feature="teacherReviews"><TeacherCommentsPage /></RequireFeature>} />
            <Route path="/teacher-comments/course" element={<RequireFeature feature="teacherReviews"><TeacherCommentsPage /></RequireFeature>} />
            <Route path="/post/:id" element={<PostDetailPage />} />
            <Route path="/tag/:id" element={<TagPage />} />
            <Route path="/user/:id" element={<PublicProfilePage />} />
          </Route>
          <Route path="/post/create" element={member(<CreatePostPage />)} />
          <Route path="/notifications" element={member(<NotificationsPage />)} />
          <Route path="/profile" element={member(<ProfilePage />)} />
          <Route path="/following" element={member(<FollowingPage />)} />
          <Route path="/account" element={member(<AccountPage />)} />
          <Route path="/login" element={<LoginPage />} />
          <Route path="/login-callback" element={<LoginCallbackPage />} />
          <Route path="/register" element={<RegisterPage />} />
          <Route path="/join" element={<JoinSchoolPage />} />
          <Route path="/bound-elsewhere" element={<BoundElsewherePage />} />
          <Route path="/forgot-password" element={<ForgotPasswordPage />} />
          <Route path="/profile/reset-password" element={<ResetPasswordPage />} />
          <Route path="/terms" element={<TermsPage />} />
          <Route path="/privacy" element={<PrivacyPage />} />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Route>

        {/* 校内后台：审核员与校管理员 */}
        <Route path="/admin" element={<AdminShell />}>
          <Route path="posts" element={<AdminPostsPage />} />
          <Route path="comments" element={<AdminCommentsPage />} />
          <Route path="teacher-comments" element={<AdminTeacherCommentsPage />} />
          <Route path="reports" element={<AdminReportsPage />} />
          <Route path="words" element={<AdminWordsPage />} />
          <Route element={<AdminOnly />}>
            <Route index element={<AdminDashboard />} />
            <Route path="users" element={<AdminUsersPage />} />
            <Route path="invitations" element={<AdminInvitationsPage />} />
            <Route path="tags" element={<AdminTagsPage />} />
          </Route>
        </Route>
      </Route>
    </Routes>
  )
}

function PlainPage() {
  return <main className="mx-auto max-w-3xl px-4 py-10"><Outlet /></main>
}

function AccountRoutes() {
  const authenticated = useSelector((state: RootState) => state.auth.isAuthenticated)
  return (
    <Routes>
      <Route element={<PlainPage />}>
        <Route path="/" element={authenticated ? <AccountPage /> : <Navigate to="/login" replace />} />
        <Route path="/login" element={<CredentialLogin title="账号中心" subtitle="学校暂停或成员被冻结时，也可在此转校、申诉或管理登录方式。" login={authService.accountLogin} />} />
        <Route path="/forgot-password" element={<ForgotPasswordPage />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>
  )
}

function PlatformRoutes() {
  return (
    <Routes>
      <Route path="/login" element={<CredentialLogin title="平台管理" subtitle="仅限平台管理人员。学校管理员请从学校后台登录。" login={authService.platformLogin} />} />
      <Route path="/forgot-password" element={<ForgotPasswordPage />} />
      <Route element={<PlatformShell />}>
        <Route path="/" element={<PlatformSchoolsPage />} />
        <Route path="/schools/:id" element={<PlatformSchoolPage />} />
        <Route path="/transfers" element={<PlatformTransfersPage />} />
        <Route path="/appeals" element={<PlatformAppealsPage />} />
        <Route path="/accounts" element={<PlatformAccountsPage />} />
        <Route path="/audit" element={<PlatformAuditPage />} />
        <Route path="/logs" element={<PlatformLogsPage />} />
        <Route path="/blacklist" element={<PlatformBlacklistPage />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>
  )
}

export function App() {
  return (
    <ThemeProvider defaultTheme="system" storageKey="marketours-theme">
      <BrowserRouter basename={basename}>
        <Toaster richColors closeButton />
        <Suspense fallback={<PageLoading />}>
          {scope.kind === "school" ? <SchoolRoutes />
            : scope.kind === "account" ? <AccountRoutes />
              : scope.kind === "platform" ? <PlatformRoutes />
                : <main className="mx-auto max-w-3xl px-4 py-10"><DirectoryPage /></main>}
        </Suspense>
      </BrowserRouter>
    </ThemeProvider>
  )
}
