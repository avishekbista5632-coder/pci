"use client";

import React, { useState } from "react";
import {
  Alert,
  Button,
  Card,
  CardContent,
  CircularProgress,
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
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { OrganizationMember, OrganizationRole } from "@/types/pci";

const ROLES: OrganizationRole[] = [
  "OrganizationAdmin",
  "ProjectManager",
  "ComplianceOfficer",
  "QualityEngineer",
  "SiteEngineer",
  "Viewer",
];

export default function TeamManagementPage() {
  const { activeOrg } = useAuth();
  const qc = useQueryClient();
  const [email, setEmail] = useState("");
  const [role, setRole] = useState<OrganizationRole>("SiteEngineer");
  const [error, setError] = useState<string | null>(null);

  const { data: members = [], isLoading } = useQuery({
    queryKey: ["org-members", activeOrg?.organizationId],
    queryFn: () => apiFetch<OrganizationMember[]>(`/api/v1/orgs/${activeOrg!.organizationId}/members`),
    enabled: Boolean(activeOrg),
  });

  const addMutation = useMutation({
    mutationFn: () =>
      apiFetch(`/api/v1/orgs/${activeOrg!.organizationId}/members`, {
        method: "POST",
        body: JSON.stringify({ email, role }),
      }),
    onSuccess: () => {
      setEmail("");
      setError(null);
      qc.invalidateQueries({ queryKey: ["org-members", activeOrg?.organizationId] });
    },
    onError: (e: unknown) => setError(e instanceof Error ? e.message : "Failed to add member"),
  });

  return (
    <AppShell>
      <Typography variant="h4" gutterBottom>Team & Role Management</Typography>
      <Typography variant="body2" color="text.secondary" mb={3}>
        Manage organization members and role-based permissions.
      </Typography>
      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}

      {activeOrg?.role === "OrganizationAdmin" && (
        <Card sx={{ mb: 3 }}>
          <CardContent sx={{ display: "flex", gap: 2, flexWrap: "wrap", alignItems: "center" }}>
            <TextField
              label="Registered User Email"
              size="small"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              sx={{ minWidth: 280 }}
            />
            <TextField select label="Role" size="small" value={role} onChange={(e) => setRole(e.target.value as OrganizationRole)} sx={{ minWidth: 200 }}>
              {ROLES.map((r) => (
                <MenuItem key={r} value={r}>{r.replace(/([A-Z])/g, " $1").trim()}</MenuItem>
              ))}
            </TextField>
            <Button variant="contained" disabled={!email || addMutation.isPending} onClick={() => addMutation.mutate()}>
              Add Member
            </Button>
          </CardContent>
        </Card>
      )}

      <Card>
        <CardContent>
          {isLoading ? (
            <CircularProgress />
          ) : (
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>Name</TableCell>
                  <TableCell>Email</TableCell>
                  <TableCell>Job Title</TableCell>
                  <TableCell>Role</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {members.map((m) => (
                  <TableRow key={m.membershipId}>
                    <TableCell>{m.fullName}</TableCell>
                    <TableCell>{m.email}</TableCell>
                    <TableCell>{m.jobTitle || "—"}</TableCell>
                    <TableCell>{m.role.replace(/([A-Z])/g, " $1").trim()}</TableCell>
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
