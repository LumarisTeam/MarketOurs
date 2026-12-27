import { useId } from "react";
import { Link } from "react-router";
import { useTranslation } from "react-i18next";
import { Checkbox } from "@/components/ui/checkbox";

export function AgreeTerms({ checked, onChange }: { checked: boolean; onChange: (value: boolean) => void }) {
  const { t } = useTranslation();
  const id = useId();
  return (
    <div className="flex items-start gap-2">
      <Checkbox id={id} checked={checked} onCheckedChange={onChange} className="mt-0.5" />
      <label htmlFor={id} className="text-xs leading-relaxed text-muted-foreground">
        {t("auth.agree_to_terms_prefix")}{" "}
        <Link to="/terms" target="_blank" className="font-medium text-primary hover:underline">{t("legal.terms")}</Link>{" "}
        {t("auth.and")}{" "}
        <Link to="/privacy" target="_blank" className="font-medium text-primary hover:underline">{t("legal.privacy")}</Link>
      </label>
    </div>
  );
}
