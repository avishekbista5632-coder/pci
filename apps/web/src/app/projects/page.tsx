"use client";

import React from "react";
import Link from "next/link";
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  CircularProgress,
  Grid2 as Grid,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import { useQuery } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { StatusChip } from "@/components/StatusChip";
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { Project } from "@/types/pci";

export default function ProjectsListPage() {
  const { activeOrg } = useAuth();
  const { data: projects = [], isLoading, error } = useQuery({
    queryKey: ["projects", activeOrg?.organizationId],
    queryFn: () => apiFetch<Project[]>(`/api/v1/orgs/${activeOrg!.organizationId}/projects`),
    enabled: Boolean(activeOrg),
  });

  return (
    <AppShell>
      <Box display="flex" justifyContent="space-between" alignItems="center" mb={3}>
        <Box>
          <Typography variant="h4">Infrastructure Projects</Typography>
          <Typography variant="body2" color="text.secondary">
            Manage contract metadata, document repositories, and compliance registers by project.
          </Typography>
        </Box>
        <Button component={Link} href="/projects/new" variant="contained" startIcon={<AddIcon />}>
          Create Project
        </Button>
      </Box>

      {isLoading && <CircularProgress />}
      {error && <Alert severity="error">Failed to load projects.</Alert>}

      {!isLoading && projects.length === 0 && (
        <Card>
          <CardContent sx={{ p: 4, textAlign: "center" }}>
            <Typography variant="h6" gutterBottom>No projects found</Typography>
            <Typography variant="body2" color="text.secondary" mb={2}>
              Create a project to begin uploading contract documents and tracking compliance.
            </Typography>
            <Button component={Link} href="/projects/new" variant="contained">Create Project</Button>
          </CardContent>
        </Card>
      )}

      <Grid container spacing={2.5}>
        {projects.map((p) => (
          <Grid key={p.id} size={{ xs: 12, md: 6, lg: 4 }}>
            <Card sx={{ height: "100%", display: "flex", flexDirection: "column" }}>
              <CardContent sx={{ flexGrow: 1 }}>
                <Box display="flex" justifyContent="space-between" alignItems="center" mb={1}>
                  <Chip label={p.code} size="small" color="primary" />
                  <Box display="flex" gap={0.5}>
                    {p.isSeededDemo && <Chip label="DEMO DATA" size="small" color="warning" />}
                    <StatusChip value={p.status} />
                  </Box>
                </Box>
                <Typography variant="h6" gutterBottom>{p.name}</Typography>
                <Typography variant="body2" color="text.secondary" gutterBottom>
                  {p.projectType} • {p.location}
                </Typography>
                <Typography variant="caption" color="text.secondary" display="block">
                  Employer: {p.clientOrEmployer}
                </Typography>
                <Typography variant="caption" color="text.secondary" display="block">
                  Contractor: {p.contractor}
                </Typography>
                <Typography variant="caption" color="text.secondary" display="block" mb={2}>
                  Contract No: {p.contractNumber}
                </Typography>
                <Button component={Link} href={`/projects/${p.id}`} variant="outlined" fullWidth>
                  Open Project Workspace
                </Button>
              </CardContent>
            </Card>
          </Grid>
        ))}
      </Grid>
    </AppShell>
  );
}
