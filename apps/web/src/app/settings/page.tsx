"use client";

import React, { useEffect, useState } from "react";
import { Alert, Button, Card, CardContent, Grid2 as Grid, MenuItem, TextField, Typography } from "@mui/material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import { normalizeLocale, type TranslationKey } from "@/lib/i18n";
import type { Organization } from "@/types/pci";

export default function OrganizationSettingsPage() {
  const { activeOrg, setLocale, t } = useAuth();
  const qc = useQueryClient();
  const [name, setName] = useState("");
  const [regNo, setRegNo] = useState("");
  const [preferredLocale, setPreferredLocale] = useState("en-NP");
  const [msgKey, setMsgKey] = useState<TranslationKey | null>(null);
  const [error, setError] = useState<string | null>(null);

  const { data: org } = useQuery({
    queryKey: ["org-detail", activeOrg?.organizationId],
    queryFn: () => apiFetch<Organization>(`/api/v1/orgs/${activeOrg!.organizationId}`),
    enabled: Boolean(activeOrg),
  });

  useEffect(() => {
    if (org) {
      setName(org.name);
      setRegNo(org.registrationNumber || "");
      setPreferredLocale(org.preferredLocale || "en-NP");
    }
  }, [org]);

  const saveMutation = useMutation({
    mutationFn: () =>
      apiFetch(`/api/v1/orgs/${activeOrg!.organizationId}`, {
        method: "PUT",
        body: JSON.stringify({
          name,
          registrationNumber: regNo || null,
          country: org?.country || "Nepal",
          preferredLocale,
        }),
      }),
    onSuccess: async () => {
      await setLocale(normalizeLocale(preferredLocale));
      setMsgKey("settings.saved");
      setError(null);
      qc.invalidateQueries({ queryKey: ["org-detail", activeOrg?.organizationId] });
    },
    onError: (e: unknown) => setError(e instanceof Error ? e.message : t("settings.saveFailed")),
  });

  const seedMutation = useMutation({
    mutationFn: () => apiFetch(`/api/v1/orgs/${activeOrg!.organizationId}/seed-demo`, { method: "POST" }),
    onSuccess: () => {
      setMsgKey("settings.seedSuccess");
      qc.invalidateQueries();
    },
  });

  return (
    <AppShell>
      <Typography variant="h4" gutterBottom>{t("settings.title")}</Typography>
      {msgKey && <Alert severity="success" sx={{ mb: 2 }}>{t(msgKey)}</Alert>}
      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}

      <Grid container spacing={3}>
        <Grid size={{ xs: 12, md: 6 }}>
          <Card>
            <CardContent sx={{ display: "flex", flexDirection: "column", gap: 2 }}>
              <Typography variant="h6">{t("settings.profile")}</Typography>
              <TextField label={t("settings.orgName")} value={name} onChange={(e) => setName(e.target.value)} fullWidth />
              <TextField label={t("settings.regNo")} value={regNo} onChange={(e) => setRegNo(e.target.value)} fullWidth />
              <TextField
                select
                label={t("settings.localeLabel")}
                value={preferredLocale}
                onChange={(e) => setPreferredLocale(e.target.value)}
                fullWidth
              >
                <MenuItem value="en-NP">{t("settings.localeEn")}</MenuItem>
                <MenuItem value="ne-NP">{t("settings.localeNe")}</MenuItem>
              </TextField>
              <Button variant="contained" onClick={() => saveMutation.mutate()} disabled={saveMutation.isPending}>
                {t("settings.saveChanges")}
              </Button>
            </CardContent>
          </Card>
        </Grid>

        <Grid size={{ xs: 12, md: 6 }}>
          <Card>
            <CardContent>
              <Typography variant="h6" gutterBottom>{t("settings.demoTitle")}</Typography>
              <Typography variant="body2" color="text.secondary" mb={2}>
                {t("settings.demoDesc")}
              </Typography>
              <Button variant="outlined" onClick={() => seedMutation.mutate()} disabled={seedMutation.isPending}>
                {t("settings.seedDemoBtn")}
              </Button>
            </CardContent>
          </Card>
        </Grid>
      </Grid>
    </AppShell>
  );
}
