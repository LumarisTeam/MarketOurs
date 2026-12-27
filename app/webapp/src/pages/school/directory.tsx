import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Search } from "lucide-react";
import { schoolPath } from "@/multischool/scope";
import { sessions } from "@/multischool/runtime";
import { schoolService } from "@/services/schoolService";
import { useLoad } from "@/hooks/useLoad";
import { Badge, Empty, ErrorNote, Loading } from "@/components/school/kit";
import { Input } from "@/components/ui/input";

export default function SchoolDirectoryPage() {
  const { t } = useTranslation();
  const { data, error, loading, reload } = useLoad("schools", schoolService.directory);
  const [keyword, setKeyword] = useState("");
  const mine = sessions.schools();
  const text = keyword.trim().toLowerCase();
  const schools = (data ?? []).filter((s) => !text || [s.name, s.slug, s.region].some((v) => v?.toLowerCase().includes(text)));

  return (
    <div className="space-y-6">
      <header className="space-y-2">
        <h1 className="text-3xl font-semibold tracking-tight">{t("school.directory_title")}</h1>
        <p className="text-muted-foreground">{t("school.directory_desc")}</p>
      </header>
      <div className="relative">
        <Search className="absolute left-3 top-1/2 -translate-y-1/2 text-muted-foreground" size={16} />
        <Input value={keyword} onChange={(e) => setKeyword(e.target.value)} aria-label={t("school.search")} placeholder={t("school.search")} className="h-11 rounded-2xl pl-9" />
      </div>
      <ErrorNote error={error} onRetry={reload} />
      {loading && <Loading />}
      {data && schools.length === 0 && <Empty>{t("school.none")}</Empty>}
      <ul className="grid gap-4 sm:grid-cols-2">
        {schools.map((school) => (
          <li key={school.slug}>
            <a href={schoolPath(school.slug)} className="block h-full space-y-3 rounded-3xl border border-border/50 bg-card p-5 transition-colors hover:border-primary/40">
              <div className="flex items-start justify-between gap-2">
                <div>
                  <h2 className="font-semibold">{school.name}</h2>
                  {school.region && <p className="text-xs text-muted-foreground">{school.region}</p>}
                </div>
                {mine.includes(school.slug) && <Badge tone="good">{t("school.signed_in")}</Badge>}
              </div>
              {school.description && <p className="line-clamp-2 text-sm text-muted-foreground">{school.description}</p>}
              <div className="flex flex-wrap gap-2">
                <Badge>{t(`school.read_policy.${school.readPolicy}`)}</Badge>
                <Badge>{t(`school.join_short.${school.joinPolicy}`)}</Badge>
              </div>
            </a>
          </li>
        ))}
      </ul>
      <a href="/account" className="inline-block text-sm font-medium text-primary hover:underline">{t("school.account_area")}</a>
    </div>
  );
}
