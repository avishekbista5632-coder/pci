"use client";

import React, { useEffect, useState } from "react";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import {
  AppBar,
  Box,
  CircularProgress,
  Divider,
  Drawer,
  FormControl,
  IconButton,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  MenuItem,
  Select,
  Toolbar,
  Typography,
  Button,
  Chip,
} from "@mui/material";
import DashboardIcon from "@mui/icons-material/Dashboard";
import FolderCopyIcon from "@mui/icons-material/FolderCopy";
import DescriptionIcon from "@mui/icons-material/Description";
import FactCheckIcon from "@mui/icons-material/FactCheck";
import VerifiedUserIcon from "@mui/icons-material/VerifiedUser";
import EventNoteIcon from "@mui/icons-material/EventNote";
import AssessmentIcon from "@mui/icons-material/Assessment";
import GroupIcon from "@mui/icons-material/Group";
import SettingsIcon from "@mui/icons-material/Settings";
import MenuIcon from "@mui/icons-material/Menu";
import LogoutIcon from "@mui/icons-material/Logout";
import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/lib/auth-context";
import { apiFetch } from "@/lib/api";
import type { Project } from "@/types/pci";

const DRAWER_WIDTH = 256;

export function AppShell({ children }: { children: React.ReactNode }) {
  const { user, activeOrg, loading, locale, setLocale, t, setActiveOrgId, logout } = useAuth();
  const pathname = usePathname();
  const router = useRouter();
  const [mobileOpen, setMobileOpen] = useState(false);

  const projectMatch = pathname.match(/^\/projects\/([0-9a-fA-F-]{36})/);
  const routeProjectId = projectMatch?.[1];

  const { data: projects = [] } = useQuery({
    queryKey: ["projects", activeOrg?.organizationId],
    queryFn: () => apiFetch<Project[]>(`/api/v1/orgs/${activeOrg!.organizationId}/projects`),
    enabled: Boolean(user && activeOrg),
  });

  const activeProjectId = routeProjectId || projects[0]?.id;

  useEffect(() => {
    if (!loading && !user) {
      router.replace("/login");
    } else if (!loading && user && user.organizations.length === 0 && pathname !== "/org-setup") {
      router.replace("/org-setup");
    }
  }, [loading, user, pathname, router]);

  if (loading || !user) {
    return (
      <Box sx={{ display: "flex", minHeight: "100vh", alignItems: "center", justifyContent: "center" }}>
        <CircularProgress />
      </Box>
    );
  }

  const navItems = [
    { key: "dashboard", label: t("nav.dashboard"), href: "/", icon: <DashboardIcon fontSize="small" /> },
    { key: "projects", label: t("nav.projects"), href: "/projects", icon: <FolderCopyIcon fontSize="small" /> },
    {
      key: "documents",
      label: t("nav.documents"),
      href: activeProjectId ? `/projects/${activeProjectId}/documents` : "/projects",
      icon: <DescriptionIcon fontSize="small" />,
    },
    {
      key: "register",
      label: t("nav.register"),
      href: activeProjectId ? `/projects/${activeProjectId}/register` : "/projects",
      icon: <FactCheckIcon fontSize="small" />,
    },
    {
      key: "evidence",
      label: t("nav.evidence"),
      href: activeProjectId ? `/projects/${activeProjectId}/evidence` : "/projects",
      icon: <VerifiedUserIcon fontSize="small" />,
    },
    {
      key: "deadlines",
      label: t("nav.deadlines"),
      href: activeProjectId ? `/projects/${activeProjectId}/deadlines` : "/projects",
      icon: <EventNoteIcon fontSize="small" />,
    },
    {
      key: "reports",
      label: t("nav.reports"),
      href: activeProjectId ? `/projects/${activeProjectId}/reports` : "/projects",
      icon: <AssessmentIcon fontSize="small" />,
    },
    { key: "team", label: t("nav.team"), href: "/team", icon: <GroupIcon fontSize="small" /> },
    { key: "settings", label: t("nav.settings"), href: "/settings", icon: <SettingsIcon fontSize="small" /> },
  ];

  const drawerContent = (
    <Box
      sx={{
        height: "100%",
        bgcolor: "#0F172A",
        color: "#F8FAFC",
        display: "flex",
        flexDirection: "column",
      }}
    >
      <Box sx={{ p: 2.5 }}>
        <Typography variant="subtitle1" fontWeight={700} sx={{ color: "#FFFFFF", letterSpacing: "-0.01em" }}>
          {t("app.shortTitle")}
        </Typography>
        <Typography variant="caption" sx={{ color: "#94A3B8" }}>
          {t("app.subtitle")}
        </Typography>
      </Box>

      {activeOrg && (
        <Box sx={{ px: 2, pb: 2 }}>
          <FormControl fullWidth size="small">
            <Select
              value={activeOrg.organizationId}
              onChange={(e) => setActiveOrgId(e.target.value)}
              sx={{
                color: "#F8FAFC",
                bgcolor: "#1E293B",
                ".MuiOutlinedInput-notchedOutline": { borderColor: "#334155" },
                ".MuiSvgIcon-root": { color: "#94A3B8" },
              }}
            >
              {user.organizations.map((o) => (
                <MenuItem key={o.organizationId} value={o.organizationId}>
                  {o.organizationName}
                </MenuItem>
              ))}
            </Select>
          </FormControl>
        </Box>
      )}

      <Divider sx={{ borderColor: "#1E293B" }} />

      <List sx={{ flexGrow: 1, px: 1.5, py: 1 }}>
        {navItems.map((item) => {
          const isActive =
            item.href === "/"
              ? pathname === "/"
              : pathname === item.href || pathname.startsWith(item.href + "/");
          return (
            <ListItemButton
              key={item.key}
              component={Link}
              href={item.href}
              onClick={() => setMobileOpen(false)}
              sx={{
                borderRadius: 1.5,
                mb: 0.5,
                color: isActive ? "#FFFFFF" : "#CBD5E1",
                bgcolor: isActive ? "#1D4ED8" : "transparent",
                "&:hover": { bgcolor: isActive ? "#1D4ED8" : "#1E293B" },
              }}
            >
              <ListItemIcon sx={{ color: "inherit", minWidth: 34 }}>{item.icon}</ListItemIcon>
              <ListItemText primary={item.label} primaryTypographyProps={{ fontSize: 14, fontWeight: isActive ? 600 : 500 }} />
            </ListItemButton>
          );
        })}
      </List>

      <Divider sx={{ borderColor: "#1E293B" }} />
      <Box sx={{ p: 2 }}>
        <Typography variant="body2" fontWeight={600} noWrap>
          {user.fullName}
        </Typography>
        <Typography variant="caption" sx={{ color: "#94A3B8" }} display="block" noWrap>
          {activeOrg?.role.replace(/([A-Z])/g, " $1").trim() || "Member"}
        </Typography>
        <Button
          size="small"
          startIcon={<LogoutIcon fontSize="small" />}
          onClick={() => logout().then(() => router.replace("/login"))}
          sx={{ mt: 1, color: "#CBD5E1", justifyContent: "flex-start", px: 0 }}
        >
          {t("app.signOut")}
        </Button>
      </Box>
    </Box>
  );

  return (
    <Box sx={{ display: "flex", minHeight: "100vh", bgcolor: "background.default" }}>
      <Box component="nav" sx={{ width: { md: DRAWER_WIDTH }, flexShrink: { md: 0 } }}>
        <Drawer
          variant="temporary"
          open={mobileOpen}
          onClose={() => setMobileOpen(false)}
          ModalProps={{ keepMounted: true }}
          sx={{ display: { xs: "block", md: "none" }, "& .MuiDrawer-paper": { width: DRAWER_WIDTH } }}
        >
          {drawerContent}
        </Drawer>
        <Drawer
          variant="permanent"
          open
          sx={{
            display: { xs: "none", md: "block" },
            "& .MuiDrawer-paper": { width: DRAWER_WIDTH, borderRight: "none" },
          }}
        >
          {drawerContent}
        </Drawer>
      </Box>

      <Box sx={{ flexGrow: 1, display: "flex", flexDirection: "column", minWidth: 0 }}>
        <AppBar
          position="sticky"
          color="inherit"
          elevation={0}
          sx={{ borderBottom: "1px solid #E2E8F0", bgcolor: "#FFFFFF" }}
        >
          <Toolbar sx={{ gap: 2 }}>
            <IconButton
              edge="start"
              onClick={() => setMobileOpen(!mobileOpen)}
              sx={{ display: { md: "none" } }}
            >
              <MenuIcon />
            </IconButton>
            <Typography variant="subtitle1" fontWeight={600} sx={{ flexGrow: 1 }} noWrap>
              {t("app.title")}
            </Typography>
            <Button
              size="small"
              variant="outlined"
              data-testid="locale-switcher"
              onClick={() => setLocale(locale === "en" ? "ne" : "en")}
              sx={{ minWidth: 86, textTransform: "none", fontWeight: 600 }}
            >
              {locale === "en" ? "नेपाली" : "English"}
            </Button>
            {projects.length > 0 && (
              <FormControl size="small" sx={{ minWidth: 220, display: { xs: "none", sm: "flex" } }}>
                <Select
                  value={activeProjectId || ""}
                  displayEmpty
                  onChange={(e) => {
                    if (e.target.value) router.push(`/projects/${e.target.value}`);
                  }}
                >
                  {projects.map((p) => (
                    <MenuItem key={p.id} value={p.id}>
                      {p.code} — {p.name}
                    </MenuItem>
                  ))}
                </Select>
              </FormControl>
            )}
            <Chip
              label={t("app.badge")}
              size="small"
              color="primary"
              variant="outlined"
              sx={{ display: { xs: "none", lg: "inline-flex" } }}
            />
          </Toolbar>
        </AppBar>

        <Box component="main" sx={{ flexGrow: 1, p: { xs: 2, md: 3 }, maxWidth: 1440, width: "100%", mx: "auto" }}>
          {children}
        </Box>
      </Box>
    </Box>
  );
}
