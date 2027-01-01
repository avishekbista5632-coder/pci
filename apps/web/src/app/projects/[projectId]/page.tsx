"use client";

import React from "react";
import Link from "next/link";
import { useParams } from "next/navigation";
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
import { useQuery } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { StatusChip } from "@/components/StatusChip";
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { Project, ProjectAnalytics } from "@/types/pci";

export default function ProjectDashboardPage() {
  const { projectId } = useParams<{ projectId: string }>();
  const { activeOrg } = useAuth();

  const { data: project, isLoading: pLoading } = useQuery({
    queryKey: ["project", activeOrg?.organizationId, projectId],
    queryFn: () => apiFetch<Project>(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}`),
    enabled: Boolean(activeOrg && projectId),
  });

  const { data: analytics, isLoading: aLoading, error } = useQuery({
    queryKey: ["project-analytics", activeOrg?.organizationId, projectId],
    queryFn: () => apiFetch<ProjectAnalytics>(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/analytics`),
    enabled: Boolean(activeOrg && projectId),
  });

  return (
    <AppShell>
      {(pLoading || aLoading) && <CircularProgress />}
      {error && <Alert severity="error">Failed to load project dashboard.</Alert>}

      {project && analytics && (
        <>
          <Box display="flex" justifyContent="space-between" alignItems="flex-start" flexWrap="wrap" gap={2} mb={3}>
            <Box>
              <Box display="flex" alignItems="center" gap={1} mb={0.5}>
                <Chip label={project.code} color="primary" size="small" />
                <StatusChip value={project.status} />
                {project.isSeededDemo && <Chip label="DEMO DATA" color="warning" size="small" />}
              </Box>
              <Typography variant="h4">{project.name}</Typography>
              <Typography variant="body2" color="text.secondary">
                {project.projectType} • {project.location} • Contract {project.contractNumber}
              </Typography>
            </Box>
            <Box display="flex" gap={1} flexWrap="wrap">
              <Button component={Link} href={`/projects/${projectId}/documents`} variant="contained">
                Upload & Process Docs
              </Button>
              <Button component={Link} href={`/projects/${projectId}/review`} variant="outlined">
                Review AI Extractions
              </Button>
              <Button component={Link} href={`/projects/${projectId}/register`} variant="outlined">
                Compliance Register
              </Button>
              <Button component={Link} href={`/projects/${projectId}/reports`} variant="outlined">
                Reports
              </Button>
            </Box>
          </Box>

          <Grid container spacing={2} mb={3}>
            {[
              { label: "Compliance Completion", value: `${analytics.complianceCompletionPercentage}%`, color: "primary.main" },
              { label: "Active Requirements", value: analytics.totalRequirements, color: "text.primary" },
              { label: "Approved Requirements", value: analytics.approvedRequirements, color: "success.main" },
              { label: "Pending Evidence", value: analytics.pendingEvidenceCount, color: "warning.main" },
              { label: "Overdue", value: analytics.overdueRequirements, color: "error.main" },
              { label: "Awaiting Review", value: analytics.requirementsAwaitingReview, color: "warning.main" },
            ].map((k) => (
              <Grid key={k.label} size={{ xs: 6, sm: 4, md: 2 }}>
                <Card>
                  <CardContent>
                    <Typography variant="caption" color="text.secondary">{k.label}</Typography>
                    <Typography variant="h5" sx={{ color: k.color, mt: 0.5 }}>{k.value}</Typography>
                  </CardContent>
                </Card>
              </Grid>
            ))}
          </Grid>

          <Grid container spacing={3}>
            <Grid size={{ xs: 12, lg: 7 }}>
              <Card>
                <CardContent>
                  <Typography variant="h6" gutterBottom>Category-Wise Compliance</Typography>
                  {analytics.categoryBreakdown.length === 0 ? (
                    <Typography variant="body2" color="text.secondary">
                      No human-approved requirements in the register yet. Upload a contract document and review extracted requirements.
                    </Typography>
                  ) : (
                    <Table size="small">
                      <TableHead>
                        <TableRow>
                          <TableCell>Category</TableCell>
                          <TableCell align="right">Approved</TableCell>
                          <TableCell align="right">Overdue</TableCell>
                          <TableCell sx={{ minWidth: 160 }}>Progress</TableCell>
                        </TableRow>
                      </TableHead>
                      <TableBody>
                        {analytics.categoryBreakdown.map((c) => (
                          <TableRow key={c.category}>
                            <TableCell>{c.category.replace(/([A-Z])/g, " $1").trim()}</TableCell>
                            <TableCell align="right">{c.approved} / {c.totalApplicable}</TableCell>
                            <TableCell align="right">{c.overdue}</TableCell>
                            <TableCell>
                              <Box display="flex" alignItems="center" gap={1}>
                                <LinearProgress variant="determinate" value={c.completionPercentage} sx={{ flexGrow: 1, height: 8, borderRadius: 4 }} />
                                <Typography variant="caption" fontWeight={600}>{c.completionPercentage}%</Typography>
                              </Box>
                            </TableCell>
                          </TableRow>
                        ))}
                      </TableBody>
                    </Table>
                  )}
                </CardContent>
              </Card>
            </Grid>

            <Grid size={{ xs: 12, lg: 5 }}>
              <Card>
                <CardContent>
                  <Typography variant="h6" gutterBottom>Contract & Team Summary</Typography>
                  <Typography variant="body2" gutterBottom><strong>Employer:</strong> {project.clientOrEmployer}</Typography>
                  <Typography variant="body2" gutterBottom><strong>Contractor:</strong> {project.contractor}</Typography>
                  <Typography variant="body2" gutterBottom><strong>Consultant:</strong> {project.consultant || "—"}</Typography>
                  <Typography variant="body2" gutterBottom>
                    <strong>Contract Value:</strong> {project.contractValue ? `${project.currency} ${project.contractValue.toLocaleString()}` : "—"}
                  </Typography>
                  <Typography variant="body2">
                    <strong>Schedule:</strong> {project.startDate || "—"} to {project.completionDate || "—"}
                  </Typography>
                </CardContent>
              </Card>
            </Grid>
          </Grid>
        </>
      )}
    </AppShell>
  );
}
