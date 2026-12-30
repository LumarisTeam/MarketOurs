import { useState } from "react"
import { useSelector } from "react-redux"
import type { RootState } from "../../stores"
import { schoolService, type SchoolMember, type SchoolRole } from "../../services/schoolService"
import { formatLocalDate } from "../../lib/dateTime"
import { useLoad } from "../../hooks/useLoad"
import { ActionDialog, Badge, Empty, ErrorNote, Loading, Pager, SelectField } from "../../components/school/kit"

const PAGE_SIZE = 20
const roleNames: Record<SchoolRole, string> = { Member: "成员", Moderator: "审核员", SchoolAdmin: "校管理员" }
const statusNames = { Active: "正常", Suspended: "已冻结", Left: "已离校" }

/** 本校成员。登录账号、密码与其他学校信息不属于学校后台。 */
export default function AdminUsersPage() {
  const self = useSelector((state: RootState) => state.auth.user?.id)
  const [page, setPage] = useState(1)
  const { data, error, loading, reload } = useLoad(`members:${page}`, () => schoolService.members(page, PAGE_SIZE))
  return (
    <div className="space-y-6">
      <header>
        <h1 className="text-3xl font-bold tracking-tight">成员管理</h1>
        <p className="mt-1 text-muted-foreground">学校必须始终保留一位可用的校管理员；移交管理权时，先任命新管理员，再调整原管理员。</p>
      </header>
      <JoinRequests onApproved={reload} />
      <ErrorNote error={error} onRetry={reload} />
      {loading && <Loading />}
      {data && (data.length === 0 ? <Empty>没有更多成员</Empty> : (
        <ul className="divide-y divide-border/50 rounded-3xl border border-border/50 bg-card">
          {data.map((member) => (
            <li key={member.id} className="flex flex-wrap items-center justify-between gap-3 p-4" data-member={member.id}>
              <div>
                <p className="flex flex-wrap items-center gap-2 font-medium">
                  {member.name}{member.id === self && "（我）"}
                  <Badge tone={member.role === "SchoolAdmin" ? "good" : "muted"}>{roleNames[member.role]}</Badge>
                  {member.status !== "Active" && <Badge tone="bad">{statusNames[member.status]}</Badge>}
                </p>
                <p className="mt-1 text-xs text-muted-foreground">加入于 {formatLocalDate(member.joinedAt)}{member.suspensionReason && ` · 冻结原因：${member.suspensionReason}`}</p>
              </div>
              {member.status !== "Left" && (
                <div className="flex gap-2">
                  {member.status === "Active" && <RoleDialog member={member} onDone={reload} />}
                  <ActionDialog trigger={member.status === "Suspended" ? "解除冻结" : "冻结"} danger={member.status === "Active"}
                    title={member.status === "Suspended" ? `解除冻结 ${member.name}` : `冻结 ${member.name}`}
                    description={member.status === "Active" ? "冻结后该成员立即失去本校会话与发布能力，但仍可申诉与申请转校。" : undefined}
                    onConfirm={async (reason) => { await schoolService.setMemberStatus(member.id, member.status === "Active", reason); reload() }} />
                </div>
              )}
            </li>
          ))}
        </ul>
      ))}
      <Pager page={page} hasNext={data?.length === PAGE_SIZE} onChange={setPage} />
    </div>
  )
}

function JoinRequests({ onApproved }: { onApproved: () => void }) {
  const [page, setPage] = useState(1)
  const { data, error, reload } = useLoad(`join-requests:${page}`, () => schoolService.joinRequests(page))
  if (!error && page === 1 && !data?.length) return null
  return (
    <section className="space-y-3">
      <h2 className="text-lg font-semibold">待审核的入校申请</h2>
      <ErrorNote error={error} onRetry={reload} />
      {data?.map(request => (
        <div key={request.id} className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border p-4">
          <div className="min-w-0 flex-1 break-words">
            <p className="font-medium">{request.name}</p>
            <p className="text-sm">{request.reason || "未填写申请说明"}</p>
            <p className="text-xs text-muted-foreground">{formatLocalDate(request.createdAt)}</p>
          </div>
          <div className="flex gap-2">
            {[true, false].map(approve => {
              const label = approve ? "通过" : "拒绝"
              return <ActionDialog key={label} trigger={label} title={`${label} ${request.name} 的入校申请？`}
                danger={!approve} reason={false} onConfirm={async () => {
                  await schoolService.reviewJoin(request.id, approve)
                  if (page > 1 && data.length === 1) setPage(page - 1)
                  else reload()
                  if (approve) onApproved()
                }} />
            })}
          </div>
        </div>
      ))}
      {(page > 1 || data?.length === PAGE_SIZE) && <Pager page={page} hasNext={data?.length === PAGE_SIZE} onChange={setPage} />}
    </section>
  )
}

function RoleDialog({ member, onDone }: { member: SchoolMember; onDone: () => void }) {
  const [role, setRole] = useState<SchoolRole>(member.role)
  return (
    <ActionDialog trigger="调整角色" title={`调整 ${member.name} 的角色`} reason={false}
      onConfirm={async () => { await schoolService.setRole(member.id, role); onDone() }}>
      <SelectField label="角色" value={role} onChange={setRole} options={Object.entries(roleNames) as [SchoolRole, string][]} />
    </ActionDialog>
  )
}
