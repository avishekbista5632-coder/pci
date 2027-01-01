"use client";

import React, { useState } from "react";
import { useParams } from "next/navigation";
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  CircularProgress,
  Grid2 as Grid,
  MenuItem,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from "@mui/material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { StatusChip } from "@/components/StatusChip";
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { DocumentItem, EvidenceItem, EvidenceType, RequirementListItem } from "@/types/pci";

const EVIDENCE_TYPES: EvidenceType[] = [
  "LabTestResult",
  "InspectionPhoto",
  "ApprovedPlan",
  "SignedReport",
  "Certificate",
  "Correspondence",
  "Other",
];

export default function EvidenceManagementPage() {
  const { projectId } = useParams<{ projectId: string }>();
  const { activeOrg } = useAuth();
  const qc = useQueryClient();

  const [requirementId, setRequirementId] = useState("");
  const [documentId, setDocumentId] = useState("");
  const [evidenceType, setEvidenceType] = useState<EvidenceType>("LabTestResult");
  const [title, setTitle] = useState("");
  const [notes, setNotes] = useState("");
  const [error, setError] = useState<string | null>(null);

  const { data: requirements = [] } = useQuery({
    queryKey: ["requirements-all", activeOrg?.organizationId, projectId],
    queryFn: () => apiFetch<RequirementListItem[]>(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/requirements`),
    enabled: Boolean(activeOrg && projectId),
  });

  const { data: documents = [] } = useQuery({
    queryKey: ["documents", activeOrg?.organizationId, projectId],
    queryFn: () => apiFetch<DocumentItem[]>(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/documents`),
    enabled: Boolean(activeOrg && projectId),
  });

  const { data: evidenceList = [], isLoading } = useQuery({
    queryKey: ["evidence-list", activeOrg?.organizationId, projectId],
    queryFn: () => apiFetch<EvidenceItem[]>(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/evidence`),
    enabled: Boolean(activeOrg && projectId),
  });

  const submitMutation = useMutation({
    mutationFn: () =>
      apiFetch(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/evidence`, {
        method: "POST",
        body: JSON.stringify({
          requirementId,
          documentId,
          evidenceType,
          title,
          notes: notes || null,
        }),
      }),
    onSuccess: () => {
      setTitle("");
      setNotes("");
      setError(null);
      qc.invalidateQueries({ queryKey: ["evidence-list", activeOrg?.organizationId, projectId] });
    },
    onError: (e: unknown) => setError(e instanceof Error ? e.message : "Submission failed"),
  });

  const reviewMutation = useMutation({
    mutationFn: ({ id, decision }: { id: string; decision: "Approved" | "Rejected" }) =>
      apiFetch(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/evidence/${id}/review`, {
        method: "POST",
        body: JSON.stringify({ decision, comments: `Reviewed in Evidence Console (${decision})` }),
      }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["evidence-list", activeOrg?.organizationId, projectId] });
      qc.invalidateQueries({ queryKey: ["project-analytics", activeOrg?.organizationId, projectId] });
    },
    onError: (e: unknown) => setError(e instanceof Error ? e.message : "Review failed"),
  });

  return (
    <AppShell>
      <Typography variant="h4" gutterBottom>Evidence Submission & Review</Typography>
      <Typography variant="body2" color="text.secondary" mb={3}>
        Submit supporting documents against compliance requirements. Uploaded evidence always requires human reviewer approval.
      </Typography>

      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}

      <Card sx={{ mb: 3 }}>
        <CardContent>
          <Typography variant="h6" gutterBottom>Submit Supporting Evidence</Typography>
          <Grid container spacing={2}>
            <Grid size={{ xs: 12, md: 4 }}>
              <TextField select label="Target Requirement" fullWidth size="small" value={requirementId} onChange={(e) => setRequirementId(e.target.value)}>
                {requirements.map((r) => (
                  <MenuItem key={r.id} value={r.id}>{r.requirementCode} — {r.title}</MenuItem>
                ))}
              </TextField>
            </Grid>
            <Grid size={{ xs: 12, md: 4 }}>
              <TextField select label="Uploaded Document" fullWidth size="small" value={documentId} onChange={(e) => setDocumentId(e.target.value)}>
                {documents.map((d) => (
                  <MenuItem key={d.id} value={d.id}>{d.title} (v{d.currentVersionNumber})</MenuItem>
                ))}
              </TextField>
            </Grid>
            <Grid size={{ xs: 12, md: 4 }}>
              <TextField select label="Evidence Type" fullWidth size="small" value={evidenceType} onChange={(e) => setEvidenceType(e.target.value as EvidenceType)}>
                {EVIDENCE_TYPES.map((t) => (
                  <MenuItem key={t} value={t}>{t.replace(/([A-Z])/g, " $1").trim()}</MenuItem>
                ))}
              </TextField>
            </Grid>
            <Grid size={{ xs: 12, md: 5 }}>
              <TextField label="Evidence Title" fullWidth size="small" value={title} onChange={(e) => setTitle(e.target.value)} />
            </Grid>
            <Grid size={{ xs: 12, md: 5 }}>
              <TextField label="Notes (optional)" fullWidth size="small" value={notes} onChange={(e) => setNotes(e.target.value)} />
            </Grid>
            <Grid size={{ xs: 12, md: 2 }}>
              <Button
                variant="contained"
                fullWidth
                disabled={!requirementId || !documentId || !title || submitMutation.isPending}
                onClick={() => submitMutation.mutate()}
              >
                Submit
              </Button>
            </Grid>
          </Grid>
        </CardContent>
      </Card>

      <Card>
        <CardContent sx={{ overflowX: "auto" }}>
          <Typography variant="h6" gutterBottom>Evidence Queue</Typography>
          {isLoading ? (
            <CircularProgress />
          ) : evidenceList.length === 0 ? (
            <Typography variant="body2" color="text.secondary">No evidence submitted yet.</Typography>
          ) : (
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>Requirement</TableCell>
                  <TableCell>Evidence Title</TableCell>
                  <TableCell>Type</TableCell>
                  <TableCell>Document</TableCell>
                  <TableCell>Submitted By</TableCell>
                  <TableCell>Review Status</TableCell>
                  <TableCell align="right">Review Actions</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {evidenceList.map((ev) => (
                  <TableRow key={ev.id}>
                    <TableCell>{ev.requirementCode}</TableCell>
                    <TableCell>{ev.title}</TableCell>
                    <TableCell>{ev.evidenceType.replace(/([A-Z])/g, " $1").trim()}</TableCell>
                    <TableCell>{ev.documentTitle} (v{ev.documentVersionNumber})</TableCell>
                    <TableCell>{ev.submittedByName}</TableCell>
                    <TableCell><StatusChip value={ev.reviewStatus} /></TableCell>
                    <TableCell align="right">
                      {ev.reviewStatus === "PendingReview" && (
                        <Box display="flex" justifyContent="flex-end" gap={1}>
                          <Button size="small" variant="contained" color="success" onClick={() => reviewMutation.mutate({ id: ev.id, decision: "Approved" })}>
                            Approve
                          </Button>
                          <Button size="small" variant="outlined" color="error" onClick={() => reviewMutation.mutate({ id: ev.id, decision: "Rejected" })}>
                            Reject
                          </Button>
                        </Box>
                      )}
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </CardContent>
      </Card>
    </AppShell>
  );
}
