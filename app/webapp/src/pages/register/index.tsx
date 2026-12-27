import { useState } from "react";
import { Link, Navigate, useNavigate, useSearchParams } from "react-router";
import { useSelector } from "react-redux";
import { useTranslation } from "react-i18next";
import type { RootState } from "@/stores";
import { authService } from "@/services/authService";
import { extractUserMessage } from "@/services/errorCodes";
import { safeInternalPath } from "@/multischool/scope";
import { completeAuth } from "@/lib/authOutcome";
import { isAccount, isStrongPassword } from "@/lib/credentials";
import { DTO_LIMITS } from "@/lib/dtoValidation";
import { useCountdown } from "@/hooks/useCountdown";
import { AgreeTerms } from "@/components/auth/AgreeTerms";
import { AuthCard, SubmitForm } from "@/components/auth/AuthCard";
import { PasswordInput } from "@/components/auth/PasswordInput";
import { SliderCaptcha } from "@/components/auth/SliderCaptcha";
import { ErrorNote, Field } from "@/components/school/kit";
import { Button } from "@/components/ui/button";

export default function RegisterPage() {
  const { t } = useTranslation();
  const [query] = useSearchParams();
  const navigate = useNavigate();
  const { info } = useSelector((state: RootState) => state.school);
  const authenticated = useSelector((state: RootState) => state.auth.isAuthenticated);
  const [name, setName] = useState("");
  const [account, setAccount] = useState("");
  const [password, setPassword] = useState("");
  const [agreed, setAgreed] = useState(false);
  const [captcha, setCaptcha] = useState(false);
  const [flowId, setFlowId] = useState("");
  const [code, setCode] = useState("");
  const [countdown, setCountdown] = useCountdown();
  const [error, setError] = useState("");
  const next = safeInternalPath(query.get("next"));

  if (authenticated) return <Navigate to={next} replace />;

  const start = async (captchaToken: string) => {
    setCaptcha(false);
    setError("");
    try {
      setFlowId((await authService.register({ account: account.trim(), password, name: name.trim(), captchaToken })).data.flowId);
      setCountdown(60);
    } catch (failure) {
      setError(extractUserMessage(failure, t("auth.error_registration_failed")));
    }
  };

  const verify = async () => {
    setError("");
    try {
      completeAuth((await authService.verifyRegistration({ flowId, account: account.trim(), code: code.trim() })).data, navigate, next);
    } catch (failure) {
      setError(extractUserMessage(failure, t("auth.error_registration_failed")));
    }
  };

  return (
    <AuthCard title={flowId ? t("auth.verification") : t("auth.create_account")} subtitle={flowId ? undefined : t("auth.join_community")}>
      {info && !flowId && <p className="rounded-2xl bg-muted/50 px-4 py-3 text-sm">{t(`school.join_policy.${info.joinPolicy}`)}</p>}
      <ErrorNote error={error} />
      {flowId ? (
        <SubmitForm onSubmit={verify}>
          {(busy) => (
            <>
              <p className="text-center text-sm">{t("auth.verification_code_sent_to")} <span className="font-medium text-primary">{account}</span></p>
              <Field label={t("auth.verification_code")} value={code} onChange={setCode} inputMode="numeric" maxLength={6} required />
              <Button type="submit" size="lg" className="w-full rounded-2xl" disabled={busy || code.trim().length < 4}>{t("auth.verify_and_complete")}</Button>
              <div className="flex justify-between">
                <Button type="button" variant="ghost" onClick={() => setFlowId("")}>{t("auth.back_to_registration")}</Button>
                <Button type="button" variant="ghost" disabled={countdown > 0} onClick={() => setCaptcha(true)}>
                  {countdown > 0 ? t("auth.resend_code_in", { count: countdown }) : t("auth.resend_code_action")}
                </Button>
              </div>
            </>
          )}
        </SubmitForm>
      ) : (
        <SubmitForm onSubmit={async () => setCaptcha(true)}>
          {(busy) => (
            <>
              <Field label={t("auth.display_name")} value={name} onChange={setName} maxLength={DTO_LIMITS.userNameMax} required />
              <Field label={t("auth.account")} value={account} onChange={setAccount} maxLength={DTO_LIMITS.userAccountMax} autoComplete="username"
                placeholder={t("auth.account_placeholder")} hint={account && !isAccount(account) ? t("auth.invalid_account") : undefined} required />
              <PasswordInput label={t("auth.password")} value={password} onChange={setPassword} autoComplete="new-password" hint={t("auth.password_requirement")}
                invalid={password && !isStrongPassword(password) ? t("auth.invalid_password") : undefined} />
              <AgreeTerms checked={agreed} onChange={setAgreed} />
              <Button type="submit" size="lg" className="w-full rounded-2xl" disabled={busy || !agreed || !name.trim() || !isAccount(account) || !isStrongPassword(password)}>{t("auth.signup")}</Button>
            </>
          )}
        </SubmitForm>
      )}
      <p className="text-center text-sm text-muted-foreground">
        {t("auth.already_have_account")}{" "}
        <Link to={`/login?${new URLSearchParams({ next })}`} className="font-semibold text-primary hover:underline">{t("auth.signin")}</Link>
      </p>
      {captcha && <SliderCaptcha scene="register" account={account} onVerify={(token) => void start(token)} onCancel={() => setCaptcha(false)} />}
    </AuthCard>
  );
}
