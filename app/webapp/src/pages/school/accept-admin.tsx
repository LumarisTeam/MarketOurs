import { useState } from "react";
import { useSearchParams } from "react-router";
import { useTranslation } from "react-i18next";
import { extractUserMessage } from "@/services/errorCodes";
import { schoolService } from "@/services/schoolService";
import { AuthCard, SubmitForm } from "@/components/auth/AuthCard";
import { SchoolMessage } from "@/components/school/SchoolGate";
import { ErrorNote, Field } from "@/components/school/kit";
import { Button } from "@/components/ui/button";

/** 定向管理员邀请；筹备中的学校也可完成。接受后不产生会话。 */
export default function AcceptAdminInvitationPage() {
  const { t } = useTranslation();
  const [query] = useSearchParams();
  const [inviteCode, setInviteCode] = useState(query.get("code") ?? "");
  const [email, setEmail] = useState("");
  const [flowId, setFlowId] = useState("");
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [password, setPassword] = useState("");
  const [status, setStatus] = useState("");
  const [error, setError] = useState("");

  const submit = async () => {
    setError("");
    try {
      const target = { inviteCode: inviteCode.trim(), email: email.trim() };
      if (!flowId) setFlowId((await schoolService.sendAdminInviteCode(target)).data.flowId);
      else setStatus((await schoolService.acceptAdminInvite({ ...target, flowId, code: code.trim(), name: name.trim() || undefined, password: password || undefined })).data.schoolStatus);
    } catch (failure) {
      setError(extractUserMessage(failure));
    }
  };

  if (status) return (
    <SchoolMessage title={t("school.admin_accepted")} detail={t(status === "Draft" ? "school.admin_accepted_draft" : "school.admin_accepted_open")} />
  );
  return (
    <AuthCard title={t("school.admin_invite_title")} subtitle={t("school.admin_invite_desc")}>
      <ErrorNote error={error} />
      <SubmitForm onSubmit={submit}>
        {(busy) => (
          <>
            <Field label={t("school.invite_code")} value={inviteCode} onChange={setInviteCode} disabled={!!flowId} autoComplete="off" required />
            <Field label={t("auth.email")} type="email" value={email} onChange={setEmail} disabled={!!flowId} required />
            {flowId && (
              <>
                <Field label={t("auth.verification_code")} value={code} onChange={setCode} inputMode="numeric" maxLength={6} required />
                <Field label={t("auth.display_name")} value={name} onChange={setName} hint={t("school.new_account_only")} />
                <Field label={t("auth.password")} type="password" value={password} onChange={setPassword} autoComplete="new-password" hint={t("school.new_account_only")} />
              </>
            )}
            <Button type="submit" size="lg" className="w-full rounded-2xl" disabled={busy}>{t(flowId ? "school.admin_accept" : "auth.send_code")}</Button>
          </>
        )}
      </SubmitForm>
    </AuthCard>
  );
}
