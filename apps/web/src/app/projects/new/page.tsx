"use client";

import React, { useState } from "react";
import { useRouter } from "next/navigation";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { zodResolver } from "@hookform/resolvers/zod";
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Grid2 as Grid,
  MenuItem,
  TextField,
  Typography,
} from "@mui/material";
import { AppShell } from "@/components/AppShell";
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { Project } from "@/types/pci";

const schema = z.object({
  name: z.string().min(3, "Project name required"),
  code: z.string().min(2).regex(/^[A-Za-z0-9\-_]+$/, "Alphanumeric, hyphen, or underscore only"),
  clientOrEmployer: z.string().min(2, "Client/Employer required"),
  contractor: z.string().min(2, "Contractor required"),
  consultant: z.string().optional(),
  location: z.string().min(2, "Location required"),
  projectType: z.enum(["Road", "Bridge", "Hydropower", "Irrigation", "Building", "OtherInfrastructure"]),
  contractNumber: z.string().min(2, "Contract number required"),
  contractValue: z.string().optional(),
  currency: z.string().min(2),
  startDate: z.string().optional(),
  completionDate: z.string().optional(),
});

export default function NewProjectPage() {
  const { activeOrg } = useAuth();
  const router = useRouter();
  const [error, setError] = useState<string | null>(null);

  const form = useForm<z.infer<typeof schema>>({
    resolver: zodResolver(schema),
    defaultValues: {
      name: "",
      code: "",
      clientOrEmployer: "",
      contractor: "",
      consultant: "",
      location: "",
      projectType: "Road",
      contractNumber: "",
      contractValue: "",
      currency: "NPR",
      startDate: "",
      completionDate: "",
    },
  });

  const onSubmit = async (values: z.infer<typeof schema>) => {
    if (!activeOrg) return;
    setError(null);
    try {
      const created = await apiFetch<Project>(`/api/v1/orgs/${activeOrg.organizationId}/projects`, {
        method: "POST",
        body: JSON.stringify({
          ...values,
          consultant: values.consultant || null,
          contractValue: values.contractValue ? Number(values.contractValue) : null,
          startDate: values.startDate || null,
          completionDate: values.completionDate || null,
        }),
      });
      router.push(`/projects/${created.id}`);
    } catch (e: unknown) {
      setError(e instanceof Error ? e.message : "Failed to create project");
    }
  };

  return (
    <AppShell>
      <Typography variant="h4" gutterBottom>Create Infrastructure Project</Typography>
      <Card sx={{ maxWidth: 900 }}>
        <CardContent sx={{ p: 3 }}>
          {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
          <Box component="form" onSubmit={form.handleSubmit(onSubmit)}>
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, md: 8 }}>
                <TextField label="Project Name" fullWidth {...form.register("name")} error={!!form.formState.errors.name} helperText={form.formState.errors.name?.message} />
              </Grid>
              <Grid size={{ xs: 12, md: 4 }}>
                <TextField label="Project Code" placeholder="e.g. MPH-L2" fullWidth {...form.register("code")} error={!!form.formState.errors.code} helperText={form.formState.errors.code?.message} />
              </Grid>
              <Grid size={{ xs: 12, md: 6 }}>
                <TextField label="Client / Employer" placeholder="e.g. Department of Roads" fullWidth {...form.register("clientOrEmployer")} error={!!form.formState.errors.clientOrEmployer} helperText={form.formState.errors.clientOrEmployer?.message} />
              </Grid>
              <Grid size={{ xs: 12, md: 6 }}>
                <TextField label="Contractor" fullWidth {...form.formState.errors.contractor && { error: true }} {...form.register("contractor")} helperText={form.formState.errors.contractor?.message} />
              </Grid>
              <Grid size={{ xs: 12, md: 6 }}>
                <TextField label="Consultant (optional)" fullWidth {...form.register("consultant")} />
              </Grid>
              <Grid size={{ xs: 12, md: 6 }}>
                <TextField label="Project Location" placeholder="e.g. Tanahun, Gandaki Province" fullWidth {...form.register("location")} error={!!form.formState.errors.location} helperText={form.formState.errors.location?.message} />
              </Grid>
              <Grid size={{ xs: 12, md: 4 }}>
                <TextField select label="Project Type" fullWidth defaultValue="Road" {...form.register("projectType")}>
                  <MenuItem value="Road">Road</MenuItem>
                  <MenuItem value="Bridge">Bridge</MenuItem>
                  <MenuItem value="Hydropower">Hydropower</MenuItem>
                  <MenuItem value="Irrigation">Irrigation</MenuItem>
                  <MenuItem value="Building">Building</MenuItem>
                  <MenuItem value="OtherInfrastructure">Other Infrastructure</MenuItem>
                </TextField>
              </Grid>
              <Grid size={{ xs: 12, md: 4 }}>
                <TextField label="Contract Number" fullWidth {...form.register("contractNumber")} error={!!form.formState.errors.contractNumber} helperText={form.formState.errors.contractNumber?.message} />
              </Grid>
              <Grid size={{ xs: 8, md: 2.5 }}>
                <TextField label="Contract Value" type="number" fullWidth {...form.register("contractValue")} />
              </Grid>
              <Grid size={{ xs: 4, md: 1.5 }}>
                <TextField label="Currency" fullWidth {...form.register("currency")} />
              </Grid>
              <Grid size={{ xs: 12, md: 6 }}>
                <TextField label="Start Date" type="date" fullWidth InputLabelProps={{ shrink: true }} {...form.register("startDate")} />
              </Grid>
              <Grid size={{ xs: 12, md: 6 }}>
                <TextField label="Completion Date" type="date" fullWidth InputLabelProps={{ shrink: true }} {...form.register("completionDate")} />
              </Grid>
              <Grid size={{ xs: 12 }}>
                <Box display="flex" gap={2} mt={1}>
                  <Button type="submit" variant="contained" size="large" disabled={form.formState.isSubmitting}>
                    {form.formState.isSubmitting ? "Creating..." : "Create Project"}
                  </Button>
                  <Button variant="outlined" onClick={() => router.back()}>Cancel</Button>
                </Box>
              </Grid>
            </Grid>
          </Box>
        </CardContent>
      </Card>
    </AppShell>
  );
}
