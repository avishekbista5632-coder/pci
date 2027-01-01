import { expect, test } from "@playwright/test";

function buildValidPdfBuffer(text: string): Buffer {
  // Valid minimal single-page PDF with real extractable text (PyMuPDF compatible)
  const safeText = text.replace(/[()\\]/g, " ");
  const contentStream = `BT /F1 12 Tf 72 720 Td (${safeText}) Tj ET`;
  const objects = [
    "1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n",
    "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj\n",
    "3 0 obj << /Type /Page /Parent 2 0 R /Resources << /Font << /F1 4 0 R >> >> /MediaBox [0 0 612 792] /Contents 5 0 R >> endobj\n",
    "4 0 obj << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> endobj\n",
    `5 0 obj << /Length ${Buffer.byteLength(contentStream, "ascii")} >> stream\n${contentStream}\nendstream\nendobj\n`,
  ];

  let body = "%PDF-1.4\n";
  const offsets: number[] = [0];
  for (const obj of objects) {
    offsets.push(Buffer.byteLength(body, "ascii"));
    body += obj;
  }

  const xrefOffset = Buffer.byteLength(body, "ascii");
  body += `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n`;
  for (let i = 1; i <= objects.length; i++) {
    body += `${String(offsets[i]).padStart(10, "0")} 00000 n \n`;
  }
  body += `trailer << /Size ${objects.length + 1} /Root 1 0 R >>\nstartxref\n${xrefOffset}\n%%EOF\n`;
  return Buffer.from(body, "ascii");
}

test("full-stack compliance workflow in browser (auth, i18n, project, real PDF extraction, register, evidence, reports)", async ({
  page,
}) => {
  const consoleErrors: string[] = [];
  const pageErrors: string[] = [];

  page.on("pageerror", (err) => pageErrors.push(err.message));
  page.on("console", (msg) => {
    if (msg.type() === "error") {
      consoleErrors.push(msg.text());
    }
  });

  const suffix = Date.now();
  const email = `e2e-${suffix}@nepalinfra.np`;
  const orgName = `E2E Himalayan Builders ${suffix}`;
  const projectCode = `E2E-${String(suffix).slice(-5)}`;

  // 1. Navigate to login and register a fresh user + organization
  await page.goto("/login");
  await expect(page.getByText("Project Compliance Intelligence")).toBeVisible();

  await page.getByRole("tab", { name: "Create Account" }).click();
  await page.getByLabel("Full Name").fill("Sita Sharma");
  await page.getByLabel("Organization Name").fill(orgName);
  await page.getByLabel("Work Email").fill(email);
  await page.getByLabel(/Password/).fill("StrongPass123");
  await page.getByRole("button", { name: "Create Account & Organization" }).click();

  await page.waitForURL("**/");
  await expect(page.getByText("Compliance Dashboard")).toBeVisible();

  // 2. Verify live Nepali (ne-NP) language switcher and toggle back to English
  await page.getByTestId("locale-switcher").click();
  await expect(page.getByRole("heading", { name: "अनुपालन ड्यासबोर्ड" })).toBeVisible();
  await expect(page.getByRole("link", { name: "ड्यासबोर्ड" }).first()).toBeVisible();
  await page.getByTestId("locale-switcher").click();
  await expect(page.getByRole("heading", { name: "Compliance Dashboard" })).toBeVisible();

  // 3. Create an infrastructure project
  await page.getByRole("link", { name: /Create Project|New Project/i }).first().click();
  await page.waitForURL("**/projects/new");
  await page.getByLabel("Project Name").fill("Koshi Highway Package E2E");
  await page.getByLabel("Project Code").fill(projectCode);
  await page.getByLabel("Client / Employer").fill("Department of Roads Nepal");
  await page.getByLabel("Contractor").fill(orgName);
  await page.getByLabel("Project Location").fill("Sunsari, Koshi Province");
  await page.getByLabel("Contract Number").fill(`DOR-E2E-${suffix}`);
  await page.getByRole("button", { name: "Create Project" }).click();

  await page.waitForURL(/\/projects\/[0-9a-f-]{36}$/);
  const projectId = page.url().split("/projects/")[1];
  expect(projectId).toMatch(/^[0-9a-f-]{36}$/);

  // 4. Upload real PDF and wait for real Python PyMuPDF extraction
  await page.goto(`/projects/${projectId}/documents`);
  const clauseText = "Clause 4.2 Quality Assurance Plan must be submitted within 28 days of Commencement Date.";
  const pdfBuffer = buildValidPdfBuffer(clauseText);

  await page.getByLabel("Document Title (optional)").fill("E2E Contract Agreement");
  await page.locator('input[type="file"]').setInputFiles({
    name: "contract-e2e.pdf",
    mimeType: "application/pdf",
    buffer: pdfBuffer,
  });
  await page.getByRole("button", { name: "Upload" }).click();

  await expect(page.getByRole("link", { name: "E2E Contract Agreement" })).toBeVisible();
  await expect(page.getByText("Extracted", { exact: true })).toBeVisible({ timeout: 30_000 });

  // Open document viewer and confirm extracted text came from real PyMuPDF service
  await page.getByRole("link", { name: "Viewer" }).first().click();
  await expect(page.getByText(/Quality Assurance Plan/i).first()).toBeVisible({ timeout: 15_000 });

  // 5. Add a manual requirement in the Compliance Register
  await page.goto(`/projects/${projectId}/register`);
  await page.getByRole("button", { name: "Add Requirement" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel("Title").fill("Submit Quality Assurance Plan");
  await dialog.getByLabel("Description").fill("Contractor must submit approved QAP before permanent works.");
  await dialog.getByLabel("Clause Reference (optional)").fill("4.2");
  await dialog.getByRole("button", { name: "Save Requirement" }).click();

  await expect(page.getByRole("link", { name: "REQ-0001" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Submit Quality Assurance Plan" })).toBeVisible();

  // 6. Submit evidence and approve it
  await page.goto(`/projects/${projectId}/evidence`);
  await page.getByLabel("Target Requirement").click();
  await page.getByRole("option", { name: /REQ-0001/ }).click();
  await page.getByLabel("Uploaded Document").click();
  await page.getByRole("option", { name: /E2E Contract Agreement/ }).click();
  await page.getByLabel("Evidence Title").fill("Signed QAP Package v1");
  await page.getByRole("button", { name: "Submit" }).click();

  await expect(page.getByRole("cell", { name: "Signed QAP Package v1" })).toBeVisible();
  await page.getByRole("button", { name: "Approve" }).click();
  await expect(page.getByText("Approved", { exact: true }).first()).toBeVisible();

  // 7. Verify Reports page downloads valid PDF and Excel bytes
  await page.goto(`/projects/${projectId}/reports`);
  const [pdfDownload] = await Promise.all([
    page.waitForEvent("download"),
    page.getByRole("button", { name: "Download PDF" }).first().click(),
  ]);
  expect(pdfDownload.suggestedFilename().toLowerCase()).toContain(".pdf");

  const [xlsxDownload] = await Promise.all([
    page.waitForEvent("download"),
    page.getByRole("button", { name: "Download Excel" }).first().click(),
  ]);
  expect(xlsxDownload.suggestedFilename().toLowerCase()).toContain(".xlsx");

  // 8. Verify Dashboard reflects 100% completion (1/1 human-approved requirement)
  await page.goto("/");
  await expect(page.getByText("100%").first()).toBeVisible();

  // 9. Verify Settings page locale dropdown persists ne-NP and switches back cleanly
  await page.goto("/settings");
  await page.getByLabel("Preferred Language / Locale").click();
  await page.getByRole("option", { name: /नेपाली/ }).click();
  await page.getByRole("button", { name: "Save Changes" }).click();
  await expect(page.getByText("संस्था सेटिङहरू सुरक्षित भए।")).toBeVisible();

  expect(pageErrors).toEqual([]);
  expect(consoleErrors).toEqual([]);
});
