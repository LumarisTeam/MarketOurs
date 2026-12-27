import { useState } from "react"
import { Link } from "react-router"
import { adminService } from "../../services/adminService"
import { formatLocalDateTime } from "../../lib/dateTime"
import { useLoad } from "../../hooks/useLoad"
import { ActionDialog, Badge, Empty, ErrorNote, Loading, Pager, SelectField } from "../../components/school/kit"

const targetNames = ["帖子", "评论", "用户"]
const reasonNames = ["垃圾广告", "欺诈/交易风险", "色情低俗", "仇恨/骚扰", "其他"]
const statusNames = ["待处理", "已处理", "已驳回"]
const options = (all: string, names: string[]) => [["", all] as const, ...names.map((name, i) => [String(i), name] as const)]

export default function AdminReportsPage() {
  const [status, setStatus] = useState("0")
  const [target, setTarget] = useState("")
  const [page, setPage] = useState(1)
  const number = (value: string) => (value === "" ? undefined : Number(value))
  const { data, error, loading, reload } = useLoad(`reports:${status}:${target}:${page}`, () => adminService.getReports(page, 20, number(status), number(target)))
  return (
    <div className="space-y-6">
      <header>
        <h1 className="text-3xl font-bold tracking-tight">举报中心</h1>
        <p className="mt-1 text-muted-foreground">处理举报不会自动删除内容，请在审核页面另行处置。</p>
      </header>
      <div className="grid gap-3 sm:grid-cols-2">
        <SelectField label="状态" value={status} onChange={(value) => { setStatus(value); setPage(1) }} options={options("全部状态", statusNames)} />
        <SelectField label="对象" value={target} onChange={(value) => { setTarget(value); setPage(1) }} options={options("全部对象", targetNames)} />
      </div>
      <ErrorNote error={error} onRetry={reload} />
      {loading && <Loading />}
      {data?.items.length === 0 && <Empty>没有符合条件的举报</Empty>}
      <ul className="space-y-3">
        {data?.items.map((report) => (
          <li key={report.id} data-report={report.id} className="flex flex-wrap items-start justify-between gap-3 rounded-3xl border border-border/50 bg-card p-5 text-sm">
            <div className="min-w-0 space-y-1">
              <p className="flex flex-wrap items-center gap-2"><Badge tone={report.status === 0 ? "warn" : "muted"}>{statusNames[report.status]}</Badge><Badge>{reasonNames[report.reason]}</Badge>{targetNames[report.targetType]}</p>
              <p className="break-words font-medium">{report.targetSummary}</p>
              {report.description && <p className="break-words text-muted-foreground">{report.description}</p>}
              <p className="text-xs text-muted-foreground">{report.reporterName} · {formatLocalDateTime(report.createdAt)}
                {report.targetType !== 1 && <Link to={report.targetType === 0 ? `/post/${report.targetId}` : `/user/${report.targetId}`} className="ml-2 text-primary hover:underline">查看</Link>}
              </p>
              {report.resolutionNote && <p className="text-xs text-muted-foreground">处理备注：{report.resolutionNote}</p>}
            </div>
            {report.status === 0 && (
              <div className="flex gap-2">
                <ActionDialog trigger="处理" title="标记为已处理" reason="optional" onConfirm={async (note) => { await adminService.updateReportStatus(report.id, { status: 1, resolutionNote: note || undefined }); reload() }} />
                <ActionDialog trigger="驳回" title="驳回举报" reason="optional" onConfirm={async (note) => { await adminService.updateReportStatus(report.id, { status: 2, resolutionNote: note || undefined }); reload() }} />
              </div>
            )}
          </li>
        ))}
      </ul>
      <Pager page={page} hasNext={data?.hasNextPage ?? false} onChange={setPage} />
    </div>
  )
}
