import { useState } from "react";
import { Navigate, useLocation, useNavigate } from "react-router";
import { useSelector } from "react-redux";
import { useTranslation } from "react-i18next";
import type { RootState } from "@/stores";
import { errorCodeOf, extractUserMessage } from "@/services/errorCodes";
import { schoolService, type JoinPolicy } from "@/services/schoolService";
import { completeAuth } from "@/lib/authOutcome";
import { AuthCard, SubmitForm } from "@/components/auth/AuthCard";
import { ErrorNote, Field } from "@/components/school/kit";
import { Button } from "@/components/ui/button";

/** 账号已验证但尚未加入本校：展示准入方式并确认入校。 */
export default function JoinSchoolPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const state = useLocation().state as { ticket: string; joinPolicy?: JoinPolicy; review?: "ReviewPending" | "ReviewRejected"; next: string } | null;
  const info = useSelector((root: RootState) => root.school.info);
  const [reason, setReason] = useState("");
  const [review, setReview] = useState(state?.review);
  const [invite, setInvite] = useState("");
  const [error, setError] = useState("");
  if (!state?.ticket) return <Navigate to="/login" replace />;
  const policy = state.joinPolicy ?? info?.joinPolicy ?? "Closed";

  const applying = policy === "InviteOrReview" && !invite.trim();
  const confirm = async () => {
    setError("");
    try {
      const { data } = await schoolService.confirmMembership(state.ticket, invite.trim(), applying ? reason.trim() || undefined : undefined);
      if (data.status === "ReviewPending" || data.status === "ReviewRejected") {
        setReview(data.status);
        return;
      }
      completeAuth(data, navigate, state.next);
    } catch (failure) {
      if (errorCodeOf(failure) === 2008) navigate("/login?errorCode=2009", { replace: true });
      else setError(extractUserMessage(failure));
    }
  };

  return (
    <AuthCard title={t("school.join_title", { name: info?.name })} subtitle={t(`school.join_policy.${policy}`)}>
      {review && <p role="status" className="text-sm">{t(`school.${review}`)}</p>}
      <ErrorNote error={error} />
      {policy === "Closed" && <p className="text-sm text-muted-foreground">{t("school.closed_hint")}</p>}
      <SubmitForm onSubmit={confirm}>
        {(busy) => (
          <>
            {/* 内测学校无论准入方式都凭邀请加入，因此始终可以填写。 */}
            {policy !== "Closed" && <Field label={t("school.invite_code")} value={invite} onChange={setInvite} autoComplete="off" required={policy === "Invite"} />}
            {applying && !review && <Field label={t("school.application_reason")} maxLength={256} value={reason} onChange={setReason} />}
            <p className="text-xs text-muted-foreground">{t("school.one_school_hint")}</p>
            <Button type="submit" size="lg" className="w-full rounded-2xl" disabled={busy || policy === "Closed" || (policy === "Invite" && !invite.trim())}>{t(applying ? review ? "school.check_review" : "school.apply_join" : "school.join_confirm")}</Button>
          </>
        )}
      </SubmitForm>
    </AuthCard>
  );
}
