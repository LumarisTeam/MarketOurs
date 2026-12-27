import { useState } from "react";
import type { AppealStatus, TransferStatus, TransferView } from "@/services/accountService";
import { platformService } from "@/services/platformService";
import { formatLocalDateTime } from "@/lib/dateTime";
import { useLoad } from "@/hooks/useLoad";
import { toast } from "@/lib/toast";
import { ActionDialog, Badge, CheckField, Empty, ErrorNote, Field, Loading, Pager, Panel, SelectField } from "@/components/school/kit";
import { shorten } from "./labels";

const statusNames: Record<TransferStatus, string> = { Pending: "待处理", Approved: "已批准", Rejected: "已拒绝", Cancelled: "已取消", Expired: "已过期" };
const tone = (status: string) => (status === "Pending" ? "warn" : status === "Approved" ? "good" : "muted");

export function PlatformTransfersPage() {
  const [status, setStatus] = useState<TransferStatus | "">("Pending");
  const [page, setPage] = useState(1);
  const { data, error, loading, reload } = useLoad(`${status}:${page}`, () => platformService.transfers(page, status || undefined));
  // 列表只有学校标识；名称来自学校列表，失败时显示缩写。
  const schools = useLoad("names", () => platformService.schools(1, 100));
  const nameOf = (id: string) => schools.data?.find((school) => school.id === id)?.name ?? shorten(id);
  return (
    <div className="space-y-6">
      <header className="flex items-end justify-between gap-3">
        <h1 className="text-3xl font-bold tracking-tight">转校审批</h1>
        <SelectField label="状态" value={status} onChange={(value) => { setStatus(value); setPage(1); }} options={[["", "全部"], ...Object.entries(statusNames) as [TransferStatus, string][]]} />
      </header>
      <ErrorNote error={error} onRetry={reload} />
      {loading && <Loading />}
      {data?.length === 0 && <Empty>没有申请</Empty>}
      <ul className="space-y-3">
        {data?.map((item) => (
          <li key={item.id} data-transfer={item.id} className="space-y-2 rounded-3xl border border-border/50 bg-card p-5 text-sm">
            <p className="flex flex-wrap items-center gap-2"><Badge tone={tone(item.status)}>{statusNames[item.status]}</Badge><span className="font-medium">{nameOf(item.sourceSchoolId)} → {nameOf(item.targetSchoolId)}</span>{item.sourceSuspended && <Badge tone="bad">原校冻结中</Badge>}</p>
            <p className="break-words">{item.reason}</p>
            <p className="text-xs text-muted-foreground">账号 {shorten(item.accountId)} · {formatLocalDateTime(item.createdAt)}{item.expiresAt && ` · 凭证到期 ${formatLocalDateTime(item.expiresAt)}`}</p>
            {item.decisionReason && <p className="text-muted-foreground">处理意见：{item.decisionReason}</p>}
            {item.status === "Pending" && <div className="flex gap-2"><ApproveDialog item={item} onDone={reload} />
              <ActionDialog trigger="拒绝" title="拒绝转校" danger onConfirm={async (reason) => { await platformService.rejectTransfer(item.id, reason); reload(); }} /></div>}
          </li>
        ))}
      </ul>
      <Pager page={page} hasNext={data?.length === 20} onChange={setPage} />
    </div>
  );
}

function ApproveDialog({ item, onDone }: { item: TransferView; onDone: () => void }) {
  const [sanction, setSanction] = useState(false);
  const [suspendedSchool, setSuspendedSchool] = useState(false);
  return (
    <ActionDialog trigger="批准" title="批准转校" description="批准后立即离开原校并撤销原校会话；原内容留在原校。"
      onConfirm={async (reason) => {
        try {
          await platformService.approveTransfer(item.id, { reason, reviewedSanction: sanction, reviewedSuspendedSchool: suspendedSchool });
        } finally {
          // 凭证过期时服务端会关闭申请（409），列表须同步。
          onDone();
        }
      }}>
      {item.sourceSuspended && <CheckField label="已复核该成员在原校的冻结处分" checked={sanction} onChange={setSanction} />}
      <CheckField label="已复核原校处于暂停状态的影响（如适用）" checked={suspendedSchool} onChange={setSuspendedSchool} />
    </ActionDialog>
  );
}

export function PlatformAppealsPage() {
  const [status, setStatus] = useState<AppealStatus | "">("Pending");
  const [page, setPage] = useState(1);
  const { data, error, loading, reload } = useLoad(`${status}:${page}`, () => platformService.appeals(page, status || undefined));
  return (
    <div className="space-y-6">
      <header className="flex items-end justify-between gap-3">
        <h1 className="text-3xl font-bold tracking-tight">申诉</h1>
        <SelectField label="状态" value={status} onChange={(value) => { setStatus(value); setPage(1); }} options={[["", "全部"], ["Pending", "待处理"], ["Approved", "已批准"], ["Rejected", "已拒绝"]]} />
      </header>
      <ErrorNote error={error} onRetry={reload} />
      {loading && <Loading />}
      {data?.length === 0 && <Empty>没有申诉</Empty>}
      <ul className="space-y-3">
        {data?.map((item) => (
          <li key={item.id} className="space-y-2 rounded-3xl border border-border/50 bg-card p-5 text-sm">
            <p className="flex flex-wrap items-center gap-2"><Badge tone={tone(item.status)}>{statusNames[item.status]}</Badge>{item.kind === "Suspension" ? "成员冻结" : "历史内容处理"}{item.targetId && <span className="text-muted-foreground">{item.targetType} {shorten(item.targetId)}</span>}</p>
            <p className="whitespace-pre-wrap break-words">{item.statement}</p>
            {item.decisionReason && <p className="text-muted-foreground">处理意见：{item.decisionReason}</p>}
            {item.status === "Pending" && <div className="flex gap-2">
              <ActionDialog trigger="批准" title="批准申诉" onConfirm={async (reason) => { await platformService.decideAppeal(item.id, true, reason); reload(); }} />
              <ActionDialog trigger="拒绝" title="拒绝申诉" danger onConfirm={async (reason) => { await platformService.decideAppeal(item.id, false, reason); reload(); }} /></div>}
          </li>
        ))}
      </ul>
      <Pager page={page} hasNext={data?.length === 20} onChange={setPage} />
    </div>
  );
}

/** 合同没有账号检索；账号 ID 来自转校、申诉或审计记录。 */
export function PlatformAccountsPage() {
  const [id, setId] = useState("");
  const [password, setPassword] = useState("");
  const [lastAdmin, setLastAdmin] = useState(false);
  const target = id.trim();
  return (
    <div className="space-y-6">
      <h1 className="text-3xl font-bold tracking-tight">账号处置</h1>
      <Panel description="停用账号会立即撤销其全部会话。账号 ID 可从转校、申诉或审计记录取得。">
        <Field label="账号 ID" value={id} onChange={setId} maxLength={64} />
        <div className="flex flex-wrap gap-2">
          <ActionDialog trigger="停用账号" title="停用账号" danger disabled={!target}
            onConfirm={async (reason) => { await platformService.setAccountStatus(target, { isActive: false, reason, acknowledgeLastAdmin: lastAdmin }); toast.success("账号已停用"); }}>
            <CheckField label="该账号可能是某校最后一位管理员，已知晓影响" checked={lastAdmin} onChange={setLastAdmin} />
          </ActionDialog>
          <ActionDialog trigger="恢复账号" title="恢复账号" disabled={!target}
            onConfirm={async (reason) => { await platformService.setAccountStatus(target, { isActive: true, reason, acknowledgeLastAdmin: false }); toast.success("账号已恢复"); }} />
          <ActionDialog trigger="重置密码" title="重置密码" danger disabled={!target}
            onConfirm={async (reason) => { await platformService.resetPassword(target, { newPassword: password, reason }); setPassword(""); toast.success("密码已重置"); }}>
            <Field label="新密码" type="password" autoComplete="new-password" value={password} onChange={setPassword} minLength={6} maxLength={128} />
          </ActionDialog>
        </div>
      </Panel>
    </div>
  );
}
