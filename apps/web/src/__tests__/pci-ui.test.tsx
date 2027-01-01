import React from "react";
import { describe, expect, it, vi } from "vitest";
import { render, screen, fireEvent } from "@testing-library/react";
import { StatusChip } from "@/components/StatusChip";
import { normalizeLocale, toBackendLocaleTag, translate, translateStatus } from "@/lib/i18n";
import { AppProviders } from "@/lib/auth-context";
import LoginPage from "@/app/login/page";

vi.mock("next/navigation", () => ({
  useRouter: () => ({ replace: vi.fn(), push: vi.fn(), back: vi.fn() }),
  usePathname: () => "/login",
  useParams: () => ({}),
}));

describe("i18n (English & Nepali ne-NP)", () => {
  it("normalizes locale tags and maps to backend locale format", () => {
    expect(normalizeLocale("ne-NP")).toBe("ne");
    expect(normalizeLocale("ne")).toBe("ne");
    expect(normalizeLocale("en-NP")).toBe("en");
    expect(normalizeLocale(undefined)).toBe("en");
    expect(toBackendLocaleTag("ne")).toBe("ne-NP");
    expect(toBackendLocaleTag("en")).toBe("en-NP");
  });

  it("translates core UI labels and statuses into Nepali", () => {
    expect(translate("en", "nav.dashboard")).toBe("Dashboard");
    expect(translate("ne", "nav.dashboard")).toBe("ड्यासबोर्ड");
    expect(translate("ne", "nav.register")).toBe("अनुपालन रजिस्टर");
    expect(translateStatus("ne", "Approved")).toBe("स्वीकृत");
    expect(translateStatus("ne", "Overdue")).toBe("म्याद नाघेको");
    expect(translateStatus("en", "PendingHumanReview")).toBe("Pending Human Review");
  });
});

describe("StatusChip", () => {
  it("renders English and Nepali status labels", () => {
    const { rerender } = render(<StatusChip value="HumanApproved" locale="en" />);
    expect(screen.getByText("Human Approved")).toBeInTheDocument();

    rerender(<StatusChip value="HumanApproved" locale="ne" />);
    expect(screen.getByText("मानव स्वीकृत")).toBeInTheDocument();
  });
});

describe("LoginPage", () => {
  it("switches language between English and Nepali without losing tabs", () => {
    window.localStorage.clear();
    render(
      <AppProviders>
        <LoginPage />
      </AppProviders>
    );

    expect(screen.getByText("Project Compliance Intelligence")).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "Sign In" })).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("login-locale-switcher"));

    expect(screen.getByText("परियोजना अनुपालन बुद्धिमत्ता (PCI)")).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "साइन इन" })).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "खाता बनाउनुहोस्" })).toBeInTheDocument();
  });

  it("shows validation errors on empty sign-in submit", async () => {
    window.localStorage.clear();
    render(
      <AppProviders>
        <LoginPage />
      </AppProviders>
    );

    fireEvent.click(screen.getByRole("button", { name: "Sign In" }));
    expect(await screen.findByText("Valid email required")).toBeInTheDocument();
    expect(await screen.findByText("Password required")).toBeInTheDocument();
  });
});
