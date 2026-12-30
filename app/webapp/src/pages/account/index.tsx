import { useEffect, useEffectEvent, useState } from "react";
import { useSelector } from "react-redux";
import { useSearchParams } from "react-router";
import { useTranslation } from "react-i18next";
import type { RootState } from "@/stores";
import { basename, endSession, schoolSlug } from "@/multischool/runtime";
import { schoolPath } from "@/multischool/scope";
import { BASE_URL } from "@/services/apiClient";
import { accountService, type AppealKind } from "@/services/accountService";
import { extractUserMessage, getErrorMessage } from "@/services/errorCodes";
import { schoolService } from "@/services/schoolService";
import { findOAuthProviderMeta, resolveEnabledOAuthProviders, useExternalOAuthProviders } from "@/lib/oauthProviders";
import { formatLocalDate } from "@/lib/dateTime";
import { toast } from "@/lib/toast";
import { useLoad } from "@/hooks/useLoad";
import { ActionDialog, Badge, CheckField, Empty, ErrorNote, Field, Loading, Panel, SelectField, TextField } from "@/components/school/kit";
import { SubmitForm } from "@/components/auth/AuthCard";
import { Button } from "@/components/ui/button";

/** 一次性确认；页面重复挂载时共用同一次请求。 */
let confirmation: { code: string; result: Promise<unknown> } | null = null;

/** 第三方授权回跳只带一次性代码，由发起绑定的标签页提交校验值后才写入。 */
function useBindingConfirmation(session: boolean, onBound: () => void) {
  const [query, setQuery] = useSearchParams();
  const [outcome, setOutcome] = useState<{ error: string | null } | null>(null);
  const code = query.get("bindCode");
  const finish = useEffectEvent((error: string | null) => {
    setOutcome({ error });
    setQuery({}, { replace: true });
    if (!error) onBound();
  });
  useEffect(() => {
    if (!session || !code) return;
    if (confirmation?.code !== code) confirmation = { code, result: accountService.confirmBinding(code) };
    let active = true;
    confirmation.result.then(
      () => { if (active) finish(null); },
      (failure: unknown) => { if (active) finish(extractUserMessage(failure)); },
    );
    return () => { active = false; };
  }, [session, code]);
  return outcome;
}

/** 平台账号：登录方式、转校、离校与申诉。学校暂停或成员被冻结时，从 /account 登录后仍可使用。 */
export default function AccountPage() {
  const { t, i18n } = useTranslation();
  const [query] = useSearchParams();
  const session = useSelector((state: RootState) => state.auth.isAuthenticated);
  const overview = useLoad(session ? "overview" : null, accountService.overview);
  const transfers = useLoad(session ? "transfers" : null, accountService.transfers);
  const appeals = useLoad(session ? "appeals" : null, accountService.appeals);
  const directory = useLoad("schools", schoolService.directory);
  const { enabledIds } = useExternalOAuthProviders();
  const binding = useBindingConfirmation(session, overview.reload);
  const school = overview.data?.currentSchool ?? null;
  const pending = transfers.data?.find((item) => item.status === "Pending");
  const failed = query.get("errorCode");

  if (overview.loading) return <Loading />;
  if (overview.error) return <ErrorNote error={overview.error} onRetry={overview.reload} />;

  return (
    <div className="space-y-6">
      <header className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="text-3xl font-semibold tracking-tight">{t("school.account_area")}</h1>
          <p className="mt-1 text-sm text-muted-foreground">{t("school.account_desc")}</p>
        </div>
        {!schoolSlug && <Button variant="outline" onClick={endSession}>{t("nav.logout")}</Button>}
      </header>
      {query.has("error") && <ErrorNote error={getErrorMessage(Number(failed))} />}
      {binding?.error && <ErrorNote error={binding.error} />}
      {binding && !binding.error && <p className="rounded-2xl bg-primary/10 p-4 text-sm text-primary">{t("school.bind_done")}</p>}

      <Panel title={t("school.current_school")}>
        {school ? (
          <div className="flex flex-wrap items-center justify-between gap-3">
            <p className="flex items-center gap-2 font-medium">{school.name}
              <Badge tone={overview.data?.memberStatus === "Active" ? "good" : "bad"}>{t(`school.member_status.${overview.data?.memberStatus}`)}</Badge>
            </p>
            <div className="flex gap-2">
              {school.slug !== schoolSlug && <a className="text-sm font-medium text-primary hover:underline" href={schoolPath(school.slug)}>{t("school.go_to", { name: school.name })}</a>}
              <LeaveDialog name={school.name} />
            </div>
          </div>
        ) : <Empty>{t("school.no_school")}</Empty>}
      </Panel>

      <Panel title={t("school.contact_info")}>
        <div className="grid gap-3 text-sm sm:grid-cols-2">
          <div>
            <p className="text-muted-foreground">{t("auth.email")}</p>
            <p className="mt-1 font-medium">{overview.data?.maskedEmail ?? t("school.not_bound")}</p>
          </div>
          <div>
            <p className="text-muted-foreground">{t("auth.phone")}</p>
            <p className="mt-1 font-medium">{overview.data?.maskedPhone ?? t("school.not_bound")}</p>
          </div>
        </div>
        <ContactForm onChanged={overview.reload} />
      </Panel>

      <Panel title={t("profile.third_party_bindings")}>
        <Identities bound={overview.data?.identities ?? []} enabled={enabledIds} onChanged={overview.reload} />
      </Panel>

      <Panel title={t("school.transfer")} description={t("school.transfer_desc")}>
        <ErrorNote error={transfers.error} onRetry={transfers.reload} />
        {school && !pending && directory.data && <TransferForm current={school.slug} schools={directory.data} onDone={transfers.reload} />}
        <ul className="divide-y divide-border/50">
          {transfers.data?.map((item) => (
            <li key={item.id} className="flex flex-wrap items-center justify-between gap-3 py-3 text-sm">
              <div>
                <p className="flex items-center gap-2"><Badge tone={item.status === "Approved" ? "good" : item.status === "Pending" ? "warn" : "muted"}>{t(`school.transfer_status.${item.status}`)}</Badge>{item.reason}</p>
                {item.decisionReason && <p className="mt-1 text-muted-foreground">{t("school.decision")}: {item.decisionReason}</p>}
                <p className="mt-1 text-xs text-muted-foreground">{formatLocalDate(item.createdAt, i18n.resolvedLanguage)}</p>
              </div>
              {item.status === "Pending" && (
                <ActionDialog trigger={t("school.cancel_transfer")} title={t("school.cancel_transfer")} reason={false}
                  onConfirm={async () => { await accountService.cancelTransfer(item.id); transfers.reload(); }} />
              )}
            </li>
          ))}
        </ul>
      </Panel>

      <Panel title={t("school.appeal")} description={t("school.appeal_desc")}>
        <AppealForm defaultSlug={school?.slug ?? ""} onDone={appeals.reload} />
        <ErrorNote error={appeals.error} onRetry={appeals.reload} />
        <ul className="divide-y divide-border/50">
          {appeals.data?.map((item) => (
            <li key={item.id} className="space-y-1 py-3 text-sm">
              <p className="flex items-center gap-2"><Badge tone={item.status === "Approved" ? "good" : item.status === "Pending" ? "warn" : "muted"}>{t(`school.transfer_status.${item.status}`)}</Badge>{t(`school.appeal_kind.${item.kind}`)}</p>
              <p className="text-muted-foreground">{item.statement}</p>
              {item.decisionReason && <p className="text-muted-foreground">{t("school.decision")}: {item.decisionReason}</p>}
            </li>
          ))}
        </ul>
      </Panel>

      <Panel title={t("profile.change_password")} description={t("school.password_desc")}>
        <PasswordForm />
        <a className="text-sm font-medium text-primary hover:underline" href={`${basename}/forgot-password`}>{t("auth.forgot_password")}</a>
      </Panel>
    </div>
  );
}

function LeaveDialog({ name }: { name: string }) {
  const { t } = useTranslation();
  const [confirmed, setConfirmed] = useState(false);
  return (
    <ActionDialog trigger={t("school.leave")} title={t("school.leave_title", { name })} description={t("school.leave_desc")} danger
      onConfirm={async (reason) => {
        if (!confirmed) throw { userMessage: t("school.must_confirm") };
        await accountService.leave({ reason, confirmed });
        endSession();
      }}>
      <CheckField label={t("school.leave_confirm")} checked={confirmed} onChange={setConfirmed} />
    </ActionDialog>
  );
}

function TransferForm({ current, schools, onDone }: { current: string; schools: { slug: string; name: string; joinPolicy: string }[]; onDone: () => void }) {
  const { t } = useTranslation();
  const options = schools.filter((s) => s.slug !== current);
  const [slug, setSlug] = useState(options[0]?.slug ?? "");
  const [invite, setInvite] = useState("");
  const [reason, setReason] = useState("");
  const [confirmed, setConfirmed] = useState(false);
  const [error, setError] = useState<unknown>(null);
  if (!options.length) return <Empty>{t("school.none")}</Empty>;
  const target = options.find((s) => s.slug === slug);

  const apply = async () => {
    setError(null);
    try {
      await accountService.applyTransfer({ targetSlug: slug, inviteCode: invite.trim() || undefined, reason: reason.trim(), confirmed });
      onDone();
    } catch (failure) {
      setError(failure);
    }
  };

  return (
    <SubmitForm onSubmit={apply}>
      {(busy) => (
        <>
          <SelectField label={t("school.transfer_target")} value={slug} onChange={setSlug} options={options.map((s) => [s.slug, s.name] as const)} />
          {target?.joinPolicy === "Invite" && <Field label={t("school.invite_code")} value={invite} onChange={setInvite} required autoComplete="off" />}
          <TextField label={t("school.reason")} value={reason} onChange={setReason} maxLength={512} required />
          <CheckField label={t("school.transfer_confirm")} checked={confirmed} onChange={setConfirmed} />
          <ErrorNote error={error} />
          <Button type="submit" disabled={busy || !confirmed}>{t("school.apply_transfer")}</Button>
        </>
      )}
    </SubmitForm>
  );
}

function AppealForm({ defaultSlug, onDone }: { defaultSlug: string; onDone: () => void }) {
  const { t } = useTranslation();
  const [kind, setKind] = useState<AppealKind>("Suspension");
  const [slug, setSlug] = useState(defaultSlug);
  const [targetType, setTargetType] = useState("Post");
  const [targetId, setTargetId] = useState("");
  const [statement, setStatement] = useState("");
  const [error, setError] = useState<unknown>(null);

  const submit = async () => {
    setError(null);
    try {
      await accountService.appeal({
        kind, schoolSlug: slug.trim(), statement: statement.trim(),
        ...(kind === "HistoricalContent" ? { targetType, targetId: targetId.trim() } : {}),
      });
      setStatement("");
      toast.success(t("school.appeal_sent"));
      onDone();
    } catch (failure) {
      setError(failure);
    }
  };

  return (
    <SubmitForm onSubmit={submit}>
      {(busy) => (
        <>
          <SelectField label={t("school.appeal_type")} value={kind} onChange={setKind}
            options={[["Suspension", t("school.appeal_kind.Suspension")], ["HistoricalContent", t("school.appeal_kind.HistoricalContent")]]} />
          <Field label={t("school.slug")} value={slug} onChange={setSlug} required />
          {kind === "HistoricalContent" && (
            <div className="grid gap-4 sm:grid-cols-2">
              <SelectField label={t("school.content_type")} value={targetType} onChange={setTargetType} options={[["Post", t("school.post")], ["Comment", t("school.comment")]]} />
              <Field label={t("school.content_id")} value={targetId} onChange={setTargetId} maxLength={64} required />
            </div>
          )}
          <TextField label={t("school.statement")} value={statement} onChange={setStatement} maxLength={1024} required />
          <ErrorNote error={error} />
          <Button type="submit" variant="outline" disabled={busy}>{t("school.appeal_submit")}</Button>
        </>
      )}
    </SubmitForm>
  );
}

function Identities({ bound, enabled, onChanged }: { bound: string[]; enabled: string[]; onChanged: () => void }) {
  const { t } = useTranslation();
  const [flowId, setFlowId] = useState("");
  const [code, setCode] = useState("");
  const names = new Set(bound.map((id) => findOAuthProviderMeta(id)?.id ?? id));
  const items = [...names].map((id) => ({ id, label: findOAuthProviderMeta(id)?.labelKey, isBound: true }))
    .concat(resolveEnabledOAuthProviders(enabled).filter((p) => !names.has(p.id)).map((p) => ({ id: p.id, label: p.labelKey, isBound: false })));
  if (!items.length) return <Empty>{t("school.no_identity")}</Empty>;

  const bind = async (provider: string) => {
    try {
      const path = (await accountService.bind(provider, location.origin + location.pathname)).data;
      if (path.startsWith("/v2/auth/")) location.assign(BASE_URL + path);
    } catch (failure) {
      toast.error(extractUserMessage(failure));
    }
  };

  return (
    <ul className="divide-y divide-border/50">
      {items.map((item) => (
        <li key={item.id} className="flex items-center justify-between py-3 text-sm">
          <span>{item.label ? t(item.label) : item.id}</span>
          {item.isBound ? (
            <ActionDialog trigger={t("profile.unbind")} title={t("profile.unbind_title")} description={t("school.unbind_desc")} reason={false} danger
              onConfirm={async () => {
                await accountService.unbind({ provider: bound.find((id) => (findOAuthProviderMeta(id)?.id ?? id) === item.id) ?? item.id, flowId, code: code.trim() });
                setCode("");
                setFlowId("");
                onChanged();
              }}>
              <div className="flex items-end gap-3">
                <div className="flex-1"><Field label={t("auth.verification_code")} value={code} onChange={setCode} maxLength={6} /></div>
                <Button type="button" variant="secondary" onClick={() => void sendUnbindCode(setFlowId)}>{t("auth.send_code")}</Button>
              </div>
            </ActionDialog>
          ) : <Button type="button" size="sm" variant="outline" onClick={() => void bind(item.id)}>{t("profile.bind_now")}</Button>}
        </li>
      ))}
    </ul>
  );
}

async function sendUnbindCode(onFlow: (id: string) => void) {
  try {
    onFlow((await accountService.sendUnbindCode()).data.flowId);
  } catch (failure) {
    toast.error(extractUserMessage(failure));
  }
}

function PasswordForm() {
  const { t } = useTranslation();
  const [oldPassword, setOld] = useState("");
  const [newPassword, setNew] = useState("");
  const [confirmation, setConfirmation] = useState("");

  async function submit() {
    if (!/^(?=.*[a-z])(?=.*[A-Z])(?=.*[0-9]).{6,128}$/.test(newPassword)) {
      toast.error(t("auth.password_requirement"));
      return;
    }
    if (confirmation !== newPassword) {
      toast.error(t("profile.passwords_not_match"));
      return;
    }
    try {
      await accountService.changePassword({ oldPassword, newPassword });
      setOld("");
      setNew("");
      setConfirmation("");
      toast.success(t("school.password_changed"));
    } catch (failure) {
      toast.error(extractUserMessage(failure));
    }
  }

  return (
    <SubmitForm onSubmit={submit}>
      {(busy) => (
        <fieldset disabled={busy} className="mb-3 space-y-3">
          <Field type="password" autoComplete="current-password" label={t("profile.old_password")} value={oldPassword} onChange={setOld} maxLength={128} required />
          <div className="grid gap-3 sm:grid-cols-2">
            <Field type="password" autoComplete="new-password" label={t("auth.new_password")} hint={t("auth.password_requirement")} value={newPassword} onChange={setNew} maxLength={128} required />
            <Field type="password" autoComplete="new-password" label={t("profile.confirm_password")} value={confirmation} onChange={setConfirmation} maxLength={128} required />
          </div>
          <Button type="submit">{t("profile.change_password")}</Button>
        </fieldset>
      )}
    </SubmitForm>
  );
}

function ContactForm({ onChanged }: { onChanged: () => void }) {
  const { t } = useTranslation();
  const [contact, setContact] = useState("");
  const [flowId, setFlowId] = useState("");
  const [code, setCode] = useState("");
  const [sending, setSending] = useState(false);

  async function send() {
    if (!contact.trim() || sending) return;
    setSending(true);
    try {
      setFlowId((await accountService.sendContactCode(contact.trim())).data.flowId);
      setCode("");
      toast.success(t("profile.verification_sent"));
    } catch (failure) {
      toast.error(extractUserMessage(failure));
    } finally {
      setSending(false);
    }
  }

  async function submit() {
    if (!flowId) return send();
    if (sending || !code.trim()) return;
    try {
      await accountService.changeContact({ contact: contact.trim(), flowId, code: code.trim() });
      setFlowId("");
      setCode("");
      setContact("");
      toast.success(t("school.contact_changed"));
      onChanged();
    } catch (failure) {
      toast.error(extractUserMessage(failure));
    }
  }

  return (
    <SubmitForm onSubmit={submit}>
      {(busy) => (
        <fieldset disabled={busy || sending} className="mt-4 space-y-3">
          <div className="flex flex-wrap items-end gap-3">
            <div className="min-w-48 flex-1">
              <Field label={t("school.new_contact")} value={contact} maxLength={128} required autoComplete="off"
                onChange={(value) => { setContact(value); setFlowId(""); setCode(""); }} />
            </div>
            <Button type="button" variant="outline" disabled={!contact.trim()} onClick={() => void send()}>
              {t(flowId ? "auth.resend_code_action" : "auth.send_code")}
            </Button>
          </div>
          {flowId && (
            <div className="flex flex-wrap items-end gap-3">
              <Field label={t("auth.verification_code")} value={code} onChange={setCode} maxLength={16} autoComplete="one-time-code" required />
              <Button type="submit" disabled={!code.trim()}>{t("profile.confirm_change")}</Button>
            </div>
          )}
        </fieldset>
      )}
    </SubmitForm>
  );
}
