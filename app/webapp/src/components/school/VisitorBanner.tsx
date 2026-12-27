import { useSelector } from "react-redux";
import { Link } from "react-router";
import { useTranslation } from "react-i18next";
import { schoolSlug, sessions } from "@/multischool/runtime";
import { schoolPath } from "@/multischool/scope";
import type { RootState } from "@/stores";

/** 浏览其他学校时始终是游客，不携带原学校的任何身份。 */
export function VisitorBanner() {
  const { t } = useTranslation();
  const authenticated = useSelector((state: RootState) => state.auth.isAuthenticated);
  const name = useSelector((state: RootState) => state.school.info?.name);
  if (authenticated || !name) return null;
  const home = sessions.schools().find((slug) => slug !== schoolSlug);
  return (
    <div className="flex flex-wrap items-center justify-center gap-x-3 gap-y-1 bg-muted/60 px-4 py-2 text-center text-xs text-muted-foreground" data-testid="visitor-banner">
      <span>{t("school.visiting", { name })}</span>
      {home ? <a href={schoolPath(home)} className="font-medium text-primary hover:underline">{t("school.back_home")}</a>
        : <Link to="/login" className="font-medium text-primary hover:underline">{t("nav.login")}</Link>}
    </div>
  );
}
