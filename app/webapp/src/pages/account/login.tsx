import { useState } from "react";
import { Link, Navigate } from "react-router";
import { useSelector } from "react-redux";
import { useTranslation } from "react-i18next";
import type { RootState } from "@/stores";
import type { TokenDto } from "@/types";
import { startSession } from "@/multischool/runtime";
import { extractUserMessage } from "@/services/errorCodes";
import { AuthCard, SubmitForm } from "@/components/auth/AuthCard";
import { PasswordInput } from "@/components/auth/PasswordInput";
import { ErrorNote, Field } from "@/components/school/kit";
import { Button } from "@/components/ui/button";

/** 账号会话与平台会话的登录页；两者与学校会话分别保存、分别刷新。 */
export function CredentialLogin({ title, subtitle, login }: { title: string; subtitle: string; login: (data: { account: string; password: string }) => Promise<{ data: TokenDto }> }) {
  const { t } = useTranslation();
  const authenticated = useSelector((state: RootState) => state.auth.isAuthenticated);
  const [account, setAccount] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  if (authenticated) return <Navigate to="/" replace />;

  const submit = async () => {
    setError("");
    try {
      startSession((await login({ account: account.trim(), password })).data);
    } catch (failure) {
      setError(extractUserMessage(failure, t("auth.error_failed_to_login")));
    }
  };

  return (
    <AuthCard title={title} subtitle={subtitle}>
      <ErrorNote error={error} />
      <SubmitForm onSubmit={submit}>
        {(busy) => (
          <>
            <Field label={t("auth.account")} value={account} onChange={setAccount} autoComplete="username" required />
            <PasswordInput label={t("auth.password")} value={password} onChange={setPassword} autoComplete="current-password" />
            <Button type="submit" size="lg" className="w-full rounded-2xl" disabled={busy}>{t("auth.signin")}</Button>
          </>
        )}
      </SubmitForm>
      <Link to="/forgot-password" className="block text-center text-sm font-medium text-muted-foreground hover:text-primary">{t("auth.forgot_password")}</Link>
    </AuthCard>
  );
}
