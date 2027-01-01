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
  Grid2 as Grid,
  MenuItem,
  TextField,
  Typography,
} from "@mui/material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { StatusChip } from "@/components/StatusChip";
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { EvidenceItem, OrganizationMember, RequirementDetail, RequirementStatus } from "@/types/pci";

const STATUSES: RequirementStatus[] = [
  "NotStarted",
  "InProgress",
  "Submitted",
  "UnderReview",
  "Approved",
  "Rejected",
  "Overdue",
  "NotApplicable",
];

export default function RequirementDetailPage() {
  const { projectId, requirementId } = useParams<{ projectId: string; requirementId: string }>();
  const { activeOrg } = useAuth();
  const qc = useQueryClient();

  const [comment, setComment] = useState("");
  const [assigneeId, setAssigneeId] = useState("");
  const [error, setError] = useState<string | null>(null);

  const { data: req, isLoading } = useQuery({
    queryKey: ["requirement-detail", activeOrg?.organizationId, projectId, requirementId],
    queryFn: () =>
      apiFetch<RequirementDetail>(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/requirements/${requirementId}`),
    enabled: Boolean(activeOrg && projectId && requirementId),
  });

  const { data: evidence = [] } = useQuery({
    queryKey: ["evidence-for-req", activeOrg?.organizationId, projectId, requirementId],
    queryFn: () =>
      apiFetch<EvidenceItem[]>(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/evidence?requirementId=${requirementId}`),
    enabled: Boolean(activeOrg && projectId && requirementId),
  });

  const { data: members = [] } = useQuery({
    queryKey: ["org-members", activeOrg?.organizationId],
    queryFn: () => apiFetch<OrganizationMember[]>(`/api/v1/orgs/${activeOrg!.organizationId}/members`),
    enabled: Boolean(activeOrg),
  });

  const updateStatusMutation = useMutation({
    mutationFn: (status: RequirementStatus) =>
      apiFetch(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/requirements/${requirementId}`, {
        method: "PUT",
        body: JSON.stringify({
          title: req!.title,
          description: req!.description,
          category: req!.category,
          responsibleRoleLabel: req!.responsibleRoleLabel,
          frequency: req!.frequency,
          expectedEvidence: req!.expectedEvidence,
          status,
          dueDate: req!.dueDate,
          reminderDaysBefore: req!.reminderDaysBefore,
          isRepeated: req!.isRepeated,
          clauseReference: req!.clauseReference,
        }),
      }),
    onSuccess: () => {
      setError(null);
      qc.invalidateQueries({ queryKey: ["requirement-detail", activeOrg?.organizationId, projectId, requirementId] });
    },
    onError: (e: unknown) => setError(e instanceof Error ? e.message : "Failed to update status"),
  });

  const assignMutation = useMutation({
    mutationFn: () =>
      apiFetch(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/requirements/${requirementId}/assign`, {
        method: "POST",
        body: JSON.stringify({ assignedToUserId: assigneeId, isPrimaryOwner: true }),
      }),
    onSuccess: () => {
      setAssigneeId("");
      qc.invalidateQueries({ queryKey: ["requirement-detail", activeOrg?.organizationId, projectId, requirementId] });
    },
  });

  const commentMutation = useMutation({
    mutationFn: () =>
      apiFetch(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/requirements/${requirementId}/comments`, {
        method: "POST",
        body: JSON.stringify({ body: comment }),
      }),
    onSuccess: () => {
      setComment("");
      qc.invalidateQueries({ queryKey: ["requirement-detail", activeOrg?.organizationId, projectId, requirementId] });
    },
  });

  return (
    <AppShell>
      {isLoading && <CircularProgress />}
      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}

      {req && (
        <>
          <Box display="flex" justifyContent="space-between" alignItems="flex-start" flexWrap="wrap" gap={2} mb={3}>
            <Box>
              <Box display="flex" gap={1} alignItems="center" mb={1}>
                <Chip label={req.requirementCode} color="primary" size="small" />
                <StatusChip value={req.status} />
                <StatusChip value={req.verificationStatus} />
              </Box>
              <Typography variant="h4">{req.title}</Typography>
            </Box>
            <Button component={Link} href={`/projects/${projectId}/evidence`} variant="contained">
              Submit Evidence
            </Button>
          </Box>

          <Grid container spacing={3}>
            <Grid size={{ xs: 12, lg: 8 }}>
              <Card sx={{ mb: 3 }}>
                <CardContent>
                  <Typography variant="h6" gutterBottom>Requirement Description</Typography>
                  <Typography variant="body1" mb={2}>{req.description}</Typography>

                  <Typography variant="subtitle2" gutterBottom>Source Traceability</Typography>
                  <Typography variant="body2" color="text.secondary" mb={1}>
                    Document: {req.sourceDocumentTitle || "Manual Entry"} • Page: {req.sourcePageNumber ?? "—"} • Clause: {req.clauseReference ?? "—"}
                  </Typography>
                  {req.originalSourceText && (
                    <Box sx={{ p: 2, bgcolor: "#F8FAFC", borderLeft: "4px solid #1D4ED8", borderRadius: 1, fontStyle: "italic", fontSize: 14 }}>
                      &ldquo;{req.originalSourceText}&rdquo;
                    </Box>
                  )}
                  {req.isAiGenerated && (
                    <Typography variant="caption" color="text.secondary" display="block" mt={1.5}>
                      AI Model: {req.aiModelName || "—"} • Prompt Version: {req.promptVersionTag || "—"} • Extraction Confidence:{" "}
                      {req.extractionConfidence != null ? `${(req.extractionConfidence * 100).toFixed(0)}%` : "—"}
                    </Typography>
                  )}
                </CardContent>
              </Card>

              <Card sx={{ mb: 3 }}>
                <CardContent>
                  <Typography variant="h6" gutterBottom>Linked Evidence ({evidence.length})</Typography>
                  {evidence.length === 0 ? (
                    <Typography variant="body2" color="text.secondary">No evidence submitted yet.</Typography>
                  ) : (
                    evidence.map((ev) => (
                      <Box key={ev.id} sx={{ py: 1.5, borderBottom: "1px solid #E2E8F0", display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                        <Box>
                          <Typography variant="subtitle2">{ev.title}</Typography>
                          <Typography variant="caption" color="text.secondary">
                            {ev.evidenceType} • Document: {ev.documentTitle} (v{ev.documentVersionNumber}) • By {ev.submittedByName}
                          </Typography>
                        </Box>
                        <StatusChip value={ev.reviewStatus} />
                      </Box>
                    ))
                  )}
                </CardContent>
              </Card>

              <Card>
                <CardContent>
                  <Typography variant="h6" gutterBottom>Discussion & Audit Comments</Typography>
                  {req.comments.map((c) => (
                    <Box key={c.id} sx={{ py: 1, borderBottom: "1px solid #E2E8F0" }}>
                      <Typography variant="caption" fontWeight={700}>{c.authorName}</Typography>{" "}
                      <Typography variant="caption" color="text.secondary">({new Date(c.createdAt).toLocaleString()})</Typography>
                      <Typography variant="body2">{c.body}</Typography>
                    </Box>
                  ))}
                  <Box display="flex" gap={1} mt={2}>
                    <TextField size="small" fullWidth placeholder="Add a comment..." value={comment} onChange={(e) => setComment(e.target.value)} />
                    <Button variant="outlined" disabled={!comment.trim() || commentMutation.isPending} onClick={() => commentMutation.mutate()}>
                      Post
                    </Button>
                  </Box>
                </CardContent>
              </Card>
            </Grid>

            <Grid size={{ xs: 12, lg: 4 }}>
              <Card sx={{ mb: 2 }}>
                <CardContent>
                  <Typography variant="h6" gutterBottom>Register Status</Typography>
                  <TextField
                    select
                    fullWidth
                    size="small"
                    value={req.status}
                    onChange={(e) => updateStatusMutation.mutate(e.target.value as RequirementStatus)}
                  >
                    {STATUSES.map((s) => (
                      <MenuItem key={s} value={s}>{s.replace(/([A-Z])/g, " $1").trim()}</MenuItem>
                    ))}
                  </TextField>
                  <Typography variant="body2" mt={2}><strong>Due Date:</strong> {req.dueDate || "Not specified"}</Typography>
                  <Typography variant="body2"><strong>Frequency:</strong> {req.frequency || "Once"}</Typography>
                </CardContent>
              </Card>

              <Card>
                <CardContent>
                  <Typography variant="h6" gutterBottom>Assigned Owners</Typography>
                  {req.assignments.map((a) => (
                    <Typography key={a.id} variant="body2" gutterBottom>
                      {a.fullName} ({a.email}) {a.isPrimaryOwner ? "• Primary" : ""}
                    </Typography>
                  ))}
                  <Box display="flex" gap={1} mt={2}>
                    <TextField select size="small" fullWidth label="Assign Member" value={assigneeId} onChange={(e) => setAssigneeId(e.target.value)}>
                      {members.map((m) => (
                        <MenuItem key={m.userId} value={m.userId}>{m.fullName}</MenuItem>
                      ))}
                    </TextField>
                    <Button variant="contained" disabled={!assigneeId || assignMutation.isPending} onClick={() => assignMutation.mutate()}>
                      Assign
                    </Button>
                  </Box>
                </CardContent>
              </Card>
            </Grid>
          </Grid>
        </>
      )}
    </AppShell>
  );
}
