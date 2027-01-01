"use client";

import React, { useState } from "react";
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
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Typography,
} from "@mui/material";
import NotificationsActiveIcon from "@mui/icons-material/NotificationsActive";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { StatusChip } from "@/components/StatusChip";
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { ProjectAnalytics } from "@/types/pci";

export default function DeadlinesPage() {
  const { projectId } = useParams<{ projectId: string }>();
  const { activeOrg } = useAuth();
  const qc = useQueryClient();
  const [msg, setMsg] = useState<string | null>(null);

  const { data: analytics, isLoading } = useQuery({
    queryKey: ["project-analytics", activeOrg?.organizationId, projectId],
    queryFn: () => apiFetch<ProjectAnalytics>(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/analytics`),
    enabled: Boolean(activeOrg && projectId),
  });

  const reminderMutation = useMutation({
    mutationFn: () =>
      apiFetch<{ notificationsCreated: number }>(
        `/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/deadlines/check-reminders`,
        { method: "POST" }
      ),
    onSuccess: (res) => {
      setMsg(`Deadline check completed: ${res.notificationsCreated} reminder notification(s) dispatched.`);
      qc.invalidateQueries({ queryKey: ["project-analytics", activeOrg?.organizationId, projectId] });
    },
  });

  return (
    <AppShell>
      <Box display="flex" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={2} mb={3}>
        <Box>
          <Typography variant="h4">Deadline Calendar & Monitoring</Typography>
          <Typography variant="body2" color="text.secondary">
            Upcoming and overdue contractual obligations. Only explicit contract dates or human-entered deadlines appear here.
          </Typography>
        </Box>
        <Button
          variant="contained"
          startIcon={<NotificationsActiveIcon />}
          onClick={() => reminderMutation.mutate()}
          disabled={reminderMutation.isPending}
        >
          Run Deadline Reminder Check
        </Button>
      </Box>

      {msg && <Alert severity="info" sx={{ mb: 2 }}>{msg}</Alert>}
      {isLoading && <CircularProgress />}

      {analytics && (
        <Card>
          <CardContent sx={{ overflowX: "auto" }}>
            {analytics.upcomingDeadlines.length === 0 ? (
              <Typography variant="body2" color="text.secondary">No pending deadlines in this project.</Typography>
            ) : (
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell>Code</TableCell>
                    <TableCell>Requirement</TableCell>
                    <TableCell>Category</TableCell>
                    <TableCell>Assigned Owner</TableCell>
                    <TableCell>Due Date</TableCell>
                    <TableCell>Remaining</TableCell>
                    <TableCell>Status</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {analytics.upcomingDeadlines.map((d) => (
                    <TableRow key={d.requirementId}>
                      <TableCell>
                        <Link href={`/projects/${projectId}/requirements/${d.requirementId}`} style={{ fontWeight: 700, color: "#1D4ED8", textDecoration: "none" }}>
                          {d.requirementCode}
                        </Link>
                      </TableCell>
                      <TableCell>
                        {d.title} {d.isRepeated && <Chip label="Repeated" size="small" sx={{ ml: 1 }} />}
                      </TableCell>
                      <TableCell>{d.category.replace(/([A-Z])/g, " $1").trim()}</TableCell>
                      <TableCell>{d.assignedToName || "Unassigned"}</TableCell>
                      <TableCell>{d.dueDate}</TableCell>
                      <TableCell>
                        <Typography variant="body2" fontWeight={600} color={d.isOverdue ? "error.main" : "text.primary"}>
                          {d.isOverdue ? `${Math.abs(d.daysRemaining)}d overdue` : `${d.daysRemaining}d left`}
                        </Typography>
                      </TableCell>
                      <TableCell><StatusChip value={d.isOverdue ? "Overdue" : d.status} /></TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
          </CardContent>
        </Card>
      )}
    </AppShell>
  );
}
