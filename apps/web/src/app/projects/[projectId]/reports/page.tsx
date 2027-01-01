"use client";

import React, { useState } from "react";
import { useParams } from "next/navigation";
import { Alert, Box, Button, Card, CardContent, Grid2 as Grid, Typography } from "@mui/material";
import PictureAsPdfIcon from "@mui/icons-material/PictureAsPdf";
import TableChartIcon from "@mui/icons-material/TableChart";
import { AppShell } from "@/components/AppShell";
import { apiDownload } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";

const REPORTS = [
  { type: "ProjectComplianceSummary", title: "1. Project Compliance Summary", desc: "Category-wise and overall compliance completion percentages." },
  { type: "OutstandingRequirements", title: "2. Outstanding Requirements", desc: "All active human-approved requirements not yet marked Approved." },
  { type: "OverdueRequirements", title: "3. Overdue Requirements", desc: "Requirements past their contractual or assigned due date." },
  { type: "EvidenceSubmissionReport", title: "4. Evidence Submission Report", desc: "All submitted evidence documents and human review decisions." },
  { type: "QualityDocumentationReport", title: "5. Quality Documentation Report", desc: "Document register with versions, processing status, and SHA-256 hashes." },
  { type: "RequirementSourceTraceability", title: "6. Requirement Source Traceability Report", desc: "Full mapping from requirements to source documents, pages, and clauses." },
  { type: "AuditHistory", title: "7. Audit History Report", desc: "Immutable chronological log of user and system actions." },
];

export default function ReportsPage() {
  const { projectId } = useParams<{ projectId: string }>();
  const { activeOrg } = useAuth();
  const [error, setError] = useState<string | null>(null);

  const downloadReport = async (reportType: string, format: "Pdf" | "Excel") => {
    if (!activeOrg) return;
    setError(null);
    try {
      const ext = format === "Pdf" ? "pdf" : "xlsx";
      await apiDownload(
        `/api/v1/orgs/${activeOrg.organizationId}/projects/${projectId}/reports/download?reportType=${reportType}&format=${format}`,
        `${reportType}.${ext}`
      );
    } catch (e: unknown) {
      setError(e instanceof Error ? e.message : "Failed to download report");
    }
  };

  return (
    <AppShell>
      <Typography variant="h4" gutterBottom>Compliance Reports</Typography>
      <Typography variant="body2" color="text.secondary" mb={3}>
        Generate downloadable PDF and Excel reports stamped with generation date, project identity, and report scope.
      </Typography>
      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}

      <Grid container spacing={2.5}>
        {REPORTS.map((r) => (
          <Grid key={r.type} size={{ xs: 12, md: 6 }}>
            <Card>
              <CardContent>
                <Typography variant="h6" gutterBottom>{r.title}</Typography>
                <Typography variant="body2" color="text.secondary" mb={2}>{r.desc}</Typography>
                <Box display="flex" gap={1.5}>
                  <Button variant="contained" size="small" startIcon={<PictureAsPdfIcon />} onClick={() => downloadReport(r.type, "Pdf")}>
                    Download PDF
                  </Button>
                  <Button variant="outlined" size="small" startIcon={<TableChartIcon />} onClick={() => downloadReport(r.type, "Excel")}>
                    Download Excel
                  </Button>
                </Box>
              </CardContent>
            </Card>
          </Grid>
        ))}
      </Grid>
    </AppShell>
  );
}
