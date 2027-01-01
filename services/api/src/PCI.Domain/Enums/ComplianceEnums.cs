namespace PCI.Domain.Enums;

public enum OrganizationRole
{
    OrganizationAdmin = 1,
    ProjectManager = 2,
    ComplianceOfficer = 3,
    QualityEngineer = 4,
    SiteEngineer = 5,
    Viewer = 6
}

public enum ProjectType
{
    Road = 1,
    Bridge = 2,
    Hydropower = 3,
    Irrigation = 4,
    Building = 5,
    OtherInfrastructure = 6
}

public enum ProjectStatus
{
    Planning = 1,
    Active = 2,
    OnHold = 3,
    Completed = 4,
    Archived = 5
}

public enum DocumentCategory
{
    ContractAgreement = 1,
    TenderDocument = 2,
    TechnicalSpecification = 3,
    QualityAssurancePlan = 4,
    InspectionAndTestPlan = 5,
    MaterialLabTestReport = 6,
    EnvironmentalManagementPlan = 7,
    HealthAndSafetyPlan = 8,
    ProgressReport = 9,
    SiteInspectionReport = 10,
    MeasurementBook = 11,
    VariationOrder = 12,
    CompletionCertificate = 13,
    OperationAndMaintenanceManual = 14,
    EvidenceAttachment = 15,
    Other = 99
}

public enum DocumentFileType
{
    Pdf = 1,
    Docx = 2,
    Xlsx = 3,
    ScannedPdf = 4
}

public enum ProcessingStatus
{
    Uploaded = 1,
    Queued = 2,
    ExtractingText = 3,
    RunningOcr = 4,
    Extracted = 5,
    AiExtracting = 6,
    PendingReview = 7,
    Completed = 8,
    Failed = 9
}

public enum RequirementCategory
{
    QualityAssurance = 1,
    QualityControl = 2,
    MaterialTesting = 3,
    EnvironmentalCompliance = 4,
    HealthAndSafety = 5,
    Documentation = 6,
    ProgressReporting = 7,
    FinancialAndContractual = 8,
    InspectionAndApproval = 9,
    CompletionAndHandover = 10
}

public enum RequirementStatus
{
    NotStarted = 1,
    InProgress = 2,
    Submitted = 3,
    UnderReview = 4,
    Approved = 5,
    Rejected = 6,
    Overdue = 7,
    NotApplicable = 8
}

public enum RequirementVerificationStatus
{
    PendingHumanReview = 1,
    HumanApproved = 2,
    HumanRejected = 3,
    NeedsClarification = 4
}

public enum EvidenceType
{
    LabTestResult = 1,
    InspectionPhoto = 2,
    ApprovedPlan = 3,
    SignedReport = 4,
    Certificate = 5,
    Correspondence = 6,
    Other = 99
}

public enum EvidenceReviewStatus
{
    PendingReview = 1,
    Approved = 2,
    Rejected = 3,
    RevisionRequested = 4
}

public enum ExtractionJobType
{
    TextAndOcrExtraction = 1,
    AiRequirementExtraction = 2
}

public enum ExtractionJobStatus
{
    Queued = 1,
    Running = 2,
    Succeeded = 3,
    Failed = 4,
    Retrying = 5
}

public enum NotificationType
{
    DeadlineUpcoming = 1,
    RequirementOverdue = 2,
    ExtractionCompleted = 3,
    ExtractionFailed = 4,
    EvidenceSubmitted = 5,
    EvidenceReviewed = 6,
    RequirementAssigned = 7
}
