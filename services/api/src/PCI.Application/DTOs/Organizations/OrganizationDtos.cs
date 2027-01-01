using PCI.Domain.Enums;

namespace PCI.Application.DTOs.Organizations;

public record CreateOrganizationRequest(
    string Name,
    string? RegistrationNumber,
    string Country = "Nepal",
    string PreferredLocale = "en-NP");

public record UpdateOrganizationRequest(
    string Name,
    string? RegistrationNumber,
    string Country,
    string PreferredLocale);

public record AddOrganizationMemberRequest(
    string Email,
    OrganizationRole Role);

public record UpdateMemberRoleRequest(OrganizationRole Role);

public record OrganizationDto(
    Guid Id,
    string Name,
    string Slug,
    string? RegistrationNumber,
    string Country,
    string PreferredLocale,
    OrganizationRole CurrentUserRole,
    DateTimeOffset CreatedAt);

public record OrganizationMemberDto(
    Guid MembershipId,
    Guid UserId,
    string Email,
    string FullName,
    string? JobTitle,
    OrganizationRole Role,
    bool IsActive,
    DateTimeOffset JoinedAt);
