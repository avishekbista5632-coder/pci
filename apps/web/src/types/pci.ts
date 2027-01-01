export type OrganizationRole =
  | "OrganizationAdmin"
  | "ProjectManager"
  | "ComplianceOfficer"
  | "QualityEngineer"
  | "SiteEngineer"
  | "Viewer";

export type ProjectType =
  | "Road"
  | "Bridge"
  | "Hydropower"
  | "Irrigation"
  | "Building"
  | "OtherInfrastructure";

export type ProjectStatus = "Planning" | "Active" | "OnHold" | "Completed" | "Archived";

export type DocumentCategory =
  | "ContractAgreement"
  | "TenderDocument"
  | "TechnicalSpecification"
  | "QualityAssurancePlan"
  | "InspectionAndTestPlan"
  | "MaterialLabTestReport"
  | "EnvironmentalManagementPlan"
  | "HealthAndSafetyPlan"
  | "ProgressReport"
  | "SiteInspectionReport"
  | "MeasurementBook"
  | "VariationOrder"
  | "CompletionCertificate"
  | "OperationAndMaintenanceManual"
  | "EvidenceAttachment"
  | "Other";

export type ProcessingStatus =
  | "Uploaded"
  | "Queued"
  | "ExtractingText"
  | "RunningOcr"
  | "Extracted"
  | "AiExtracting"
  | "PendingReview"
  | "Completed"
  | "Failed";

export type RequirementCategory =
  | "QualityAssurance"
  | "QualityControl"
  | "MaterialTesting"
  | "EnvironmentalCompliance"
  | "HealthAndSafety"
  | "Documentation"
  | "ProgressReporting"
  | "FinancialAndContractual"
  | "InspectionAndApproval"
  | "CompletionAndHandover";

export type RequirementStatus =
  | "NotStarted"
  | "InProgress"
  | "Submitted"
  | "UnderReview"
  | "Approved"
  | "Rejected"
  | "Overdue"
  | "NotApplicable";

export type RequirementVerificationStatus =
  | "PendingHumanReview"
  | "HumanApproved"
  | "HumanRejected"
  | "NeedsClarification";

export type EvidenceType =
  | "LabTestResult"
  | "InspectionPhoto"
  | "ApprovedPlan"
  | "SignedReport"
  | "Certificate"
  | "Correspondence"
  | "Other";

export type EvidenceReviewStatus =
  | "PendingReview"
  | "Approved"
  | "Rejected"
  | "RevisionRequested";

export interface OrganizationMembership {
  organizationId: string;
  organizationName: string;
  organizationSlug: string;
  role: OrganizationRole;
}

export interface UserProfile {
  id: string;
  email: string;
  fullName: string;
  phoneNumber?: string | null;
  jobTitle?: string | null;
  preferredLanguage: string;
  organizations: OrganizationMembership[];
}

export interface AuthResponse {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  refreshTokenExpiresAt: string;
  user: UserProfile;
}

export interface Organization {
  id: string;
  name: string;
  slug: string;
  registrationNumber?: string | null;
  country: string;
  preferredLocale: string;
  currentUserRole: OrganizationRole;
  createdAt: string;
}

export interface OrganizationMember {
  membershipId: string;
  userId: string;
  email: string;
  fullName: string;
  jobTitle?: string | null;
  role: OrganizationRole;
  isActive: boolean;
  joinedAt: string;
}

export interface Project {
  id: string;
  organizationId: string;
  name: string;
  code: string;
  clientOrEmployer: string;
  contractor: string;
  consultant?: string | null;
  location: string;
  projectType: ProjectType;
  contractNumber: string;
  contractValue?: number | null;
  currency: string;
  startDate?: string | null;
  completionDate?: string | null;
  status: ProjectStatus;
  isSeededDemo: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface DocumentItem {
  id: string;
  organizationId: string;
  projectId: string;
  title: string;
  category: DocumentCategory;
  currentVersionNumber: number;
  currentVersionId?: string | null;
  latestFileType?: string | null;
  latestProcessingStatus?: ProcessingStatus | null;
  latestFileName?: string | null;
  latestFileSizeBytes?: number | null;
  latestFileHashSha256?: string | null;
  latestPageCount?: number | null;
  isSeededDemo: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface DocumentVersionItem {
  id: string;
  documentId: string;
  versionNumber: number;
  originalFileName: string;
  mimeType: string;
  fileType: string;
  fileSizeBytes: number;
  fileHashSha256: string;
  pageCount?: number | null;
  processingStatus: ProcessingStatus;
  processingError?: string | null;
  uploadedByUserId: string;
  uploadedByName: string;
  createdAt: string;
}

export interface ExtractionJobItem {
  id: string;
  documentVersionId: string;
  jobType: string;
  status: string;
  attemptCount: number;
  inputTokens?: number | null;
  outputTokens?: number | null;
  estimatedCostUsd?: number | null;
  errorMessage?: string | null;
  createdAt: string;
  completedAt?: string | null;
}

export interface DocumentDetail {
  document: DocumentItem;
  versions: DocumentVersionItem[];
  jobs: ExtractionJobItem[];
}

export interface DocumentExtractionPage {
  id: string;
  pageNumber: number;
  extractionMethod: string;
  ocrConfidence?: number | null;
  extractedText: string;
}

export interface RequirementListItem {
  id: string;
  requirementCode: string;
  title: string;
  category: RequirementCategory;
  sourceDocumentId?: string | null;
  sourceDocumentTitle?: string | null;
  sourcePageNumber?: number | null;
  clauseReference?: string | null;
  responsiblePersonName?: string | null;
  dueDate?: string | null;
  status: RequirementStatus;
  verificationStatus: RequirementVerificationStatus;
  isAiGenerated: boolean;
  extractionConfidence?: number | null;
  isAmbiguous: boolean;
  evidenceCount: number;
  approvedEvidenceCount: number;
  isSeededDemo: boolean;
  updatedAt: string;
}

export interface RequirementDetail {
  id: string;
  projectId: string;
  requirementCode: string;
  title: string;
  description: string;
  category: RequirementCategory;
  responsibleRoleLabel?: string | null;
  frequency?: string | null;
  expectedEvidence: string[];
  sourceDocumentId?: string | null;
  sourceDocumentTitle?: string | null;
  sourceDocumentVersionId?: string | null;
  sourcePageNumber?: number | null;
  clauseReference?: string | null;
  originalSourceText?: string | null;
  isAiGenerated: boolean;
  extractionConfidence?: number | null;
  isAmbiguous: boolean;
  aiInterpretationNote?: string | null;
  aiModelName?: string | null;
  promptVersionTag?: string | null;
  verificationStatus: RequirementVerificationStatus;
  verificationNotes?: string | null;
  status: RequirementStatus;
  dueDate?: string | null;
  reminderDaysBefore: number;
  isRepeated: boolean;
  assignments: { id: string; userId: string; fullName: string; email: string; isPrimaryOwner: boolean }[];
  comments: { id: string; authorUserId: string; authorName: string; body: string; createdAt: string }[];
  createdAt: string;
  updatedAt: string;
}

export interface EvidenceItem {
  id: string;
  projectId: string;
  requirementId: string;
  requirementCode: string;
  requirementTitle: string;
  documentId: string;
  documentTitle: string;
  documentVersionId: string;
  documentVersionNumber: number;
  evidenceType: EvidenceType;
  title: string;
  notes?: string | null;
  submittedByUserId: string;
  submittedByName: string;
  submittedAt: string;
  validUntilDate?: string | null;
  reviewStatus: EvidenceReviewStatus;
  latestReviewComments?: string | null;
  reviews: {
    id: string;
    reviewerUserId: string;
    reviewerName: string;
    decision: EvidenceReviewStatus;
    comments?: string | null;
    reviewedAt: string;
  }[];
}

export interface DeadlineItem {
  requirementId: string;
  requirementCode: string;
  title: string;
  category: RequirementCategory;
  dueDate: string;
  daysRemaining: number;
  isOverdue: boolean;
  isRepeated: boolean;
  status: RequirementStatus;
  assignedToName?: string | null;
}

export interface ProjectAnalytics {
  projectId: string;
  projectName: string;
  projectCode: string;
  totalRequirements: number;
  totalApplicableRequirements: number;
  approvedRequirements: number;
  pendingEvidenceCount: number;
  rejectedEvidenceCount: number;
  overdueRequirements: number;
  requirementsAwaitingReview: number;
  complianceCompletionPercentage: number;
  formulaDescription: string;
  categoryBreakdown: {
    category: RequirementCategory;
    totalApplicable: number;
    approved: number;
    pendingOrInProgress: number;
    overdue: number;
    completionPercentage: number;
  }[];
  upcomingDeadlines: DeadlineItem[];
}

export interface OrgDashboardAnalytics {
  organizationId: string;
  totalProjects: number;
  totalRequirements: number;
  approvedRequirements: number;
  pendingEvidenceCount: number;
  rejectedEvidenceCount: number;
  overdueRequirements: number;
  requirementsAwaitingReview: number;
  overallCompliancePercentage: number;
  projectComparison: {
    projectId: string;
    projectName: string;
    projectCode: string;
    projectType: ProjectType;
    totalApplicableRequirements: number;
    approvedRequirements: number;
    overdueRequirements: number;
    complianceCompletionPercentage: number;
  }[];
  upcomingDeadlines: DeadlineItem[];
}
