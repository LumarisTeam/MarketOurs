import { Link, NavLink, Navigate, Outlet } from "react-router";
import { useSelector } from "react-redux";
import { endSession } from "@/services/authSession";
import { errorCodeOf } from "@/services/errorCodes";
import { platformService } from "@/services/platformService";
import type { RootState } from "@/stores";
import { useLoad } from "@/hooks/useLoad";
import { SchoolMessage } from "@/components/school/SchoolGate";
import { ErrorNote, Loading } from "@/components/school/kit";
import { Button } from "@/components/ui/button";

const adminPages = [["/", "学校"], ["/transfers", "转校审批"], ["/appeals", "申诉"], ["/accounts", "账号处置"], ["/logs", "系统日志"], ["/blacklist", "IP 黑名单"]] as const;

/** 平台后台只使用平台会话；学校管理员的会话不会被带到这里。审计员只能看到审计。 */
export function PlatformShell() {
  const authenticated = useSelector((state: RootState) => state.auth.isAuthenticated);
  const probe = useLoad(authenticated ? "role" : null, () => platformService.schools(1, 1));
  if (!authenticated) return <Navigate to="/login" replace />;
  if (probe.loading) return <Loading />;
  const auditorOnly = probe.error !== null && errorCodeOf(probe.error) === 2100;
  if (probe.error && !auditorOnly) return <div className="mx-auto max-w-xl p-8"><ErrorNote error={probe.error} onRetry={probe.reload} /></div>;
  const pages = [...(auditorOnly ? [] : adminPages), ["/audit", "审计"] as const];

  return (
    <div className="min-h-screen bg-background">
      <header className="sticky top-0 z-40 border-b border-border/40 bg-background/90 backdrop-blur">
        <div className="mx-auto flex max-w-6xl flex-wrap items-center gap-x-6 gap-y-2 px-4 py-3">
          <Link to="/" className="font-semibold">平台管理</Link>
          <nav className="flex flex-1 flex-wrap gap-1 text-sm" aria-label="平台菜单">
            {pages.map(([href, name]) => (
              <NavLink key={href} to={href} end={href === "/"} className={({ isActive }) => `rounded-xl px-3 py-1.5 ${isActive ? "bg-muted font-medium" : "text-muted-foreground hover:bg-muted/60"}`}>{name}</NavLink>
            ))}
          </nav>
          <Button size="sm" variant="outline" onClick={endSession}>退出</Button>
        </div>
      </header>
      <main className="mx-auto max-w-6xl px-4 py-8"><Outlet context={{ auditorOnly }} /></main>
    </div>
  );
}

export function PlatformForbidden() {
  return <SchoolMessage title="权限不足" detail="当前平台账号只能查看审计记录。" />;
}
