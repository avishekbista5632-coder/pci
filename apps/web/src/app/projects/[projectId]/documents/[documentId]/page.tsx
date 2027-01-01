"use client";

import React from "react";
import { useParams } from "next/navigation";
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  CircularProgress,
  Divider,
  Grid2 as Grid,
  Typography,
} from "@mui/material";
import DownloadIcon from "@mui/icons-material/Download";
import { useQuery } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { StatusChip } from "@/components/StatusChip";
import { apiDownload, apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { DocumentDetail, DocumentExtractionPage } from "@/types/pci";

export default function DocumentViewerPage() {
  const { projectId, documentId } = useParams<{ projectId: string; documentId: string }>();
  const { activeOrg } = useAuth();

  const { data: detail, isLoading, error } = useQuery({
    queryKey: ["doc-detail", activeOrg?.organizationId, projectId, documentId],
    queryFn: () =>
      apiFetch<DocumentDetail>(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/documents/${documentId}`),
    enabled: Boolean(activeOrg && projectId && documentId),
  });

  const activeVersionId = detail?.document.currentVersionId;

  const { data: pages = [] } = useQuery({
    queryKey: ["doc-extractions", activeOrg?.organizationId, projectId, documentId, activeVersionId],
    queryFn: () =>
      apiFetch<DocumentExtractionPage[]>(
        `/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/documents/${documentId}/versions/${activeVersionId}/extractions`
      ),
    enabled: Boolean(activeOrg && activeVersionId),
  });

  return (
    <AppShell>
      {isLoading && <CircularProgress />}
      {error && <Alert severity="error">Failed to load document details.</Alert>}

      {detail && (
        <>
          <Box display="flex" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={2} mb={3}>
            <Box>
              <Typography variant="h4">{detail.document.title}</Typography>
              <Typography variant="body2" color="text.secondary">
                Category: {detail.document.category} • Current Version: v{detail.document.currentVersionNumber}
              </Typography>
            </Box>
            {activeVersionId && (
              <Button
                variant="contained"
                startIcon={<DownloadIcon />}
                onClick={() =>
                  apiDownload(
                    `/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/documents/${documentId}/versions/${activeVersionId}/download`,
                    detail.document.latestFileName || "document.pdf"
                  )
                }
              >
                Download Original File
              </Button>
            )}
          </Box>

          <Grid container spacing={3}>
            <Grid size={{ xs: 12, lg: 4 }}>
              <Card sx={{ mb: 2 }}>
                <CardContent>
                  <Typography variant="h6" gutterBottom>Version History</Typography>
                  {detail.versions.map((v) => (
                    <Box key={v.id} sx={{ py: 1, borderBottom: "1px solid #E2E8F0" }}>
                      <Box display="flex" justifyContent="space-between" alignItems="center">
                        <Typography variant="subtitle2">v{v.versionNumber} — {v.originalFileName}</Typography>
                        <StatusChip value={v.processingStatus} />
                      </Box>
                      <Typography variant="caption" color="text.secondary" display="block">
                        SHA-256: {v.fileHashSha256.slice(0, 16)}... • {(v.fileSizeBytes / 1024).toFixed(1)} KB
                      </Typography>
                      <Typography variant="caption" color="text.secondary" display="block">
                        Uploaded by {v.uploadedByName}
                      </Typography>
                      {v.processingError && (
                        <Alert severity="warning" sx={{ mt: 1 }}>{v.processingError}</Alert>
                      )}
                    </Box>
                  ))}
                </CardContent>
              </Card>

              <Card>
                <CardContent>
                  <Typography variant="h6" gutterBottom>Processing Jobs</Typography>
                  {detail.jobs.map((j) => (
                    <Box key={j.id} sx={{ py: 1, borderBottom: "1px solid #E2E8F0" }}>
                      <Box display="flex" justifyContent="space-between">
                        <Typography variant="body2" fontWeight={600}>{j.jobType}</Typography>
                        <StatusChip value={j.status} />
                      </Box>
                      {j.inputTokens != null && (
                        <Typography variant="caption" color="text.secondary">
                          Tokens: {j.inputTokens} in / {j.outputTokens} out
                        </Typography>
                      )}
                    </Box>
                  ))}
                </CardContent>
              </Card>
            </Grid>

            <Grid size={{ xs: 12, lg: 8 }}>
              <Card>
                <CardContent>
                  <Typography variant="h6" gutterBottom>Extracted Page-by-Page Text</Typography>
                  {pages.length === 0 ? (
                    <Typography variant="body2" color="text.secondary">
                      No extracted pages available yet.
                    </Typography>
                  ) : (
                    pages.map((p) => (
                      <Box key={p.id} sx={{ mb: 3 }}>
                        <Box display="flex" justifyContent="space-between" alignItems="center" mb={1}>
                          <Typography variant="subtitle2" color="primary">
                            Page {p.pageNumber} ({p.extractionMethod})
                          </Typography>
                          {p.ocrConfidence != null && (
                            <Typography variant="caption" color="text.secondary">
                              OCR Confidence: {(p.ocrConfidence * 100).toFixed(1)}%
                            </Typography>
                          )}
                        </Box>
                        <Box
                          sx={{
                            p: 2,
                            bgcolor: "#F8FAFC",
                            borderRadius: 1.5,
                            border: "1px solid #E2E8F0",
                            whiteSpace: "pre-wrap",
                            fontFamily: "monospace",
                            fontSize: 13,
                          }}
                        >
                          {p.extractedText || "(Empty page)"}
                        </Box>
                        <Divider sx={{ mt: 2 }} />
                      </Box>
                    ))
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
