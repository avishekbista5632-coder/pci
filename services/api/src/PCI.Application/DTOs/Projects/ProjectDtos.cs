using PCI.Domain.Enums;

namespace PCI.Application.DTOs.Projects;

public record CreateProjectRequest(
    string Name,
    string Code,
    string ClientOrEmployer,
    string Contractor,
    string? Consultant,
    string Location,
    ProjectType ProjectType,
    string ContractNumber,
    decimal? ContractValue,
    string Currency,
    DateOnly? StartDate,
    DateOnly? CompletionDate,
    ProjectStatus Status = ProjectStatus.Active);

public record UpdateProjectRequest(
    string Name,
    string Code,
    string ClientOrEmployer,
    string Contractor,
    string? Consultant,
    string Location,
    ProjectType ProjectType,
    string ContractNumber,
    decimal? ContractValue,
    string Currency,
    DateOnly? StartDate,
    DateOnly? CompletionDate,
    ProjectStatus Status);

public record AssignProjectMemberRequest(Guid UserId, OrganizationRole Role);

public record ProjectDto(
    Guid Id,
    Guid OrganizationId,
    string Name,
    string Code,
    string ClientOrEmployer,
    string Contractor,
    string? Consultant,
    string Location,
    ProjectType ProjectType,
    string ContractNumber,
    decimal? ContractValue,
    string Currency,
    DateOnly? StartDate,
    DateOnly? CompletionDate,
    ProjectStatus Status,
    bool IsSeededDemo,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public record ProjectMemberDto(
    Guid MembershipId,
    Guid UserId,
    string Email,
    string FullName,
    OrganizationRole Role,
    bool IsActive);
