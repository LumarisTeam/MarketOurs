import { useLocation } from "react-router";
import { useTranslation } from "react-i18next";
import { schoolPath } from "@/multischool/scope";
import { SchoolMessage } from "@/components/school/SchoolGate";

export default function BoundElsewherePage() {
  const { t } = useTranslation();
  const school = (useLocation().state as { school?: { slug: string; name: string } } | null)?.school;
  const link = "inline-flex h-9 items-center rounded-xl border border-border px-4 text-sm font-medium hover:bg-muted";
  return (
    <SchoolMessage title={t("school.bound_title")} detail={t("school.bound_detail", { name: school?.name ?? "" })}>
      {school && <a className={link} href={schoolPath(school.slug)}>{t("school.go_to", { name: school.name })}</a>}
      <a className={link} href="/account">{t("school.apply_transfer")}</a>
    </SchoolMessage>
  );
}
