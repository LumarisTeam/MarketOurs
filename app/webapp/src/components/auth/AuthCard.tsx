import { useState, type ReactNode } from "react";
import { useSelector } from "react-redux";
import type { RootState } from "@/stores";

export function AuthCard({ title, subtitle, children }: { title: string; subtitle?: string; children: ReactNode }) {
  const school = useSelector((state: RootState) => state.school.info?.name);
  return (
    <div className="mx-auto max-w-md px-4 py-8 sm:py-12">
      <div className="glass-card space-y-6 rounded-3xl p-6 sm:p-8">
        <div className="space-y-2 text-center">
          {school && <p className="text-sm font-medium text-primary">{school}</p>}
          <h1 className="text-2xl font-semibold tracking-tight sm:text-3xl">{title}</h1>
          {subtitle && <p className="text-sm text-muted-foreground">{subtitle}</p>}
        </div>
        {children}
      </div>
    </div>
  );
}

/** 表单提交状态。 */
export function SubmitForm({ onSubmit, children, className = "space-y-4" }: { onSubmit: () => Promise<void>; children: (busy: boolean) => ReactNode; className?: string }) {
  const [busy, setBusy] = useState(false);
  return (
    <form className={className} onSubmit={async (event) => {
      event.preventDefault();
      if (busy) return;
      setBusy(true);
      await onSubmit();
      setBusy(false);
    }}>
      {children(busy)}
    </form>
  );
}
