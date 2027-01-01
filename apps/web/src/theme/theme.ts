"use client";

import { createTheme } from "@mui/material/styles";

export const pciTheme = createTheme({
  palette: {
    mode: "light",
    primary: {
      main: "#1D4ED8", // restrained blue accent
      dark: "#1E40AF",
      light: "#3B82F6",
    },
    secondary: {
      main: "#0F172A", // dark navy
    },
    success: {
      main: "#15803D", // green for approved
    },
    warning: {
      main: "#B45309", // amber for pending
    },
    error: {
      main: "#B91C1C", // red for overdue / rejected
    },
    background: {
      default: "#F8FAFC",
      paper: "#FFFFFF",
    },
    text: {
      primary: "#0F172A",
      secondary: "#475569",
    },
  },
  typography: {
    fontFamily: "'Inter', -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif",
    h4: { fontWeight: 700, letterSpacing: "-0.02em" },
    h5: { fontWeight: 700, letterSpacing: "-0.01em" },
    h6: { fontWeight: 600 },
  },
  shape: {
    borderRadius: 8,
  },
  components: {
    MuiButton: {
      styleOverrides: {
        root: { textTransform: "none", fontWeight: 600 },
      },
    },
    MuiCard: {
      defaultProps: { elevation: 0 },
      styleOverrides: {
        root: { border: "1px solid #E2E8F0" },
      },
    },
    MuiPaper: {
      defaultProps: { elevation: 0 },
    },
  },
});
