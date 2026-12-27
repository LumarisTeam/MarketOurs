import { useId, useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { AlertCircle, Loader2 } from "lucide-react";
import { extractUserMessage } from "@/services/errorCodes";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";

export function Panel({ title, description, actions, children }: { title?: string; description?: string; actions?: ReactNode; children?: ReactNode }) {
  return (
    <section className="space-y-4 rounded-3xl border border-border/50 bg-card p-6">
      {(title || actions) && (
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            {title && <h2 className="text-lg font-semibold">{title}</h2>}
            {description && <p className="mt-1 text-sm text-muted-foreground">{description}</p>}
          </div>
          {actions}
        </div>
      )}
      {children}
    </section>
  );
}

export function ErrorNote({ error, onRetry }: { error: unknown; onRetry?: () => void }) {
  const { t } = useTranslation();
  if (!error) return null;
  return (
    <div role="alert" className="flex items-center justify-between gap-3 rounded-2xl border border-destructive/30 bg-destructive/10 px-4 py-3 text-sm text-destructive">
      <span className="flex items-center gap-2"><AlertCircle size={16} />{typeof error === "string" ? error : extractUserMessage(error)}</span>
      {onRetry && <Button type="button" variant="outline" size="sm" onClick={onRetry}>{t("school.retry")}</Button>}
    </div>
  );
}

export function Loading() {
  return <div className="flex justify-center py-12" role="status"><Loader2 className="animate-spin text-muted-foreground" size={28} /></div>;
}

export function Empty({ children }: { children: ReactNode }) {
  return <p className="py-8 text-center text-sm text-muted-foreground">{children}</p>;
}

export function Badge({ tone = "muted", children }: { tone?: "muted" | "good" | "warn" | "bad"; children: ReactNode }) {
  const tones = {
    muted: "bg-muted text-muted-foreground", good: "bg-emerald-500/10 text-emerald-600",
    warn: "bg-amber-500/10 text-amber-600", bad: "bg-destructive/10 text-destructive",
  };
  return <span className={`inline-flex w-fit rounded-full px-2.5 py-1 text-xs font-semibold ${tones[tone]}`}>{children}</span>;
}

type FieldProps = Omit<React.ComponentProps<"input">, "onChange" | "value"> & { label: string; value: string; onChange: (value: string) => void; hint?: string };

export function Field({ label, value, onChange, hint, ...props }: FieldProps) {
  const id = useId();
  return (
    <div className="space-y-1.5">
      <label htmlFor={id} className="text-sm font-medium">{label}</label>
      <Input {...props} id={id} value={value} onChange={(e) => onChange(e.target.value)} className="h-11 rounded-2xl" />
      {hint && <p className="text-xs text-muted-foreground">{hint}</p>}
    </div>
  );
}

export function TextField({ label, value, onChange, maxLength, required }: { label: string; value: string; onChange: (value: string) => void; maxLength?: number; required?: boolean }) {
  const id = useId();
  return (
    <div className="space-y-1.5">
      <label htmlFor={id} className="text-sm font-medium">{label}</label>
      <textarea id={id} value={value} maxLength={maxLength} required={required} onChange={(e) => onChange(e.target.value)} rows={3}
        className="w-full rounded-2xl border border-input bg-transparent px-3 py-2 text-sm outline-none focus:ring-2 focus:ring-primary/20" />
    </div>
  );
}

export function SelectField<T extends string>({ label, value, onChange, options, disabled }: { label: string; value: T; onChange: (value: T) => void; options: readonly (readonly [T, string])[]; disabled?: boolean }) {
  const id = useId();
  return (
    <div className="space-y-1.5">
      <label htmlFor={id} className="text-sm font-medium">{label}</label>
      <select id={id} value={value} disabled={disabled} onChange={(e) => onChange(e.target.value as T)} className="h-11 w-full rounded-2xl border border-input bg-background px-3 text-sm">
        {options.map(([key, text]) => <option key={key} value={key}>{text}</option>)}
      </select>
    </div>
  );
}

export function CheckField({ label, checked, onChange }: { label: string; checked: boolean; onChange: (value: boolean) => void }) {
  return (
    <label className="flex items-start gap-2 text-sm">
      <input type="checkbox" checked={checked} onChange={(e) => onChange(e.target.checked)} className="mt-1" />{label}
    </label>
  );
}

/** 需要确认的操作。失败时保留对话框与已填内容，便于按提示重试。 */
export function ActionDialog({ trigger, title, description, confirmLabel, danger, reason = true, disabled, children, onConfirm }: {
  trigger: string; title: string; description?: string; confirmLabel?: string; danger?: boolean; reason?: boolean | "optional"; disabled?: boolean;
  children?: ReactNode; onConfirm: (reason: string) => Promise<unknown>;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);

  const confirm = async () => {
    setBusy(true);
    setError(null);
    try {
      await onConfirm(text.trim());
      setOpen(false);
      setText("");
    } catch (failure) {
      setError(failure);
    }
    setBusy(false);
  };

  return (
    <>
      <Button type="button" size="sm" variant={danger ? "destructive" : "outline"} disabled={disabled} onClick={() => setOpen(true)}>{trigger}</Button>
      <Dialog open={open} onOpenChange={(next) => { if (!busy) { setOpen(next); setError(null); } }}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{title}</DialogTitle>
            <DialogDescription>{description}</DialogDescription>
          </DialogHeader>
          <div className="space-y-4">
            {children}
            {reason && <TextField label={t(reason === "optional" ? "school.reason_optional" : "school.reason")} value={text} onChange={setText} maxLength={512} required={reason === true} />}
            <ErrorNote error={error} />
          </div>
          <DialogFooter>
            <Button type="button" variant="outline" disabled={busy} onClick={() => setOpen(false)}>{t("school.cancel")}</Button>
            <Button type="button" variant={danger ? "destructive" : "default"} disabled={busy || (reason === true && !text.trim())} onClick={() => void confirm()}>
              {busy ? t("school.processing") : confirmLabel ?? t("school.confirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  );
}

export function Pager({ page, hasNext, onChange }: { page: number; hasNext: boolean; onChange: (page: number) => void }) {
  const { t } = useTranslation();
  return (
    <div className="flex items-center justify-end gap-2 text-sm">
      <Button type="button" variant="outline" size="sm" disabled={page <= 1} onClick={() => onChange(page - 1)}>{t("school.previous")}</Button>
      <span className="text-muted-foreground">{t("school.page", { page })}</span>
      <Button type="button" variant="outline" size="sm" disabled={!hasNext} onClick={() => onChange(page + 1)}>{t("school.next")}</Button>
    </div>
  );
}
