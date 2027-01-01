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
  Typography,
} from "@mui/material";
import CheckIcon from "@mui/icons-material/Check";
import CloseIcon from "@mui/icons-material/Close";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { StatusChip } from "@/components/StatusChip";
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { RequirementListItem } from "@/types/pci";

export default function ExtractedRequirementsReviewPage() {
  const { projectId } = useParams<{ projectId: string }>();
  const { activeOrg } = useAuth();
  const qc = useQueryClient();

  const { data: pending = [], isLoading, error } = useQuery({
    queryKey: ["requirements-pending", activeOrg?.organizationId, projectId],
    queryFn: () =>
      apiFetch<RequirementListItem[]>(
        `/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/requirements?verificationStatus=PendingHumanReview`
      ),
    enabled: Boolean(activeOrg && projectId),
  });

  const reviewMutation = useMutation({
    mutationFn: ({ id, decision }: { id: string; decision: "HumanApproved" | "HumanRejected" }) =>
      apiFetch(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/requirements/${id}/review`, {
        method: "POST",
        body: JSON.stringify({ decision, notes: `Reviewed via UI (${decision})` }),
      }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["requirements-pending", activeOrg?.organizationId, projectId] });
      qc.invalidateQueries({ queryKey: ["requirements", activeOrg?.organizationId, projectId] });
    },
  });

  return (
    <AppShell>
      <Box display="flex" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={2} mb={3}>
        <Box>
          <Typography variant="h4">Extracted Requirements Review</Typography>
          <Typography variant="body2" color="text.secondary">
            AI-extracted obligations require human verification before entering the active Compliance Register.
          </Typography>
        </Box>
        <Button component={Link} href={`/projects/${projectId}/register`} variant="outlined">
          Go to Compliance Register
        </Button>
      </Box>

      {isLoading && <CircularProgress />}
      {error && <Alert severity="error">Failed to load pending extracted requirements.</Alert>}

      {!isLoading && pending.length === 0 && (
        <Card>
          <CardContent sx={{ p: 4, textAlign: "center" }}>
            <Typography variant="h6" gutterBottom>No requirements awaiting human review</Typography>
            <Typography variant="body2" color="text.secondary">
              Upload a contract or specification PDF and run AI extraction to populate candidates here.
            </Typography>
          </CardContent>
        </Card>
      )}

      <Box display="flex" flexDirection="column" gap={2}>
        {pending.map((r) => (
          <Card key={r.id}>
            <CardContent>
              <Box display="flex" justifyContent="space-between" alignItems="flex-start" flexWrap="wrap" gap={2}>
                <Box sx={{ maxWidth: 820 }}>
                  <Box display="flex" alignItems="center" gap={1} mb={1} flexWrap="wrap">
                    <Chip label={r.requirementCode} size="small" color="primary" />
                    <StatusChip value={r.verificationStatus} />
                    {r.isAmbiguous && <Chip label="Ambiguous Wording" color="warning" size="small" />}
                    {r.extractionConfidence != null && (
                      <Chip
                        label={`AI Extraction Confidence: ${(r.extractionConfidence * 100).toFixed(0)}%`}
                        size="small"
                        variant="outlined"
                      />
                    )}
                  </Box>
                  <Typography variant="h6">{r.title}</Typography>
                  <Typography variant="body2" color="text.secondary" mt={0.5}>
                    Category: {r.category.replace(/([A-Z])/g, " $1").trim()} • Source:{" "}
                    {r.sourceDocumentTitle || "Document"} (Page {r.sourcePageNumber ?? "—"}, Clause {r.clauseReference ?? "—"})
                  </Typography>
                </Box>
                <Box display="flex" gap={1}>
                  <Button
                    variant="contained"
                    color="success"
                    startIcon={<CheckIcon />}
                    disabled={reviewMutation.isPending}
                    onClick={() => reviewMutation.mutate({ id: r.id, decision: "HumanApproved" })}
                  >
                    Approve into Register
                  </Button>
                  <Button
                    variant="outlined"
                    color="error"
                    startIcon={<CloseIcon />}
                    disabled={reviewMutation.isPending}
                    onClick={() => reviewMutation.mutate({ id: r.id, decision: "HumanRejected" })}
                  >
                    Reject
                  </Button>
                  <Button component={Link} href={`/projects/${projectId}/requirements/${r.id}`} variant="text">
                    Inspect Source
                  </Button>
                </Box>
              </Box>
            </CardContent>
          </Card>
        ))}
      </Box>
    </AppShell>
  );
}
