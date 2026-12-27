import { useEffect, type ReactNode } from "react";
import { useDispatch, useSelector } from "react-redux";
import { Navigate, useLocation } from "react-router";
import { useTranslation } from "react-i18next";
import { LEGACY_SLUG } from "@/multischool/scope";
import { rememberBrowsing, schoolSlug } from "@/multischool/runtime";
import { getErrorMessage } from "@/services/errorCodes";
import type { SchoolInfo } from "@/services/schoolService";
import type { AppDispatch, RootState } from "@/stores";
import { loadSchool } from "@/stores/schoolSlice";
import { Button } from "@/components/ui/button";
import { Loading } from "./kit";

export function SchoolMessage({ title, detail, children }: { title: string; detail?: string; children?: ReactNode }) {
  return (
    <div className="mx-auto max-w-md space-y-4 py-16 text-center">
      <h1 className="text-2xl font-semibold">{title}</h1>
      {detail && <p className="text-muted-foreground">{detail}</p>}
      <div className="flex flex-wrap justify-center gap-3">{children}</div>
    </div>
  );
}

const linkClass = "inline-flex h-9 items-center rounded-xl border border-border px-4 text-sm font-medium hover:bg-muted";

export function DirectoryLink() {
  const { t } = useTranslation();
  return <a href="/schools" className={linkClass}>{t("school.choose")}</a>;
}

/** 学校的状态与功能以 /info 为准；未取得前不显示任何校内页面。 */
export function SchoolGate({ children }: { children: ReactNode }) {
  const { t } = useTranslation();
  const dispatch = useDispatch<AppDispatch>();
  const { info, errorCode } = useSelector((state: RootState) => state.school);

  useEffect(() => {
    const load = () => void dispatch(loadSchool());
    load();
    addEventListener("online", load);
    return () => removeEventListener("online", load);
  }, [dispatch]);

  useEffect(() => {
    if (info || errorCode === 5100) rememberBrowsing(!!info);
    if (info) document.title = `${info.name} · ${t("common.site_name")}`;
  }, [info, errorCode, t]);

  if (info) return <>{children}</>;
  if (!errorCode) return <Loading />;
  return (
    <SchoolMessage title={getErrorMessage(errorCode)} detail={errorCode === 5101 ? t("school.suspended_hint") : undefined}>
      {errorCode === 5101 && <a href="/account" className={linkClass}>{t("school.account_area")}</a>}
      {errorCode !== 5100 && <Button onClick={() => void dispatch(loadSchool())}>{t("school.retry")}</Button>}
      <DirectoryLink />
    </SchoolMessage>
  );
}

/** 需要本校成员身份的页面；登录后返回原页面。 */
export function RequireMember({ children }: { children: ReactNode }) {
  const authenticated = useSelector((state: RootState) => state.auth.isAuthenticated);
  const location = useLocation();
  if (authenticated) return <>{children}</>;
  return <Navigate to={`/login?${new URLSearchParams({ next: location.pathname + location.search })}`} replace />;
}

/** 仅成员可见的学校，游客只能看到说明与登录入口。 */
export function ReadableContent({ children }: { children: ReactNode }) {
  const membersOnly = useSelector((state: RootState) => state.school.info?.readPolicy !== "Public");
  return membersOnly ? <RequireMember>{children}</RequireMember> : <>{children}</>;
}

export function RequireFeature({ feature, children }: { feature: keyof SchoolInfo["features"]; children: ReactNode }) {
  const { t } = useTranslation();
  const enabled = useSelector((state: RootState) => state.school.info?.features[feature]);
  if (!enabled) return <SchoolMessage title={getErrorMessage(5111)}><a href={`/s/${schoolSlug}/`} className={linkClass}>{t("nav.home")}</a></SchoolMessage>;
  // 教师评价只有西建大对游客开放。
  if (feature === "teacherReviews" && schoolSlug !== LEGACY_SLUG) return <RequireMember>{children}</RequireMember>;
  return <>{children}</>;
}
