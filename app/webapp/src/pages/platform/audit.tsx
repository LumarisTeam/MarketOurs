import { useState } from "react";
import { platformService, type PlatformAudit } from "@/services/platformService";
import { formatLocalDateTime } from "@/lib/dateTime";
import { useLoad } from "@/hooks/useLoad";
import { Badge, Empty, ErrorNote, Loading, Pager } from "@/components/school/kit";
import { shorten } from "./labels";

const results = { Succeeded: ["成功", "good"], Rejected: ["已拒绝", "warn"], Failed: ["失败", "bad"] } as const;

export function AuditList({ name, load }: { name: string; load: (page: number) => Promise<{ data: PlatformAudit[] }> }) {
  const [page, setPage] = useState(1);
  const { data, error, loading, reload } = useLoad(`${name}:${page}`, () => load(page));
  return (
    <div className="space-y-4">
      <ErrorNote error={error} onRetry={reload} />
      {loading && <Loading />}
      {data?.length === 0 && <Empty>没有审计记录</Empty>}
      <ul className="divide-y divide-border/50 text-sm">
        {data?.map((item) => (
          <li key={item.id} className="space-y-1 py-3">
            <p className="flex flex-wrap items-center gap-2"><Badge tone={results[item.result][1]}>{results[item.result][0]}</Badge><span className="font-medium">{item.action}</span><span className="text-muted-foreground">{item.targetType} {shorten(item.targetId)}</span></p>
            {item.reason && <p className="break-words">{item.reason}</p>}
            <p className="text-xs text-muted-foreground">{formatLocalDateTime(item.createdAt)} · 操作人 {shorten(item.actorAccountId ?? item.actorMemberId)}{item.beforeState && ` · ${item.beforeState} → ${item.afterState ?? ""}`}</p>
          </li>
        ))}
      </ul>
      <Pager page={page} hasNext={data?.length === 50} onChange={setPage} />
    </div>
  );
}

export default function PlatformAuditPage() {
  return (
    <div className="space-y-6">
      <h1 className="text-3xl font-bold tracking-tight">平台审计</h1>
      <AuditList name="platform" load={(page) => platformService.audit(page)} />
    </div>
  );
}
