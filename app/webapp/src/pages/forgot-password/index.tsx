import { useState } from "react";
import { Link } from "react-router";
import { useTranslation } from "react-i18next";
import { authService } from "@/services/authService";
import { extractUserMessage } from "@/services/errorCodes";
import { endSession } from "@/services/authSession";
import { isAccount, isStrongPassword } from "@/lib/credentials";
import { useCountdown } from "@/hooks/useCountdown";
import { AuthCard, SubmitForm } from "@/components/auth/AuthCard";
import { PasswordInput } from "@/components/auth/PasswordInput";
import { SliderCaptcha } from "@/components/auth/SliderCaptcha";
import { ErrorNote, Field } from "@/components/school/kit";
import { Button } from "@/components/ui/button";

/** 密码属于平台账号，所有学校共用；重置后各处会话均失效。 */
export default function ForgotPasswordPage() {
  const { t } = useTranslation();
  const [account, setAccount] = useState("");
  const [flowId, setFlowId] = useState("");
  const [code, setCode] = useState("");
  const [password, setPassword] = useState("");
  const [captcha, setCaptcha] = useState(false);
  const [done, setDone] = useState(false);
  const [countdown, setCountdown] = useCountdown();
  const [error, setError] = useState("");

  const send = async (captchaToken: string) => {
    setCaptcha(false);
    setError("");
    try {
      setFlowId((await authService.forgotPassword({ account: account.trim(), captchaToken })).data.flowId);
      setCountdown(60);
    } catch (failure) {
      setError(extractUserMessage(failure));
    }
  };

  const reset = async () => {
    setError("");
    try {
      await authService.resetPassword({ flowId, account: account.trim(), code: code.trim(), newPassword: password });
      endSession();
      setDone(true);
    } catch (failure) {
      setError(extractUserMessage(failure));
    }
  };

  return (
    <AuthCard title={t("auth.forgot_password_title")} subtitle={t("auth.forgot_password_desc")}>
      <ErrorNote error={error} />
      {done ? (
        <p className="rounded-2xl bg-primary/10 p-4 text-sm text-primary">{t("auth.reset_success")}</p>
      ) : flowId ? (
        <SubmitForm onSubmit={reset}>
          {(busy) => (
            <>
              <Field label={t("auth.verification_code")} value={code} onChange={setCode} inputMode="numeric" maxLength={6} required />
              <PasswordInput label={t("auth.new_password")} value={password} onChange={setPassword} autoComplete="new-password" hint={t("auth.password_requirement")}
                invalid={password && !isStrongPassword(password) ? t("auth.invalid_password") : undefined} />
              <Button type="submit" size="lg" className="w-full rounded-2xl" disabled={busy || !isStrongPassword(password)}>{t("auth.reset_password_btn")}</Button>
              <Button type="button" variant="ghost" className="w-full" disabled={countdown > 0} onClick={() => setCaptcha(true)}>
                {countdown > 0 ? t("auth.resend_code", { count: countdown }) : t("auth.resend_code_action")}
              </Button>
            </>
          )}
        </SubmitForm>
      ) : (
        <SubmitForm onSubmit={async () => setCaptcha(true)}>
          {(busy) => (
            <>
              <Field label={t("auth.account")} value={account} onChange={setAccount} autoComplete="username" placeholder={t("auth.account_placeholder")} required />
              <Button type="submit" size="lg" className="w-full rounded-2xl" disabled={busy || !isAccount(account)}>{t("auth.send_code")}</Button>
            </>
          )}
        </SubmitForm>
      )}
      <Link to="/login" className="block text-center text-sm font-medium text-muted-foreground hover:text-primary">{t("auth.back_to_login")}</Link>
      {captcha && <SliderCaptcha scene="password_reset" account={account} onVerify={(token) => void send(token)} onCancel={() => setCaptcha(false)} />}
    </AuthCard>
  );
}
