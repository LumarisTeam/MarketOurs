import { useEffect, useEffectEvent, useState } from "react";
import { Link, useParams } from "react-router";
import { CommandKeys } from "@/multischool/commands";
import { errorCodeOf } from "@/services/errorCodes";
import { platformService, type PlatformSchool, type SchoolSettings, type Transition } from "@/services/platformService";
import { formatLocalDateTime } from "@/lib/dateTime";
import { toast } from "@/lib/toast";
import { useLoad } from "@/hooks/useLoad";
import { SubmitForm } from "@/components/auth/AuthCard";
import { ActionDialog, Badge, CheckField, ErrorNote, Field, Loading, Panel, SelectField } from "@/components/school/kit";
import { Button } from "@/components/ui/button";
import { AuditList } from "./audit";
import { joinOptionsFor, provisioningNames, readOptions, statusNames, statusTone } from "./labels";

const commands = new CommandKeys();
/** 409 时服务端数据已变化，刷新后由操作人重新判断，不自动重放。 */
const CONFLICTS = [5107, 5108, 5109, 5110];

const transitions: Record<PlatformSchool["status"], [Transition, string, string, boolean?][]> = {
  Draft: [["pilot", "开始试点", "试点学校不出现在公开目录。请填写验收记录号。"]],
  Pilot: [["activate", "正式开放", "开放后出现在公开目录。请填写验收记录号。"], ["suspend", "暂停", "成员会话立即失效，校内业务停止。", true]],
  Active: [["suspend", "暂停", "成员会话立即失效，校内业务停止。", true]],
  Suspended: [["resume", "恢复开放", "恢复后成员须重新登录。"], ["archive", "归档", "归档后不能恢复。", true]],
  Archived: [],
};

export default function PlatformSchoolPage() {
  const { id = "" } = useParams();
  const { data: school, error, loading, reload } = useLoad(id, () => platformService.school(id));
  const report = useLoad(school ? `${id}:${school.version}` : null, () => platformService.statusReport(id));
  const [auditRound, setAuditRound] = useState(0);

  const initializing = school?.provisioningStatus === "Running" || (school?.provisioningStatus === "Pending" && !!school.provisioningStep);
  const poll = useEffectEvent(reload);
  useEffect(() => {
    if (!initializing) return;
    const timer = setInterval(() => poll(), 2000);
    return () => clearInterval(timer);
  }, [initializing]);

  if (loading) return <Loading />;
  if (!school) return <ErrorNote error={error} onRetry={reload} />;

  const run = async <T,>(name: string, payload: unknown, action: (key: string) => Promise<T>) => {
    try {
      const result = await commands.run(`${id}:${name}`, payload, action);
      toast.success("操作成功");
      reload();
      setAuditRound((round) => round + 1);
      return result;
    } catch (failure) {
      if (CONFLICTS.includes(errorCodeOf(failure))) reload();
      throw failure;
    }
  };

  return (
    <div className="space-y-6">
      <header className="space-y-2">
        <Link to="/" className="text-sm text-primary hover:underline">← 全部学校</Link>
        <h1 className="flex flex-wrap items-center gap-3 text-3xl font-bold tracking-tight">{school.name}
          <Badge tone={statusTone[school.status]}>{statusNames[school.status]}</Badge>
          {school.deliveryPaused && <Badge tone="warn">投递已暂停</Badge>}
        </h1>
        <p className="text-sm text-muted-foreground">/s/{school.slug} · 版本 {school.version} · 成员 {school.memberCount} · 帖子 {school.postCount} · 管理员 {school.adminCount}</p>
      </header>

      <Panel title="初始化" description={`模板 ${school.templateId ?? "campus-v1"}`}
        actions={school.status === "Draft" && (
          <InitializeButton school={school} run={run} disabled={initializing || school.provisioningStatus === "Ready"} />
        )}>
        <p className="flex flex-wrap items-center gap-2 text-sm">
          <Badge tone={school.provisioningStatus === "Ready" ? "good" : school.provisioningStatus === "Failed" ? "bad" : "warn"}>{provisioningNames[school.provisioningStatus]}</Badge>
          {school.provisioningStep && <span className="text-muted-foreground">步骤：{school.provisioningStep}</span>}
        </p>
        {school.provisioningError && <ErrorNote error={`初始化未完成：${school.provisioningError}`} />}
      </Panel>

      <Panel title="校管理员" description="邀请只能由指定邮箱本人接受一次；邀请码仅通过邮件送达，不在此处显示。">
        <InviteAdmin school={school} run={run} />
      </Panel>

      <Panel title="状态与发布检查">
        {school.missingRequirements.length > 0 ? (
          <div className="rounded-2xl bg-amber-500/10 p-4 text-sm">
            <p className="font-medium">以下条件尚未满足，开放前必须完成：</p>
            <ul className="mt-1 list-disc pl-5">{school.missingRequirements.map((item) => <li key={item}>{item}</li>)}</ul>
          </div>
        ) : <p className="text-sm text-muted-foreground">发布条件均已满足。</p>}
        <div className="flex flex-wrap gap-2">
          {transitions[school.status].map(([action, name, description, danger]) => (
            <ActionDialog key={action} trigger={name} title={`${name}：${school.name}`} description={description} danger={danger}
              onConfirm={(reason) => run(action, { version: school.version, reason }, (key) => platformService.transition(key, id, action, school.version, reason))} />
          ))}
        </div>
      </Panel>

      {school.status !== "Archived" && <Settings key={school.version} school={school} run={run} />}

      <Panel title="运行状况" description="只含聚合数字，不含任何校内内容或成员信息。" actions={<Button size="sm" variant="outline" onClick={report.reload}>刷新</Button>}>
        <ErrorNote error={report.error} onRetry={report.reload} />
        {report.data && (
          <div className="space-y-3 text-sm">
            <p>近一日加入 {report.data.operations.membersJoinedLastDay} · 发帖 {report.data.operations.postsLastDay} · 待审 {report.data.operations.pendingReviews}</p>
            <p className="text-muted-foreground">事件：{Object.entries(report.data.operations.events).map(([name, count]) => `${name} ${count}`).join("，") || "无"}</p>
            {report.data.operations.oldestPendingEventAt && <p className="text-muted-foreground">最早待处理事件：{formatLocalDateTime(report.data.operations.oldestPendingEventAt)}</p>}
            {report.data.alerts.map((alert) => <p key={alert.kind} className="text-destructive">{alert.kind}：{alert.detail}</p>)}
          </div>
        )}
        <div className="flex flex-wrap gap-2">
          <ActionDialog trigger={school.deliveryPaused ? "恢复投递" : "暂停投递"} title={school.deliveryPaused ? "恢复投递" : "暂停投递"} description="只影响本校的后台任务与外发通知，校内业务照常。"
            onConfirm={(reason) => run("delivery", { version: school.version, reason, paused: !school.deliveryPaused }, (key) => platformService.setDelivery(key, id, !school.deliveryPaused, school.version, reason))} />
          <ActionDialog trigger="重排失败事件" title="重排失败事件" description="交接结果不明的外发不会重排。"
            onConfirm={(reason) => run("requeue", { reason }, (key) => platformService.requeue(key, id, reason))} />
        </div>
      </Panel>

      <Panel title="审计"><AuditList key={auditRound} name={`school:${id}`} load={(page) => platformService.schoolAudit(id, page)} /></Panel>
    </div>
  );
}

type Run = <T>(name: string, payload: unknown, action: (key: string) => Promise<T>) => Promise<T>;

function InitializeButton({ school, run, disabled }: { school: PlatformSchool; run: Run; disabled: boolean }) {
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  const start = async () => {
    setBusy(true);
    setError(null);
    try {
      await run("initialize", school.version, (key) => platformService.initialize(key, school.id, school.version));
    } catch (failure) {
      setError(failure);
    }
    setBusy(false);
  };
  return (
    <div className="space-y-2">
      <Button size="sm" disabled={disabled || busy} onClick={() => void start()}>{school.provisioningStatus === "Failed" ? "重试初始化" : "开始初始化"}</Button>
      <ErrorNote error={error} />
    </div>
  );
}

function InviteAdmin({ school, run }: { school: PlatformSchool; run: Run }) {
  const [email, setEmail] = useState("");
  const [days, setDays] = useState("3");
  const [error, setError] = useState<unknown>(null);
  /** 到期时间在首次提交时确定，重试时沿用，保证请求内容一致。 */
  const [attempt, setAttempt] = useState<{ email: string; days: string; expiresAt: string } | null>(null);
  if (school.status === "Archived") return <p className="text-sm text-muted-foreground">学校已归档。</p>;
  const invite = async () => {
    setError(null);
    const target = attempt?.email === email && attempt.days === days ? attempt : { email, days, expiresAt: new Date(Date.now() + Number(days) * 86_400_000).toISOString() };
    setAttempt(target);
    try {
      await run("invite", target, (key) => platformService.inviteAdmin(key, school.id, target.email.trim(), target.expiresAt));
      setEmail("");
      setAttempt(null);
    } catch (failure) {
      setError(failure);
    }
  };
  return (
    <SubmitForm onSubmit={invite}>
      {(busy) => (
        <>
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label="管理员邮箱" type="email" value={email} onChange={setEmail} maxLength={128} required />
            <Field label="有效天数" type="number" min={1} max={30} value={days} onChange={setDays} required />
          </div>
          <ErrorNote error={error} />
          <Button type="submit" variant="outline" disabled={busy}>发送邀请</Button>
        </>
      )}
    </SubmitForm>
  );
}

/** 服务端以空值表示未设置（名额不限、配额用部署默认值）；留空保存不改变原值为空的配额，0 恢复默认。 */
const quotaText = (value: number | null) => value === null ? "" : String(value);
const quota = (text: string, current: number | null) => text.trim() === "" ? (current === null ? null : 0) : Number(text);

const lines = (value: string) => value.split(/[\s,，]+/).filter(Boolean);

function Settings({ school, run }: { school: PlatformSchool; run: Run }) {
  const [form, setForm] = useState({
    name: school.name, description: school.description ?? "", region: school.region ?? "", logoUrl: school.logoUrl ?? "",
    readPolicy: school.readPolicy, joinPolicy: school.joinPolicy, domains: school.verifiedDomains.join("\n"), namespaces: school.campusNamespaces.join("\n"),
    memberLimit: quotaText(school.memberLimit), requests: quotaText(school.requestLimitPerMinute), uploads: quotaText(school.uploadLimitPerDay),
    teacherReviews: school.features.teacherReviews, postReview: school.features.postReviewRequired, hotList: school.features.hotList,
  });
  const [error, setError] = useState<unknown>(null);
  const set = <K extends keyof typeof form>(name: K) => (value: (typeof form)[K]) => setForm((current) => ({ ...current, [name]: value }));

  const save = async () => {
    setError(null);
    const data: SchoolSettings = {
      name: form.name.trim(), description: form.description, region: form.region, logoUrl: form.logoUrl || null, readPolicy: form.readPolicy, joinPolicy: form.joinPolicy,
      verifiedDomains: lines(form.domains), campusNamespaces: lines(form.namespaces), memberLimit: quota(form.memberLimit, school.memberLimit),
      requestLimitPerMinute: quota(form.requests, school.requestLimitPerMinute), uploadLimitPerDay: quota(form.uploads, school.uploadLimitPerDay),
      teacherReviewEnabled: form.teacherReviews, postReviewRequired: form.postReview, hotListEnabled: form.hotList,
    };
    try {
      await run("update", { version: school.version, data }, (key) => platformService.update(key, school.id, school.version, data));
    } catch (failure) {
      setError(failure);
    }
  };

  return (
    <Panel title="学校设置">
      <SubmitForm onSubmit={save}>
        {(busy) => (
          <>
            <div className="grid gap-4 sm:grid-cols-2">
              <Field label="名称" value={form.name} onChange={set("name")} maxLength={128} required />
              <Field label="地区" value={form.region} onChange={set("region")} />
              <Field label="简介" value={form.description} onChange={set("description")} />
              <Field label="徽标地址" type="url" value={form.logoUrl} onChange={set("logoUrl")} />
              <SelectField label="可读范围" value={form.readPolicy} onChange={set("readPolicy")} options={readOptions} />
              <SelectField label="加入方式" value={form.joinPolicy} onChange={set("joinPolicy")} options={joinOptionsFor(school.joinPolicy)} />
              {form.joinPolicy === "VerifiedDomain" && <Field label="校园邮箱域名（以逗号分隔）" value={form.domains} onChange={set("domains")} />}
              {form.joinPolicy === "CampusSSO" && <Field label="身份提供方标识（以逗号分隔）" value={form.namespaces} onChange={set("namespaces")} />}
              <Field label="成员上限（留空或 0 为不限）" type="number" min={0} value={form.memberLimit} onChange={set("memberLimit")} />
              <Field label="每分钟请求上限（留空或 0 为默认）" type="number" min={0} value={form.requests} onChange={set("requests")} />
              <Field label="每日上传上限（留空或 0 为默认）" type="number" min={0} value={form.uploads} onChange={set("uploads")} />
            </div>
            <div className="flex flex-wrap gap-6">
              <CheckField label="教师评价" checked={form.teacherReviews} onChange={set("teacherReviews")} />
              <CheckField label="发帖先审后发" checked={form.postReview} onChange={set("postReview")} />
              <CheckField label="热榜" checked={form.hotList} onChange={set("hotList")} />
            </div>
            <ErrorNote error={error} />
            <Button type="submit" variant="outline" disabled={busy}>保存设置</Button>
          </>
        )}
      </SubmitForm>
    </Panel>
  );
}
