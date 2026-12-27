import { Link, useLocation } from "react-router"
import {
  LayoutDashboard, Users, FileText, Home,
  Ticket, Ban, MessageSquare, Tags, Flag, GraduationCap
} from "lucide-react"
import { useSelector } from "react-redux"
import { useTranslation } from "react-i18next"
import type { RootState } from "@/stores"
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarGroup,
  SidebarGroupContent,
  SidebarHeader,
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  SidebarRail,
  useSidebar,
} from "@/components/ui/sidebar"

export function AdminSidebar() {
  const { t } = useTranslation()
  const { state } = useSidebar()
  const location = useLocation()

  const isAdmin = useSelector((root: RootState) => root.auth.user?.role === "Admin")
  const reviews = useSelector((root: RootState) => root.school.info?.features.teacherReviews)

  const navItems = [
    ...(isAdmin ? [
      { name: t("admin.sidebar.dashboard"), href: "/admin", icon: LayoutDashboard },
      { name: t("school.members"), href: "/admin/users", icon: Users },
      { name: t("school.invitations"), href: "/admin/invitations", icon: Ticket },
    ] : []),
    { name: t("admin.sidebar.posts"), href: "/admin/posts", icon: FileText },
    { name: t("admin.sidebar.comments"), href: "/admin/comments", icon: MessageSquare },
    ...(reviews ? [{ name: t("admin.sidebar.teacher_comments"), href: "/admin/teacher-comments", icon: GraduationCap }] : []),
    { name: t("school.reports"), href: "/admin/reports", icon: Flag },
    { name: t("school.words"), href: "/admin/words", icon: Ban },
    ...(isAdmin ? [{ name: t("admin.sidebar.tags"), href: "/admin/tags", icon: Tags }] : []),
  ]

  const isActiveRoute = (href: string) => {
    if (href === "/admin") return location.pathname === "/admin"
    return location.pathname.startsWith(href)
  }

  return (
    <Sidebar collapsible="icon" variant="sidebar">
      {/* Logo Header */}
      <SidebarHeader>
        <div className="flex items-center gap-2.5">
          <div className="flex h-8 w-8 shrink-0 items-center justify-center rounded-xl bg-primary shadow-sm">
            <span className="text-sm font-bold text-primary-foreground">A</span>
          </div>
          {state === "expanded" && (
            <span className="font-semibold text-foreground tracking-tight">
              {t("admin.panel")}
            </span>
          )}
        </div>
      </SidebarHeader>

      {/* Nav Items */}
      <SidebarContent>
        <SidebarGroup>
          <SidebarGroupContent>
            <SidebarMenu>
              {navItems.map((item) => (
                <SidebarMenuItem key={item.href}>
                  <SidebarMenuButton
                    render={<Link to={item.href} />}
                    isActive={isActiveRoute(item.href)}
                    tooltip={item.name}
                  >
                    <item.icon />
                    <span>{item.name}</span>
                  </SidebarMenuButton>
                </SidebarMenuItem>
              ))}
            </SidebarMenu>
          </SidebarGroupContent>
        </SidebarGroup>
      </SidebarContent>

      {/* Footer */}
      <SidebarFooter>
        <SidebarMenu>
          <SidebarMenuItem>
            <SidebarMenuButton
              render={<Link to="/" />}
              tooltip={t("admin.sidebar.back_to_site")}
            >
              <Home />
              <span>{t("admin.sidebar.back_to_site")}</span>
            </SidebarMenuButton>
          </SidebarMenuItem>
        </SidebarMenu>
      </SidebarFooter>

      <SidebarRail />
    </Sidebar>
  )
}
