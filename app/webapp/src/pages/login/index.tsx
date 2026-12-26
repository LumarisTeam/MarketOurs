import { useState, useEffect } from "react";
import { useNavigate, Link } from "react-router";
import { useDispatch } from "react-redux";
import { useTranslation } from "react-i18next";
import { authService } from "@/services/authService";
import { writeAuthSession } from "@/services/authSession";
import { setCredentials } from "@/stores/authSlice";
import { toast } from "@/lib/toast";
import { useExternalOAuthProviders } from "@/lib/oauthProviders";
import { Mail, Lock, Loader2, ArrowRight, ShieldCheck } from "lucide-react";
import { PasswordField } from "@/components/auth/PasswordField";
import { SliderCaptcha } from "@/components/auth/SliderCaptcha";
import { Checkbox } from "@/components/ui/checkbox";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Tabs, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { Separator } from "@/components/ui/separator";

export default function LoginPage() {
  const { t } = useTranslation();
  const [loginMode, setLoginMode] = useState<"password" | "otp">("password");
  const [account, setAccount] = useState("");
  const [password, setPassword] = useState("");
  const [otpCode, setOtpCode] = useState("");
  const [countdown, setCountdown] = useState(0);
  const [isLoading, setIsLoading] = useState(false);
  const [isSendingCode, setIsSendingCode] = useState(false);
  const [error, setError] = useState("");
  const [showCaptcha, setShowCaptcha] = useState(false);
  const [agreedToTerms, setAgreedToTerms] = useState(false);
  const { enabledProviders } = useExternalOAuthProviders();

  const navigate = useNavigate();
  const dispatch = useDispatch();

  useEffect(() => {
    let timer: ReturnType<typeof setInterval>;
    if (countdown > 0) {
      timer = setInterval(() => setCountdown((prev) => prev - 1), 1000);
    }
    return () => clearInterval(timer);
  }, [countdown]);

  const handleSendCode = async () => {
    if (!account) {
      setError(t("auth.invalid_account"));
      return;
    }
    setShowCaptcha(true);
  };

  const handleCaptchaVerified = async (captchaToken: string) => {
    setShowCaptcha(false);
    setIsSendingCode(true);
    setError("");
    try {
      await authService.sendLoginCode({ account, captchaToken });
      setCountdown(60);
    } catch (err: any) {
      setError(err.message || t("auth.error_failed_to_send_code"));
    } finally {
      setIsSendingCode(false);
    }
  };

  const handleLogin = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!agreedToTerms) {
      toast.error(t("auth.must_agree_terms"));
      return;
    }
    setIsLoading(true);
    setError("");

    try {
      const response = loginMode === "password"
        ? await authService.login({ account, password, deviceType: "Web" })
        : await authService.loginByCode({ account, code: otpCode, deviceType: "Web" });

      if (response.data) {
        writeAuthSession({
          accessToken: response.data.accessToken,
          refreshToken: response.data.refreshToken,
        });
        const userInfo = await authService.getInfo();
        dispatch(setCredentials({
          user: userInfo.data,
          accessToken: response.data.accessToken,
          refreshToken: response.data.refreshToken,
        }));
        toast.success(t("auth.login_success"));
        navigate("/");
      }
    } catch (err: any) {
      setError(err.message || (loginMode === "password"
        ? t("auth.error_failed_to_login")
        : t("auth.error_invalid_otp")));
    } finally {
      setIsLoading(false);
    }
  };

  const handleThirdPartyLogin = (provider: string) => {
    const returnUrl = window.location.origin + "/login-callback";
    window.location.href = authService.getExternalLoginUrl(provider, returnUrl);
  };

  return (
    <div className="mx-auto max-w-md py-8 sm:py-12 px-4">
      <div className="glass-card rounded-3xl p-6 sm:p-8 space-y-7 animate-in fade-in zoom-in-95 duration-500">
        {/* Header */}
        <div className="text-center space-y-2">
          <div className="mx-auto mb-4 flex h-12 w-12 items-center justify-center rounded-2xl bg-primary shadow-md shadow-primary/20">
            <span className="text-xl font-bold text-primary-foreground">M</span>
          </div>
          <h1 className="text-2xl font-semibold tracking-tight sm:text-3xl">
            {t("auth.welcome_back")}
          </h1>
          <p className="text-sm text-muted-foreground">{t("auth.signin_to_account")}</p>
        </div>

        {/* Error */}
        {error && (
          <div className="rounded-2xl bg-destructive/10 p-4 text-sm font-medium text-destructive animate-in fade-in zoom-in-95 duration-300">
            {error}
          </div>
        )}

        {/* Login Mode Tabs */}
        <Tabs
          value={loginMode}
          onValueChange={(v) => setLoginMode(v as "password" | "otp")}
          className="w-full"
        >
          <TabsList className="w-full rounded-2xl p-1">
            <TabsTrigger value="password" className="flex-1 rounded-xl text-sm font-medium">
              {t("auth.login_mode_password")}
            </TabsTrigger>
            <TabsTrigger value="otp" className="flex-1 rounded-xl text-sm font-medium">
              {t("auth.login_mode_otp")}
            </TabsTrigger>
          </TabsList>
        </Tabs>

        <form onSubmit={handleLogin} className="space-y-5">
          <div className="space-y-4">
            {/* Account */}
            <div className="space-y-1.5">
              <label className="text-sm font-medium ml-1">{t("auth.account")}</label>
              <div className="relative">
                <Mail className="absolute left-3.5 top-1/2 -translate-y-1/2 text-muted-foreground pointer-events-none" size={16} />
                <Input
                  type="text"
                  placeholder={t("auth.account_placeholder")}
                  value={account}
                  onChange={(e) => setAccount(e.target.value)}
                  className="h-11 rounded-2xl pl-10"
                  required
                />
              </div>
            </div>

            {loginMode === "password" ? (
              <div className="space-y-1.5 animate-in fade-in slide-in-from-top-2 duration-300">
                <div className="flex justify-between items-center ml-1">
                  <label className="text-sm font-medium">{t("auth.password")}</label>
                  <Link to="/forgot-password" className="text-xs font-medium text-primary hover:underline">
                    {t("auth.forgot_password")}
                  </Link>
                </div>
                <PasswordField
                  icon={<Lock size={16} />}
                  placeholder={t("auth.password_placeholder")}
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  className="h-11 rounded-2xl pl-10 bg-transparent"
                  required
                />
              </div>
            ) : (
              <div className="space-y-1.5 animate-in fade-in slide-in-from-top-2 duration-300">
                <label className="text-sm font-medium ml-1">{t("auth.verification_code")}</label>
                <div className="flex gap-3">
                  <div className="relative flex-1">
                    <ShieldCheck className="absolute left-3.5 top-1/2 -translate-y-1/2 text-muted-foreground pointer-events-none" size={16} />
                    <Input
                      type="text"
                      maxLength={6}
                      placeholder={t("auth.verification_code_placeholder")}
                      value={otpCode}
                      onChange={(e) => setOtpCode(e.target.value)}
                      className="h-11 rounded-2xl pl-10"
                      required
                    />
                  </div>
                  <Button
                    type="button"
                    variant="secondary"
                    size="sm"
                    disabled={countdown > 0 || isSendingCode}
                    onClick={handleSendCode}
                    className="h-11 rounded-2xl whitespace-nowrap min-w-[110px] font-medium"
                  >
                    {isSendingCode ? (
                      <Loader2 className="animate-spin" size={16} />
                    ) : countdown > 0 ? (
                      t("auth.resend_code", { count: countdown })
                    ) : (
                      t("auth.send_code")
                    )}
                  </Button>
                </div>
              </div>
            )}
          </div>

          {/* Agreement checkbox */}
          <div className="flex items-start gap-2">
            <Checkbox
              id="terms-login"
              checked={agreedToTerms}
              onCheckedChange={setAgreedToTerms}
              className="mt-0.5"
            />
            <label htmlFor="terms-login" className="text-xs text-muted-foreground leading-relaxed">
              {t("auth.agree_to_terms_prefix")}{" "}
              <Link to="/terms" target="_blank" className="font-medium text-primary hover:underline">
                {t("legal.terms")}
              </Link>{" "}
              {t("auth.and")}{" "}
              <Link to="/privacy" target="_blank" className="font-medium text-primary hover:underline">
                {t("legal.privacy")}
              </Link>
            </label>
          </div>

          <Button
            type="submit"
            disabled={isLoading || !agreedToTerms}
            size="lg"
            className="w-full rounded-2xl font-semibold shadow-md shadow-primary/20 gap-2"
          >
            {isLoading ? (
              <Loader2 className="animate-spin" size={18} />
            ) : (
              <>
                {t("auth.signin")} <ArrowRight size={18} />
              </>
            )}
          </Button>
        </form>

        {/* Third-party login */}
        {enabledProviders.length > 0 && (
          <div className="space-y-5">
            <div className="relative">
              <Separator />
              <span className="absolute left-1/2 top-1/2 -translate-x-1/2 -translate-y-1/2 bg-card px-4 text-xs font-medium text-muted-foreground uppercase tracking-wider">
                {t("auth.or_continue_with")}
              </span>
            </div>

            <div className="flex items-center gap-3">
              {enabledProviders.map((provider) => {
                const label = t(provider.labelKey);
                return (
                  <Button
                    key={provider.id}
                    type="button"
                    variant="outline"
                    onClick={() => handleThirdPartyLogin(provider.id)}
                    className="h-11 flex-1 rounded-2xl hover:bg-muted transition-all gap-2"
                    title={t("auth.login_with", { provider: label })}
                    aria-label={t("auth.login_with", { provider: label })}
                  >
                    {provider.icon}
                    {enabledProviders.length <= 2 && (
                      <span className="text-sm font-medium">{label}</span>
                    )}
                  </Button>
                );
              })}
            </div>
          </div>
        )}

        {/* Sign up link */}
        <div className="text-center">
          <p className="text-sm text-muted-foreground">
            {t("auth.dont_have_account")}{" "}
            <Link to="/register" className="font-semibold text-primary hover:underline">
              {t("auth.signup")}
            </Link>
          </p>
        </div>
      </div>

      {showCaptcha && (
        <SliderCaptcha
          scene="login"
          account={account}
          onVerify={handleCaptchaVerified}
          onCancel={() => setShowCaptcha(false)}
        />
      )}
    </div>
  );
}
