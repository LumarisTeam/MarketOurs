import { Link } from "react-router"
import { schoolService } from "../../services/schoolService"
import { useLoad } from "../../hooks/useLoad"
import { ErrorNote, Loading } from "../../components/school/kit"

export default function AdminDashboard() {
  const { data, error, loading, reload } = useLoad("statistics", schoolService.statistics)
  const cards = data ? [
    ["正常成员", data.activeMembers, "/admin/users"],
    ["已冻结成员", data.suspendedMembers, "/admin/users"],
    ["帖子", data.posts, "/admin/posts"],
    ["待审帖子", data.pendingPosts, "/admin/posts"],
    ["待审评论", data.pendingComments, "/admin/comments"],
    ["待处理举报", data.pendingReports, "/admin/reports"],
  ] as const : []
  return (
    <div className="space-y-6">
      <header>
        <h1 className="text-3xl font-bold tracking-tight">学校概览</h1>
        <p className="mt-1 text-muted-foreground">只统计本校数据。</p>
      </header>
      <ErrorNote error={error} onRetry={reload} />
      {loading && <Loading />}
      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
        {cards.map(([name, value, href]) => (
          <Link key={name} to={href} className="rounded-3xl border border-border/50 bg-card p-6 hover:border-primary/40">
            <p className="text-sm text-muted-foreground">{name}</p>
            <p className="mt-1 text-3xl font-semibold tabular-nums">{value}</p>
          </Link>
        ))}
      </div>
    </div>
  )
}
