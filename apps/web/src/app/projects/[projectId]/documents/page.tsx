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
import UploadFileIcon from "@mui/icons-material/UploadFile";
import AutoAwesomeIcon from "@mui/icons-material/AutoAwesome";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { StatusChip } from "@/components/StatusChip";
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { DocumentCategory, DocumentItem } from "@/types/pci";

const CATEGORIES: DocumentCategory[] = [
  "ContractAgreement",
  "TenderDocument",
  "TechnicalSpecification",
  "QualityAssurancePlan",
  "InspectionAndTestPlan",
  "MaterialLabTestReport",
  "EnvironmentalManagementPlan",
  "HealthAndSafetyPlan",
  "ProgressReport",
  "SiteInspectionReport",
  "MeasurementBook",
  "VariationOrder",
  "CompletionCertificate",
  "OperationAndMaintenanceManual",
  "EvidenceAttachment",
  "Other",
];

export default function ProjectDocumentsPage() {
  const { projectId } = useParams<{ projectId: string }>();
  const { activeOrg } = useAuth();
  const qc = useQueryClient();

  const [file, setFile] = useState<File | null>(null);
  const [title, setTitle] = useState("");
  const [category, setCategory] = useState<DocumentCategory>("ContractAgreement");
  const [uploadMsg, setUploadMsg] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const { data: docs = [], isLoading } = useQuery({
    queryKey: ["documents", activeOrg?.organizationId, projectId],
    queryFn: () => apiFetch<DocumentItem[]>(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/documents`),
    enabled: Boolean(activeOrg && projectId),
    refetchInterval: 4000,
  });

  const uploadMutation = useMutation({
    mutationFn: async () => {
      if (!file || !activeOrg) throw new Error("Select a PDF, DOCX, or XLSX file first.");
      const form = new FormData();
      form.append("file", file);
      if (title.trim()) form.append("title", title.trim());
      form.append("category", category);
      return apiFetch<{ isDuplicateHashInProject: boolean; document: DocumentItem }>(
        `/api/v1/orgs/${activeOrg.organizationId}/projects/${projectId}/documents`,
        { method: "POST", body: form }
      );
    },
    onSuccess: (res) => {
      setFile(null);
      setTitle("");
      setError(null);
      setUploadMsg(
        res.isDuplicateHashInProject
          ? `Uploaded '${res.document.title}'. Note: an identical file hash already exists in this project.`
          : `Uploaded '${res.document.title}' and queued text/OCR extraction.`
      );
      qc.invalidateQueries({ queryKey: ["documents", activeOrg?.organizationId, projectId] });
    },
    onError: (e: unknown) => setError(e instanceof Error ? e.message : "Upload failed"),
  });

  const aiExtractMutation = useMutation({
    mutationFn: (doc: DocumentItem) =>
      apiFetch(
        `/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/documents/${doc.id}/versions/${doc.currentVersionId}/extract-requirements`,
        { method: "POST" }
      ),
    onSuccess: () => {
      setUploadMsg("AI requirement extraction queued. Review extracted items in 'Review AI Extractions' once completed.");
      qc.invalidateQueries({ queryKey: ["documents", activeOrg?.organizationId, projectId] });
    },
    onError: (e: unknown) => setError(e instanceof Error ? e.message : "Failed to queue AI extraction"),
  });

  return (
    <AppShell>
      <Box display="flex" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={2} mb={3}>
        <Box>
          <Typography variant="h4">Project Documents & Extraction</Typography>
          <Typography variant="body2" color="text.secondary">
            Upload PDF, Scanned PDF, DOCX, or XLSX files. Text and page numbers are extracted before AI requirement analysis.
          </Typography>
        </Box>
        <Button component={Link} href={`/projects/${projectId}/review`} variant="outlined">
          Review Extracted Requirements
        </Button>
      </Box>

      <Card sx={{ mb: 3 }}>
        <CardContent>
          <Typography variant="h6" gutterBottom>Upload Document</Typography>
          {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
          {uploadMsg && <Alert severity="info" sx={{ mb: 2 }}>{uploadMsg}</Alert>}
          <Grid container spacing={2} alignItems="center">
            <Grid size={{ xs: 12, md: 4 }}>
              <TextField
                label="Document Title (optional)"
                fullWidth
                size="small"
                value={title}
                onChange={(e) => setTitle(e.target.value)}
              />
            </Grid>
            <Grid size={{ xs: 12, md: 3 }}>
              <TextField
                select
                label="Category"
                fullWidth
                size="small"
                value={category}
                onChange={(e) => setCategory(e.target.value as DocumentCategory)}
              >
                {CATEGORIES.map((c) => (
                  <MenuItem key={c} value={c}>{c.replace(/([A-Z])/g, " $1").trim()}</MenuItem>
                ))}
              </TextField>
            </Grid>
            <Grid size={{ xs: 12, md: 3 }}>
              <Button variant="outlined" component="label" fullWidth startIcon={<UploadFileIcon />}>
                {file ? file.name : "Choose PDF / DOCX / XLSX"}
                <input
                  type="file"
                  hidden
                  accept=".pdf,.docx,.xlsx"
                  onChange={(e) => setFile(e.target.files?.[0] || null)}
                />
              </Button>
            </Grid>
            <Grid size={{ xs: 12, md: 2 }}>
              <Button
                variant="contained"
                fullWidth
                disabled={!file || uploadMutation.isPending}
                onClick={() => uploadMutation.mutate()}
              >
                {uploadMutation.isPending ? "Uploading..." : "Upload"}
              </Button>
            </Grid>
          </Grid>
        </CardContent>
      </Card>

      <Card>
        <CardContent>
          <Typography variant="h6" gutterBottom>Document Repository & Processing Status</Typography>
          {isLoading ? (
            <CircularProgress />
          ) : docs.length === 0 ? (
            <Typography variant="body2" color="text.secondary">No documents uploaded yet.</Typography>
          ) : (
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>Document</TableCell>
                  <TableCell>Category</TableCell>
                  <TableCell>Version</TableCell>
                  <TableCell>Pages</TableCell>
                  <TableCell>Status</TableCell>
                  <TableCell align="right">Actions</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {docs.map((d) => (
                  <TableRow key={d.id} hover>
                    <TableCell>
                      <Link href={`/projects/${projectId}/documents/${d.id}`} style={{ fontWeight: 600, color: "#1D4ED8", textDecoration: "none" }}>
                        {d.title}
                      </Link>
                      <Typography variant="caption" color="text.secondary" display="block">
                        {d.latestFileName}
                      </Typography>
                    </TableCell>
                    <TableCell>{d.category.replace(/([A-Z])/g, " $1").trim()}</TableCell>
                    <TableCell>v{d.currentVersionNumber}</TableCell>
                    <TableCell>{d.latestPageCount ?? "—"}</TableCell>
                    <TableCell><StatusChip value={d.latestProcessingStatus || "Uploaded"} /></TableCell>
                    <TableCell align="right">
                      <Box display="flex" justifyContent="flex-end" gap={1}>
                        <Button component={Link} href={`/projects/${projectId}/documents/${d.id}`} size="small" variant="outlined">
                          Viewer
                        </Button>
                        {d.latestProcessingStatus === "Extracted" && d.currentVersionId && (
                          <Button
                            size="small"
                            variant="contained"
                            startIcon={<AutoAwesomeIcon />}
                            onClick={() => aiExtractMutation.mutate(d)}
                            disabled={aiExtractMutation.isPending}
                          >
                            Extract Requirements
                          </Button>
                        )}
                      </Box>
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
