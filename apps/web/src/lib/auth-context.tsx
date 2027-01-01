"use client";

import React, { createContext, useContext, useEffect, useState, useCallback } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { ThemeProvider, CssBaseline } from "@mui/material";
import { pciTheme } from "@/theme/theme";
import {
  apiFetch,
  clearStoredTokens,
  getStoredActiveOrgId,
  getStoredTokens,
  setStoredActiveOrgId,
  setStoredTokens,
} from "@/lib/api";
import {
  LOCALE_STORAGE_KEY,
  normalizeLocale,
  toBackendLocaleTag,
  translate,
  translateStatus,
  type AppLocale,
  type TranslationKey,
} from "@/lib/i18n";
import type { AuthResponse, OrganizationMembership, UserProfile } from "@/types/pci";

interface AuthContextValue {
  user: UserProfile | null;
  activeOrg: OrganizationMembership | null;
  loading: boolean;
  locale: AppLocale;
  setLocale: (locale: AppLocale, persistToServer?: boolean) => Promise<void>;
  t: (key: TranslationKey) => string;
  tStatus: (status: string) => string;
  setActiveOrgId: (orgId: string) => void;
  applyAuthResponse: (resp: AuthResponse) => void;
  refreshProfile: () => Promise<void>;
  logout: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error("useAuth must be used within AppProviders");
  return ctx;
}

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 15_000,
      retry: 1,
    },
  },
});

export function AppProviders({ children }: { children: React.ReactNode }) {
  const [user, setUser] = useState<UserProfile | null>(null);
  const [activeOrgId, setActiveOrgIdState] = useState<string | null>(null);
  const [locale, setLocaleState] = useState<AppLocale>("en");
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    if (typeof window !== "undefined") {
      const saved = window.localStorage.getItem(LOCALE_STORAGE_KEY);
      if (saved) setLocaleState(normalizeLocale(saved));
    }
  }, []);

  const refreshProfile = useCallback(async () => {
    const { accessToken } = getStoredTokens();
    if (!accessToken) {
      setUser(null);
      setLoading(false);
      return;
    }
    try {
      const profile = await apiFetch<UserProfile>("/api/v1/auth/me");
      setUser(profile);
      if (profile.preferredLanguage) {
        const nextLocale = normalizeLocale(profile.preferredLanguage);
        setLocaleState(nextLocale);
        if (typeof window !== "undefined") {
          window.localStorage.setItem(LOCALE_STORAGE_KEY, nextLocale);
        }
      }
      const storedOrg = getStoredActiveOrgId();
      if (storedOrg && profile.organizations.some((o) => o.organizationId === storedOrg)) {
        setActiveOrgIdState(storedOrg);
      } else if (profile.organizations.length > 0) {
        setActiveOrgIdState(profile.organizations[0].organizationId);
        setStoredActiveOrgId(profile.organizations[0].organizationId);
      }
    } catch {
      clearStoredTokens();
      setUser(null);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    refreshProfile();
  }, [refreshProfile]);

  useEffect(() => {
    if (typeof document !== "undefined") {
      document.documentElement.lang = toBackendLocaleTag(locale);
    }
  }, [locale]);

  const setLocale = async (nextLocale: AppLocale, persistToServer = true) => {
    setLocaleState(nextLocale);
    if (typeof window !== "undefined") {
      window.localStorage.setItem(LOCALE_STORAGE_KEY, nextLocale);
    }
    if (persistToServer && user) {
      try {
        const updated = await apiFetch<UserProfile>("/api/v1/auth/me", {
          method: "PUT",
          body: JSON.stringify({
            fullName: user.fullName,
            phoneNumber: user.phoneNumber ?? null,
            jobTitle: user.jobTitle ?? null,
            preferredLanguage: toBackendLocaleTag(nextLocale),
          }),
        });
        setUser(updated);
      } catch {
        // Keep local language selection even if background profile update fails
      }
    }
  };

  const t = useCallback((key: TranslationKey) => translate(locale, key), [locale]);
  const tStatus = useCallback((status: string) => translateStatus(locale, status), [locale]);

  const setActiveOrgId = (orgId: string) => {
    setActiveOrgIdState(orgId);
    setStoredActiveOrgId(orgId);
    queryClient.invalidateQueries();
  };

  const applyAuthResponse = (resp: AuthResponse) => {
    setStoredTokens(resp.accessToken, resp.refreshToken);
    setUser(resp.user);
    if (resp.user.preferredLanguage) {
      const nextLocale = normalizeLocale(resp.user.preferredLanguage);
      setLocaleState(nextLocale);
      if (typeof window !== "undefined") {
        window.localStorage.setItem(LOCALE_STORAGE_KEY, nextLocale);
      }
    }
    if (resp.user.organizations.length > 0) {
      const id = resp.user.organizations[0].organizationId;
      setActiveOrgIdState(id);
      setStoredActiveOrgId(id);
    }
  };

  const logout = async () => {
    const { refreshToken } = getStoredTokens();
    try {
      if (refreshToken) {
        await apiFetch("/api/v1/auth/logout", {
          method: "POST",
          body: JSON.stringify({ refreshToken }),
        });
      }
    } catch {
      // ignore
    } finally {
      clearStoredTokens();
      setUser(null);
      setActiveOrgIdState(null);
      queryClient.clear();
    }
  };

  const activeOrg =
    user?.organizations.find((o) => o.organizationId === activeOrgId) ||
    user?.organizations[0] ||
    null;

  return (
    <QueryClientProvider client={queryClient}>
      <ThemeProvider theme={pciTheme}>
        <CssBaseline />
        <AuthContext.Provider
          value={{
            user,
            activeOrg,
            loading,
            locale,
            setLocale,
            t,
            tStatus,
            setActiveOrgId,
            applyAuthResponse,
            refreshProfile,
            logout,
          }}
        >
          {children}
        </AuthContext.Provider>
      </ThemeProvider>
    </QueryClientProvider>
  );
}
