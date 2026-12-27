import { useEffect } from "react";
import { useNavigate, useSearchParams } from "react-router";
import { schoolSlug } from "@/multischool/runtime";
import { safeInternalPath } from "@/multischool/scope";
import { authService } from "@/services/authService";
import { errorCodeOf } from "@/services/errorCodes";
import type { AuthOutcome } from "@/services/schoolService";
import { completeAuth } from "@/lib/authOutcome";
import { Loading } from "@/components/school/kit";

/** 兑换码只能使用一次；页面重复挂载时共用同一次兑换。 */
let exchange: { code: string; result: Promise<{ data: AuthOutcome }> } | null = null;

export default function LoginCallbackPage() {
  const [query] = useSearchParams();
  const navigate = useNavigate();

  useEffect(() => {
    const next = safeInternalPath(query.get("next"));
    const code = query.get("authCode");
    const fail = (errorCode: number) => navigate(`/login?${new URLSearchParams({ next, errorCode: String(errorCode || 2006) })}`, { replace: true });
    // 令牌从不接受自地址栏；学校不一致时不兑换。
    if (query.has("error") || !code || query.get("school") !== schoolSlug) {
      fail(Number(query.get("errorCode")));
      return;
    }
    if (exchange?.code !== code) exchange = { code, result: authService.exchange(code) };
    let active = true;
    exchange.result.then(
      (outcome) => { if (active) completeAuth(outcome.data, navigate, next); },
      (error: unknown) => { if (active) fail(errorCodeOf(error)); },
    );
    return () => { active = false; };
  }, [query, navigate]);

  return <Loading />;
}
