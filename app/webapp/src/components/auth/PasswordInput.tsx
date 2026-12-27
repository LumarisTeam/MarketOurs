import { useId } from "react";
import { Lock } from "lucide-react";
import { useTranslation } from "react-i18next";
import { PasswordField } from "./PasswordField";

export function PasswordInput({ label, value, onChange, autoComplete, invalid, hint }: { label: string; value: string; onChange: (value: string) => void; autoComplete: string; invalid?: string; hint?: string }) {
  const { t } = useTranslation();
  const id = useId();
  return (
    <div className="space-y-1.5">
      <label htmlFor={id} className="text-sm font-medium">{label}</label>
      <PasswordField id={id} icon={<Lock size={16} />} value={value} onChange={(e) => onChange(e.target.value)} autoComplete={autoComplete} required
        placeholder={t("auth.password_placeholder")} className="h-11 w-full rounded-2xl border border-input bg-transparent pl-10 pr-12 text-sm outline-none focus:ring-2 focus:ring-primary/20" />
      {invalid && <p className="text-xs text-destructive">{invalid}</p>}
      {hint && <p className="text-xs text-muted-foreground">{hint}</p>}
    </div>
  );
}
