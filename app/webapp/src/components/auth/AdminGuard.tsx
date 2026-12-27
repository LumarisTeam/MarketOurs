import { Navigate } from "react-router"
import { useSelector } from "react-redux"
import type { RootState } from "../../stores"
import { Loading } from "../school/kit"
import { RequireMember, SchoolMessage } from "../school/SchoolGate"

/** 菜单与页面按本校角色显示；真正的权限始终由服务端判断。学校角色不带来任何平台权限。 */
export function AdminGuard({ adminOnly = false, children }: { adminOnly?: boolean; children: React.ReactNode }) {
  const { isHydrated, user } = useSelector((state: RootState) => state.auth)
  return (
    <RequireMember>
      {!user
        ? (isHydrated ? <Navigate to="/" replace /> : <Loading />)
        : user.role === "Admin" || (!adminOnly && user.role === "Moderator")
          ? children
          : <SchoolMessage title="权限不足" detail={adminOnly ? "此页面仅对本校管理员开放。" : "此页面仅对本校管理员与审核员开放。"} />}
    </RequireMember>
  )
}
