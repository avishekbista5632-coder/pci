import type { Metadata } from "next";
import { AppProviders } from "@/lib/auth-context";

export const metadata: Metadata = {
  title: "Project Compliance Intelligence (PCI)",
  description: "Nepal-focused infrastructure project compliance and documentation management platform.",
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en">
      <body style={{ margin: 0 }}>
        <AppProviders>{children}</AppProviders>
      </body>
    </html>
  );
}
