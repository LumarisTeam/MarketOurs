import { useState } from "react";
import { Link, Navigate, useNavigate, useOutletContext } from "react-router";
import { CommandKeys } from "@/multischool/commands";
import { isValidSlug } from "@/multischool/scope";
import { platformService, type SchoolStatus } from "@/services/platformService";
import type { JoinPolicy, ReadPolicy } from "@/services/schoolService";
import { useLoad } from "@/hooks/useLoad";
import { SubmitForm } from "@/components/auth/AuthCard";
import { Badge, Empty, ErrorNote, Field, Loading, Pager, Panel, SelectField } from "@/components/school/kit";
import { Button } from "@/components/ui/button";
import { joinOptions, provisioningNames, readOptions, statusNames, statusTone } from "./labels";

const commands = new CommandKeys();

export default function PlatformSchoolsPage() {
  const { auditorOnly } = useOutletContext<{ auditorOnly: boolean }>();
  const [status, setStatus] = useState<SchoolStatus | "">("");
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const { data, error, loading, reload } = useLoad(auditorOnly ? null : `${status}:${page}`, () => platformService.schools(page, 20, status || undefined));
  if (auditorOnly) return <Navigate to="/audit" replace />;

  return (
    <div className="space-y-6">
      <header className="flex flex-wrap items-end justify-between gap-3">
        <h1 className="text-3xl font-bold tracking-tight">学校</h1>
        <div className="flex items-end gap-3">
          <SelectField label="状态" value={status} onChange={(value) => { setStatus(value); setPage(1); }}
            options={[["", "全部"], ...Object.entries(statusNames) as [SchoolStatus, string][]]} />
          <Button className="h-11" onClick={() => setCreating(!creating)}>{creating ? "收起" : "新建学校"}</Button>
        </div>
      </header>
      {creating && <CreateSchool />}
      <ErrorNote error={error} onRetry={reload} />
      {loading && <Loading />}
      {data?.length === 0 && <Empty>没有符合条件的学校</Empty>}
      <ul className="divide-y divide-border/50 rounded-3xl border border-border/50 bg-card">
        {data?.map((school) => (
          <li key={school.id}>
            <Link to={`/schools/${school.id}`} className="flex flex-wrap items-center justify-between gap-3 p-4 hover:bg-muted/40">
              <span><span className="font-medium">{school.name}</span> <span className="text-sm text-muted-foreground">/{school.slug}</span></span>
              <span className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                成员 {school.memberCount} · 帖子 {school.postCount} · 管理员 {school.adminCount}
                {school.status === "Draft" && <Badge tone={school.provisioningStatus === "Failed" ? "bad" : "muted"}>{provisioningNames[school.provisioningStatus]}</Badge>}
                {school.deliveryPaused && <Badge tone="warn">投递已暂停</Badge>}
                <Badge tone={statusTone[school.status]}>{statusNames[school.status]}</Badge>
              </span>
            </Link>
          </li>
        ))}
      </ul>
      <Pager page={page} hasNext={data?.length === 20} onChange={setPage} />
    </div>
  );
}

function CreateSchool() {
  const navigate = useNavigate();
  const [name, setName] = useState("");
  const [slug, setSlug] = useState("");
  const [readPolicy, setReadPolicy] = useState<ReadPolicy>("MembersOnly");
  const [joinPolicy, setJoinPolicy] = useState<JoinPolicy>("Invite");
  const [error, setError] = useState<unknown>(null);
  const create = async () => {
    setError(null);
    const data = { name: name.trim(), slug, readPolicy, joinPolicy };
    try {
      const school = (await commands.run("create", data, (key) => platformService.create(key, data))).data;
      navigate(`/schools/${school.id}`);
    } catch (failure) {
      setError(failure);
    }
  };
  return (
    <Panel title="新建学校" description="新学校处于筹备状态，完成初始化、首任管理员接任与发布检查后才能开放。">
      <SubmitForm onSubmit={create}>
        {(busy) => (
          <>
            <div className="grid gap-4 sm:grid-cols-2">
              <Field label="学校名称" value={name} onChange={setName} maxLength={128} required />
              <Field label="地址标识" value={slug} onChange={(value) => setSlug(value.toLowerCase())} maxLength={63} required hint={slug && !isValidSlug(slug) ? "只能使用小写字母、数字与连字符" : `访问地址：/s/${slug || "…"}`} />
              <SelectField label="可读范围" value={readPolicy} onChange={setReadPolicy} options={readOptions} />
              <SelectField label="加入方式" value={joinPolicy} onChange={setJoinPolicy} options={joinOptions} />
            </div>
            <ErrorNote error={error} />
            <Button type="submit" disabled={busy || !name.trim() || !isValidSlug(slug)}>创建</Button>
          </>
        )}
      </SubmitForm>
    </Panel>
  );
}
