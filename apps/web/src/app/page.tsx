"use client";

import React from "react";
import Link from "next/link";
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  CircularProgress,
  Grid2 as Grid,
  LinearProgress,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { StatusChip } from "@/components/StatusChip";
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { OrgDashboardAnalytics } from "@/types/pci";

export default function DashboardPage() {
  const { activeOrg, locale, t } = useAuth();
  const qc = useQueryClient();

  const { data, isLoading, error } = useQuery({
    queryKey: ["org-analytics", activeOrg?.organizationId],
    queryFn: () => apiFetch<OrgDashboardAnalytics>(`/api/v1/orgs/${activeOrg!.organizationId}/analytics`),
    enabled: Boolean(activeOrg),
  });

  const seedMutation = useMutation({
    mutationFn: () => apiFetch(`/api/v1/orgs/${activeOrg!.organizationId}/seed-demo`, { method: "POST" }),
    onSuccess: () => qc.invalidateQueries(),
  });

  return (
    <AppShell>
      <Box display="flex" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={2} mb={3}>
        <Box>
          <Typography variant="h4">{t("dashboard.title")}</Typography>
          <Typography variant="body2" color="text.secondary">
            {t("dashboard.subtitle")}
          </Typography>
        </Box>
        <Box display="flex" gap={1.5}>
          <Button component={Link} href="/projects/new" variant="contained" startIcon={<AddIcon />}>
            {t("dashboard.newProject")}
          </Button>
        </Box>
      </Box>

      {isLoading && <CircularProgress />}
      {error && <Alert severity="error">{t("dashboard.loadError")}</Alert>}

      {data && data.totalProjects === 0 && (
        <Card sx={{ mb: 3 }}>
          <CardContent sx={{ p: 4, textAlign: "center" }}>
            <Typography variant="h6" gutterBottom>{t("dashboard.noProjects")}</Typography>
            <Typography variant="body2" color="text.secondary" mb={3}>
              {t("dashboard.noProjectsDesc")}
            </Typography>
            <Box display="flex" justifyContent="center" gap={2}>
              <Button component={Link} href="/projects/new" variant="contained">
                {t("dashboard.createProject")}
              </Button>
              {activeOrg?.role === "OrganizationAdmin" && (
                <Button variant="outlined" onClick={() => seedMutation.mutate()} disabled={seedMutation.isPending}>
                  {seedMutation.isPending ? t("dashboard.seeding") : t("dashboard.loadDemo")}
                </Button>
              )}
            </Box>
          </CardContent>
        </Card>
      )}

      {data && data.totalProjects > 0 && (
        <>
          <Grid container spacing={2} mb={3}>
            {[
              { label: t("dashboard.kpi.completion"), value: `${data.overallCompliancePercentage}%`, color: "primary.main" },
              { label: t("dashboard.kpi.total"), value: data.totalRequirements, color: "text.primary" },
              { label: t("dashboard.kpi.approved"), value: data.approvedRequirements, color: "success.main" },
              { label: t("dashboard.kpi.pendingEvidence"), value: data.pendingEvidenceCount, color: "warning.main" },
              { label: t("dashboard.kpi.rejectedEvidence"), value: data.rejectedEvidenceCount, color: "error.main" },
              { label: t("dashboard.kpi.overdue"), value: data.overdueRequirements, color: "error.main" },
              { label: t("dashboard.kpi.awaitingReview"), value: data.requirementsAwaitingReview, color: "warning.main" },
            ].map((kpi) => (
              <Grid key={kpi.label} size={{ xs: 6, sm: 4, md: 3 }}>
                <Card>
                  <CardContent>
                    <Typography variant="caption" color="text.secondary">{kpi.label}</Typography>
                    <Typography variant="h5" sx={{ color: kpi.color, mt: 0.5 }}>{kpi.value}</Typography>
                  </CardContent>
                </Card>
              </Grid>
            ))}
          </Grid>

          <Alert severity="info" sx={{ mb: 3 }}>
            {t("dashboard.formulaLabel")} <strong>{t("dashboard.formulaText")}</strong>
          </Alert>

          <Grid container spacing={3}>
            <Grid size={{ xs: 12, lg: 7 }}>
              <Card>
                <CardContent>
                  <Typography variant="h6" gutterBottom>{t("dashboard.projectComparison")}</Typography>
                  <Table size="small">
                    <TableHead>
                      <TableRow>
                        <TableCell>{t("dashboard.col.project")}</TableCell>
                        <TableCell>{t("dashboard.col.type")}</TableCell>
                        <TableCell align="right">{t("dashboard.col.approved")}</TableCell>
                        <TableCell align="right">{t("dashboard.col.overdue")}</TableCell>
                        <TableCell sx={{ minWidth: 140 }}>{t("dashboard.col.completion")}</TableCell>
                      </TableRow>
                    </TableHead>
                    <TableBody>
                      {data.projectComparison.map((p) => (
                        <TableRow key={p.projectId} hover>
                          <TableCell>
                            <Link href={`/projects/${p.projectId}`} style={{ fontWeight: 600, color: "#1D4ED8", textDecoration: "none" }}>
                              {p.projectCode} — {p.projectName}
                            </Link>
                          </TableCell>
                          <TableCell>{p.projectType}</TableCell>
                          <TableCell align="right">{p.approvedRequirements} / {p.totalApplicableRequirements}</TableCell>
                          <TableCell align="right">
                            {p.overdueRequirements > 0 ? <Chip label={p.overdueRequirements} color="error" size="small" /> : 0}
                          </TableCell>
                          <TableCell>
                            <Box display="flex" alignItems="center" gap={1}>
                              <LinearProgress variant="determinate" value={p.complianceCompletionPercentage} sx={{ flexGrow: 1, height: 8, borderRadius: 4 }} />
                              <Typography variant="caption" fontWeight={600}>{p.complianceCompletionPercentage}%</Typography>
                            </Box>
                          </TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                </CardContent>
              </Card>
            </Grid>

            <Grid size={{ xs: 12, lg: 5 }}>
              <Card>
                <CardContent>
                  <Typography variant="h6" gutterBottom>{t("dashboard.deadlinesTitle")}</Typography>
                  {data.upcomingDeadlines.length === 0 ? (
                    <Typography variant="body2" color="text.secondary">{t("dashboard.noDeadlines")}</Typography>
                  ) : (
                    <Table size="small">
                      <TableHead>
                        <TableRow>
                          <TableCell>{t("dashboard.col.requirement")}</TableCell>
                          <TableCell>{t("dashboard.col.dueDate")}</TableCell>
                          <TableCell>{t("dashboard.col.status")}</TableCell>
                        </TableRow>
                      </TableHead>
                      <TableBody>
                        {data.upcomingDeadlines.slice(0, 10).map((d) => (
                          <TableRow key={d.requirementId}>
                            <TableCell>
                              <Typography variant="body2" fontWeight={600}>{d.requirementCode}</Typography>
                              <Typography variant="caption" color="text.secondary">{d.title}</Typography>
                            </TableCell>
                            <TableCell>
                              <Typography variant="body2" color={d.isOverdue ? "error.main" : "text.primary"} fontWeight={600}>
                                {d.dueDate}
                              </Typography>
                            </TableCell>
                            <TableCell><StatusChip value={d.isOverdue ? "Overdue" : d.status} locale={locale} /></TableCell>
                          </TableRow>
                        ))}
                      </TableBody>
                    </Table>
                  )}
                </CardContent>
              </Card>
            </Grid>
          </Grid>
        </>
      )}
    </AppShell>
  );
}
