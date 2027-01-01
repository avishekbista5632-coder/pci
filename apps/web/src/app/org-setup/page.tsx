"use client";

import React, { useState } from "react";
import { useRouter } from "next/navigation";
import { Alert, Box, Button, Card, CardContent, TextField, Typography } from "@mui/material";
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { Organization } from "@/types/pci";

export default function OrgSetupPage() {
  const [name, setName] = useState("");
  const [registrationNumber, setRegistrationNumber] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const { refreshProfile, setActiveOrgId } = useAuth();
  const router = useRouter();

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    setSubmitting(true);
    try {
      const org = await apiFetch<Organization>("/api/v1/orgs", {
        method: "POST",
        body: JSON.stringify({
          name,
          registrationNumber: registrationNumber || null,
          country: "Nepal",
          preferredLocale: "en-NP",
        }),
      });
      await refreshProfile();
      setActiveOrgId(org.id);
      router.replace("/");
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to create organization");
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Box sx={{ minHeight: "100vh", bgcolor: "background.default", display: "flex", alignItems: "center", justifyContent: "center", p: 2 }}>
      <Card sx={{ maxWidth: 480, width: "100%" }}>
        <CardContent sx={{ p: 4 }}>
          <Typography variant="h5" gutterBottom>Set Up Your Organization</Typography>
          <Typography variant="body2" color="text.secondary" mb={3}>
            Create an organization to manage infrastructure projects, compliance registers, and team permissions.
          </Typography>
          {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
          <Box component="form" onSubmit={handleSubmit} display="flex" flexDirection="column" gap={2}>
            <TextField label="Organization Name" required value={name} onChange={(e) => setName(e.target.value)} />
            <TextField label="Company / Contractor Registration No. (optional)" value={registrationNumber} onChange={(e) => setRegistrationNumber(e.target.value)} />
            <Button type="submit" variant="contained" size="large" disabled={submitting}>
              {submitting ? "Creating..." : "Create Organization"}
            </Button>
          </Box>
        </CardContent>
      </Card>
    </Box>
  );
}
