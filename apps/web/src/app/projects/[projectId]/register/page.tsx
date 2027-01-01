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
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  MenuItem,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { StatusChip } from "@/components/StatusChip";
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { RequirementCategory, RequirementListItem } from "@/types/pci";

const CATEGORIES: RequirementCategory[] = [
  "QualityAssurance",
  "QualityControl",
  "MaterialTesting",
  "EnvironmentalCompliance",
  "HealthAndSafety",
  "Documentation",
  "ProgressReporting",
  "FinancialAndContractual",
  "InspectionAndApproval",
  "CompletionAndHandover",
];

export default function ComplianceRegisterPage() {
  const { projectId } = useParams<{ projectId: string }>();
  const { activeOrg } = useAuth();
  const qc = useQueryClient();

  const [search, setSearch] = useState("");
  const [categoryFilter, setCategoryFilter] = useState("");
  const [openAdd, setOpenAdd] = useState(false);
  const [newTitle, setNewTitle] = useState("");
  const [newDesc, setNewDesc] = useState("");
  const [newCategory, setNewCategory] = useState<RequirementCategory>("QualityAssurance");
  const [newClause, setNewClause] = useState("");
  const [newDueDate, setNewDueDate] = useState("");

  const { data: items = [], isLoading, error } = useQuery({
    queryKey: ["requirements", activeOrg?.organizationId, projectId, search, categoryFilter],
    queryFn: () => {
      const params = new URLSearchParams({ verificationStatus: "HumanApproved" });
      if (search.trim()) params.set("search", search.trim());
      if (categoryFilter) params.set("category", categoryFilter);
      return apiFetch<RequirementListItem[]>(
        `/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/requirements?${params.toString()}`
      );
    },
    enabled: Boolean(activeOrg && projectId),
  });

  const createMutation = useMutation({
    mutationFn: () =>
      apiFetch(`/api/v1/orgs/${activeOrg!.organizationId}/projects/${projectId}/requirements`, {
        method: "POST",
        body: JSON.stringify({
          title: newTitle,
          description: newDesc,
          category: newCategory,
          clauseReference: newClause || null,
          dueDate: newDueDate || null,
        }),
      }),
    onSuccess: () => {
      setOpenAdd(false);
      setNewTitle("");
      setNewDesc("");
      setNewClause("");
      setNewDueDate("");
      qc.invalidateQueries({ queryKey: ["requirements", activeOrg?.organizationId, projectId] });
    },
  });

  return (
    <AppShell>
      <Box display="flex" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={2} mb={3}>
        <Box>
          <Typography variant="h4">Compliance Register</Typography>
          <Typography variant="body2" color="text.secondary">
            Human-verified contractual obligations, source traceability, owners, and evidence status.
          </Typography>
        </Box>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setOpenAdd(true)}>
          Add Requirement
        </Button>
      </Box>

      <Card sx={{ mb: 2.5 }}>
        <CardContent sx={{ display: "flex", gap: 2, flexWrap: "wrap" }}>
          <TextField
            label="Search code, title, or clause"
            size="small"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            sx={{ minWidth: 260 }}
          />
          <TextField
            select
            label="Category"
            size="small"
            value={categoryFilter}
            onChange={(e) => setCategoryFilter(e.target.value)}
            sx={{ minWidth: 220 }}
          >
            <MenuItem value="">All Categories</MenuItem>
            {CATEGORIES.map((c) => (
              <MenuItem key={c} value={c}>{c.replace(/([A-Z])/g, " $1").trim()}</MenuItem>
            ))}
          </TextField>
        </CardContent>
      </Card>

      {isLoading && <CircularProgress />}
      {error && <Alert severity="error">Failed to load compliance register.</Alert>}

      {!isLoading && (
        <Card>
          <CardContent sx={{ overflowX: "auto" }}>
            {items.length === 0 ? (
              <Typography variant="body2" color="text.secondary">
                No approved requirements in the register yet. Review AI extractions or add a requirement manually.
              </Typography>
            ) : (
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell>ID</TableCell>
                    <TableCell>Requirement Title</TableCell>
                    <TableCell>Category</TableCell>
                    <TableCell>Source / Page / Clause</TableCell>
                    <TableCell>Owner</TableCell>
                    <TableCell>Due Date</TableCell>
                    <TableCell>Evidence</TableCell>
                    <TableCell>Status</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {items.map((r) => (
                    <TableRow key={r.id} hover>
                      <TableCell>
                        <Link href={`/projects/${projectId}/requirements/${r.id}`} style={{ fontWeight: 700, color: "#1D4ED8", textDecoration: "none" }}>
                          {r.requirementCode}
                        </Link>
                      </TableCell>
                      <TableCell>
                        <Link href={`/projects/${projectId}/requirements/${r.id}`} style={{ color: "#0F172A", textDecoration: "none", fontWeight: 500 }}>
                          {r.title}
                        </Link>
                      </TableCell>
                      <TableCell>{r.category.replace(/([A-Z])/g, " $1").trim()}</TableCell>
                      <TableCell>
                        {r.sourceDocumentTitle ? (
                          <Typography variant="caption">
                            {r.sourceDocumentTitle} • p.{r.sourcePageNumber ?? "—"} ({r.clauseReference ?? "—"})
                          </Typography>
                        ) : (
                          "Manual"
                        )}
                      </TableCell>
                      <TableCell>{r.responsiblePersonName || "Unassigned"}</TableCell>
                      <TableCell>{r.dueDate || "—"}</TableCell>
                      <TableCell>
                        <Chip label={`${r.approvedEvidenceCount}/${r.evidenceCount} approved`} size="small" variant="outlined" />
                      </TableCell>
                      <TableCell><StatusChip value={r.status} /></TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
          </CardContent>
        </Card>
      )}

      <Dialog open={openAdd} onClose={() => setOpenAdd(false)} maxWidth="sm" fullWidth>
        <DialogTitle>Add Compliance Requirement</DialogTitle>
        <DialogContent sx={{ display: "flex", flexDirection: "column", gap: 2, pt: "12px !important" }}>
          <TextField label="Title" required fullWidth value={newTitle} onChange={(e) => setNewTitle(e.target.value)} />
          <TextField label="Description" required multiline rows={3} fullWidth value={newDesc} onChange={(e) => setNewDesc(e.target.value)} />
          <TextField select label="Category" fullWidth value={newCategory} onChange={(e) => setNewCategory(e.target.value as RequirementCategory)}>
            {CATEGORIES.map((c) => (
              <MenuItem key={c} value={c}>{c.replace(/([A-Z])/g, " $1").trim()}</MenuItem>
            ))}
          </TextField>
          <TextField label="Clause Reference (optional)" fullWidth value={newClause} onChange={(e) => setNewClause(e.target.value)} />
          <TextField label="Due Date (optional)" type="date" InputLabelProps={{ shrink: true }} fullWidth value={newDueDate} onChange={(e) => setNewDueDate(e.target.value)} />
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setOpenAdd(false)}>Cancel</Button>
          <Button variant="contained" onClick={() => createMutation.mutate()} disabled={!newTitle || !newDesc || createMutation.isPending}>
            Save Requirement
          </Button>
        </DialogActions>
      </Dialog>
    </AppShell>
  );
}
