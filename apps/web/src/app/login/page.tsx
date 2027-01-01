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
  Tab,
  Tabs,
  TextField,
  Typography,
} from "@mui/material";
import { apiFetch } from "@/lib/api";
import { useAuth } from "@/lib/auth-context";
import type { AuthResponse } from "@/types/pci";

const loginSchema = z.object({
  email: z.string().email("Valid email required"),
  password: z.string().min(1, "Password required"),
});

const registerSchema = z.object({
  fullName: z.string().min(2, "Full name required"),
  email: z.string().email("Valid email required"),
  password: z
    .string()
    .min(10, "At least 10 characters")
    .regex(/[A-Z]/, "Must include uppercase letter")
    .regex(/[a-z]/, "Must include lowercase letter")
    .regex(/[0-9]/, "Must include a digit"),
  jobTitle: z.string().optional(),
  organizationName: z.string().min(2, "Organization name required"),
});

export default function LoginPage() {
  const [tab, setTab] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const [resetEmail, setResetEmail] = useState("");
  const [resetToken, setResetToken] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const { applyAuthResponse, locale, setLocale, t } = useAuth();
  const router = useRouter();

  const loginForm = useForm<z.infer<typeof loginSchema>>({
    resolver: zodResolver(loginSchema),
    defaultValues: { email: "", password: "" },
  });

  const regForm = useForm<z.infer<typeof registerSchema>>({
    resolver: zodResolver(registerSchema),
    defaultValues: { fullName: "", email: "", password: "", jobTitle: "", organizationName: "" },
  });

  const onLogin = async (values: z.infer<typeof loginSchema>) => {
    setError(null);
    try {
      const resp = await apiFetch<AuthResponse>("/api/v1/auth/login", {
        method: "POST",
        body: JSON.stringify(values),
      });
      applyAuthResponse(resp);
      router.replace("/");
    } catch (e: unknown) {
      setError(e instanceof Error ? e.message : "Login failed");
    }
  };

  const onRegister = async (values: z.infer<typeof registerSchema>) => {
    setError(null);
    try {
      const resp = await apiFetch<AuthResponse>("/api/v1/auth/register", {
        method: "POST",
        body: JSON.stringify(values),
      });
      applyAuthResponse(resp);
      router.replace("/");
    } catch (e: unknown) {
      setError(e instanceof Error ? e.message : "Registration failed");
    }
  };

  const handleRequestReset = async () => {
    setError(null);
    setInfo(null);
    try {
      const res = await apiFetch<{ message: string; devResetToken?: string }>(
        "/api/v1/auth/forgot-password",
        { method: "POST", body: JSON.stringify({ email: resetEmail }) }
      );
      setInfo(res.devResetToken ? `${res.message} (Dev token: ${res.devResetToken})` : res.message);
      if (res.devResetToken) setResetToken(res.devResetToken);
    } catch (e: unknown) {
      setError(e instanceof Error ? e.message : "Request failed");
    }
  };

  const handleCompleteReset = async () => {
    setError(null);
    setInfo(null);
    try {
      await apiFetch("/api/v1/auth/reset-password", {
        method: "POST",
        body: JSON.stringify({ email: resetEmail, token: resetToken, newPassword }),
      });
      setInfo("Password updated. You may now sign in.");
      setTab(0);
    } catch (e: unknown) {
      setError(e instanceof Error ? e.message : "Reset failed");
    }
  };

  return (
    <Box
      sx={{
        minHeight: "100vh",
        bgcolor: "#0F172A",
        display: "flex",
        alignItems: "center",
        justifyContent: "center",
        p: 2,
      }}
    >
      <Card sx={{ maxWidth: 460, width: "100%" }}>
        <CardContent sx={{ p: 4 }}>
          <Box display="flex" justifyContent="space-between" alignItems="flex-start" gap={1}>
            <Typography variant="h5" gutterBottom>
              {t("app.title")}
            </Typography>
            <Button
              size="small"
              variant="outlined"
              data-testid="login-locale-switcher"
              onClick={() => setLocale(locale === "en" ? "ne" : "en", false)}
              sx={{ minWidth: 80, textTransform: "none", fontWeight: 600 }}
            >
              {locale === "en" ? "नेपाली" : "English"}
            </Button>
          </Box>
          <Typography variant="body2" color="text.secondary" mb={2}>
            {t("login.subtitle")}
          </Typography>

          <Tabs value={tab} onChange={(_, v) => { setTab(v); setError(null); setInfo(null); }} sx={{ mb: 3 }}>
            <Tab label={t("login.tabSignIn")} />
            <Tab label={t("login.tabRegister")} />
            <Tab label={t("login.tabReset")} />
          </Tabs>

          {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
          {info && <Alert severity="info" sx={{ mb: 2 }}>{info}</Alert>}

          {tab === 0 && (
            <Box component="form" onSubmit={loginForm.handleSubmit(onLogin)} display="flex" flexDirection="column" gap={2}>
              <TextField
                label={t("login.email")}
                fullWidth
                {...loginForm.register("email")}
                error={!!loginForm.formState.errors.email}
                helperText={loginForm.formState.errors.email?.message}
              />
              <TextField
                label={t("login.password")}
                type="password"
                fullWidth
                {...loginForm.register("password")}
                error={!!loginForm.formState.errors.password}
                helperText={loginForm.formState.errors.password?.message}
              />
              <Button type="submit" variant="contained" size="large" disabled={loginForm.formState.isSubmitting}>
                {loginForm.formState.isSubmitting ? t("login.signingInBtn") : t("login.signInBtn")}
              </Button>
            </Box>
          )}

          {tab === 1 && (
            <Box component="form" onSubmit={regForm.handleSubmit(onRegister)} display="flex" flexDirection="column" gap={2}>
              <TextField
                label={t("login.fullName")}
                fullWidth
                {...regForm.register("fullName")}
                error={!!regForm.formState.errors.fullName}
                helperText={regForm.formState.errors.fullName?.message}
              />
              <TextField
                label={t("login.orgName")}
                placeholder="e.g. Himalayan Infrastructure Pvt. Ltd."
                fullWidth
                {...regForm.register("organizationName")}
                error={!!regForm.formState.errors.organizationName}
                helperText={regForm.formState.errors.organizationName?.message}
              />
              <TextField label={t("login.jobTitle")} fullWidth {...regForm.register("jobTitle")} />
              <TextField
                label={t("login.workEmail")}
                fullWidth
                {...regForm.register("email")}
                error={!!regForm.formState.errors.email}
                helperText={regForm.formState.errors.email?.message}
              />
              <TextField
                label={t("login.passwordRules")}
                type="password"
                fullWidth
                {...regForm.register("password")}
                error={!!regForm.formState.errors.password}
                helperText={regForm.formState.errors.password?.message}
              />
              <Button type="submit" variant="contained" size="large" disabled={regForm.formState.isSubmitting}>
                {regForm.formState.isSubmitting ? t("login.creatingBtn") : t("login.createBtn")}
              </Button>
            </Box>
          )}

          {tab === 2 && (
            <Box display="flex" flexDirection="column" gap={2}>
              <TextField label={t("login.accountEmail")} value={resetEmail} onChange={(e) => setResetEmail(e.target.value)} fullWidth />
              <Button variant="outlined" onClick={handleRequestReset}>
                {t("login.requestResetBtn")}
              </Button>
              <TextField label={t("login.resetToken")} value={resetToken} onChange={(e) => setResetToken(e.target.value)} fullWidth />
              <TextField
                label={t("login.newPassword")}
                type="password"
                value={newPassword}
                onChange={(e) => setNewPassword(e.target.value)}
                fullWidth
              />
              <Button variant="contained" onClick={handleCompleteReset}>
                {t("login.updatePasswordBtn")}
              </Button>
            </Box>
          )}
        </CardContent>
      </Card>
    </Box>
  );
}
