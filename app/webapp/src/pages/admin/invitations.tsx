import { useState } from "react"
import { schoolService, type Invitation } from "../../services/schoolService"
import { formatLocalDateTime } from "../../lib/dateTime"
import { useLoad } from "../../hooks/useLoad"
import { ActionDialog, Badge, Empty, ErrorNote, Field, Loading, Panel } from "../../components/school/kit"
import { SubmitForm } from "../../components/auth/AuthCard"
import { Button } from "../../components/ui/button"

export default function AdminInvitationsPage() {
  const { data, error, loading, reload } = useLoad("invitations", schoolService.invitations)
  const [openedAt] = useState(() => Date.now())
  const [recipient, setRecipient] = useState("")
  const [maxUses, setMaxUses] = useState("1")
  const [validDays, setValidDays] = useState("7")
  const [issued, setIssued] = useState("")
  const [failure, setFailure] = useState<unknown>(null)

  const create = async () => {
    setFailure(null)
    try {
      setIssued((await schoolService.createInvitation({ recipient: recipient.trim() || undefined, maxUses: Number(maxUses), validDays: Number(validDays) })).data.code)
      setRecipient("")
      reload()
    } catch (e) {
      setFailure(e)
    }
  }

  const stateOf = (item: Invitation) => item.revokedAt ? "已撤销" : Date.parse(item.expiresAt) < openedAt ? "已过期" : item.usedCount >= item.maxUses ? "已用完" : "有效"

  return (
    <div className="space-y-6">
      <h1 className="text-3xl font-bold tracking-tight">入校邀请</h1>
      <Panel title="签发邀请" description="仅用于普通成员入校。邀请码只显示一次。">
        <SubmitForm onSubmit={create}>
          {(busy) => (
            <>
              <div className="grid gap-4 sm:grid-cols-3">
                <Field label="限定邮箱或手机号（可选）" value={recipient} onChange={setRecipient} maxLength={128} />
                <Field label="可用次数" type="number" min={1} max={1000} value={maxUses} onChange={setMaxUses} required />
                <Field label="有效天数" type="number" min={1} max={90} value={validDays} onChange={setValidDays} required />
              </div>
              <ErrorNote error={failure} />
              <Button type="submit" disabled={busy}>签发</Button>
            </>
          )}
        </SubmitForm>
        {issued && <p className="rounded-2xl bg-primary/10 p-4 text-sm">邀请码（请立即保存）：<code className="select-all font-mono" data-testid="invite-code">{issued}</code></p>}
      </Panel>
      <ErrorNote error={error} onRetry={reload} />
      {loading && <Loading />}
      {data && (data.length === 0 ? <Empty>尚无邀请</Empty> : (
        <ul className="divide-y divide-border/50 rounded-3xl border border-border/50 bg-card">
          {data.map((item) => (
            <li key={item.id} className="flex flex-wrap items-center justify-between gap-3 p-4 text-sm">
              <div>
                <p className="flex items-center gap-2"><Badge tone={stateOf(item) === "有效" ? "good" : "muted"}>{stateOf(item)}</Badge>已用 {item.usedCount} / {item.maxUses}{item.hasRecipient && " · 限定对象"}</p>
                <p className="mt-1 text-xs text-muted-foreground">到期 {formatLocalDateTime(item.expiresAt)}</p>
              </div>
              {stateOf(item) === "有效" && <ActionDialog trigger="撤销" title="撤销邀请" danger reason={false} onConfirm={async () => { await schoolService.revokeInvitation(item.id); reload() }} />}
            </li>
          ))}
        </ul>
      ))}
    </div>
  )
}
