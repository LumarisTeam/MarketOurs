import { useState } from "react";
import { Link, Navigate, useNavigate, useSearchParams } from "react-router";
import { useSelector } from "react-redux";
import { useTranslation } from "react-i18next";
import type { RootState } from "@/stores";
import { authService } from "@/services/authService";
import { extractUserMessage, getErrorMessage } from "@/services/errorCodes";
import { schoolPath, safeInternalPath } from "@/multischool/scope";
import { schoolSlug } from "@/multischool/runtime";
import { completeAuth } from "@/lib/authOutcome";
import { useExternalOAuthProviders } from "@/lib/oauthProviders";
import { useCountdown } from "@/hooks/useCountdown";
import { AgreeTerms } from "@/components/auth/AgreeTerms";
import { AuthCard, SubmitForm } from "@/components/auth/AuthCard";
import { PasswordInput } from "@/components/auth/PasswordInput";
import { SliderCaptcha } from "@/components/auth/SliderCaptcha";
import { ErrorNote, Field } from "@/components/school/kit";
import { Button } from "@/components/ui/button";
import { Tabs, TabsList, TabsTrigger } from "@/components/ui/tabs";

export default function LoginPage() {
  const { t } = useTranslation();
  const [query] = useSearchParams();
  const navigate = useNavigate();
  const authenticated = useSelector((state: RootState) => state.auth.isAuthenticated);
  const [mode, setMode] = useState<"password" | "otp">("password");
  const [account, setAccount] = useState("");
  const [password, setPassword] = useState("");
  const [flowId, setFlowId] = useState("");
  const [code, setCode] = useState("");
  const [countdown, setCountdown] = useCountdown();
  const [captcha, setCaptcha] = useState(false);
  const [agreed, setAgreed] = useState(false);
  const [error, setError] = useState(() => {
    const failed = query.get("errorCode") ?? query.get("error");
    return failed ? getErrorMessage(Number(failed), t("auth.error_failed_to_login")) : "";
  });
  const { enabledProviders } = useExternalOAuthProviders();
  const next = safeInternalPath(query.get("next"));

  if (authenticated) return <Navigate to={next} replace />;

  const sendCode = async (captchaToken: string) => {
    setCaptcha(false);
    setError("");
    try {
      setFlowId((await authService.sendLoginCode({ account: account.trim(), captchaToken })).data.flowId);
      setCountdown(60);
    } catch (failure) {
      setError(extractUserMessage(failure, t("auth.error_failed_to_send_code")));
    }
  };

  const login = async () => {
    setError("");
    try {
      const result = mode === "password"
        ? await authService.login({ account: account.trim(), password })
        : await authService.loginByCode({ flowId, account: account.trim(), code: code.trim() });
      completeAuth(result.data, navigate, next);
    } catch (failure) {
      setError(extractUserMessage(failure, t("auth.error_failed_to_login")));
    }
  };

  const external = async (provider: string) => {
    const returnUrl = `${location.origin}${schoolPath(schoolSlug!, "/login-callback")}?${new URLSearchParams({ next })}`;
    try {
      location.assign(await authService.getExternalLoginUrl(provider, returnUrl));
    } catch (failure) {
      setError(extractUserMessage(failure, t("auth.error_failed_to_login")));
    }
  };

  return (
    <AuthCard title={t("auth.welcome_back")} subtitle={t("auth.signin_to_account")}>
      <ErrorNote error={error} />
      <Tabs value={mode} onValueChange={(value) => setMode(value as typeof mode)} className="w-full">
        <TabsList className="w-full rounded-2xl p-1">
          <TabsTrigger value="password">{t("auth.login_mode_password")}</TabsTrigger>
          <TabsTrigger value="otp">{t("auth.login_mode_otp")}</TabsTrigger>
        </TabsList>
      </Tabs>
      <SubmitForm onSubmit={login}>
        {(busy) => (
          <>
            <Field label={t("auth.account")} value={account} onChange={(value) => { setAccount(value); setFlowId(""); }} autoComplete="username" placeholder={t("auth.account_placeholder")} required />
            {mode === "password" ? (
              <>
                <PasswordInput label={t("auth.password")} value={password} onChange={setPassword} autoComplete="current-password" />
                <Link to="/forgot-password" className="block text-right text-xs font-medium text-primary hover:underline">{t("auth.forgot_password")}</Link>
              </>
            ) : (
              <div className="flex items-end gap-3">
                <div className="flex-1"><Field label={t("auth.verification_code")} value={code} onChange={setCode} inputMode="numeric" maxLength={6} required /></div>
                <Button type="button" variant="secondary" className="h-11 rounded-2xl" disabled={!account.trim() || countdown > 0} onClick={() => setCaptcha(true)}>
                  {countdown > 0 ? t("auth.resend_code", { count: countdown }) : t("auth.send_code")}
                </Button>
              </div>
            )}
            <AgreeTerms checked={agreed} onChange={setAgreed} />
            <Button type="submit" size="lg" className="w-full rounded-2xl" disabled={busy || !agreed || (mode === "otp" && !flowId)}>{t("auth.signin")}</Button>
          </>
        )}
      </SubmitForm>
      {enabledProviders.length > 0 && (
        <div className="space-y-3">
          <p className="text-center text-xs text-muted-foreground">{t("auth.or_continue_with")}</p>
          <div className="flex gap-3">
            {enabledProviders.map((provider) => {
              const label = t("auth.login_with", { provider: t(provider.labelKey) });
              return <Button key={provider.id} type="button" variant="outline" className="h-11 flex-1 rounded-2xl" title={label} aria-label={label} onClick={() => external(provider.id)}>{provider.icon}</Button>;
            })}
          </div>
        </div>
      )}
      <p className="text-center text-sm text-muted-foreground">
        {t("auth.dont_have_account")}{" "}
        <Link to={`/register?${new URLSearchParams({ next })}`} className="font-semibold text-primary hover:underline">{t("auth.signup")}</Link>
      </p>
      {captcha && <SliderCaptcha scene="login" account={account} onVerify={(token) => void sendCode(token)} onCancel={() => setCaptcha(false)} />}
    </AuthCard>
  );
}
