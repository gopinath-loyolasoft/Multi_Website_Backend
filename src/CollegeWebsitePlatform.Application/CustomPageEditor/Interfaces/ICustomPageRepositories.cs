using CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;
using CollegeWebsitePlatform.Application.DTOs;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Entities;

namespace CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;

public interface ICustomPageRepository
{
    Task<PaginatedResponse<CustomPage>> GetPaginatedAsync(CustomPageFilterRequest filter);
    Task<IEnumerable<CustomPage>> GetPublishedNavListAsync();
    Task<IEnumerable<string>> GetDistinctCustomFieldKeysAsync();
    Task<CustomPage?> GetByIdAsync(Guid id);
    Task<CustomPage?> GetBySlugAsync(string slug, bool includeDeleted = false);
    Task<bool> SlugExistsAsync(string slug, Guid? excludePageId = null);
    Task<Guid> CreateAsync(CustomPage page);
    Task<bool> SaveDraftAsync(CustomPage page);
    Task<bool> PublishAsync(Guid id, string blocksJson, int nextRevision, DateTime? publishedAt, DateTime? scheduledAt, string status, string updatedBy);
    Task<bool> UpdateStatusAsync(Guid id, string status, string updatedBy);
    Task<bool> RestoreFromTrashAsync(Guid id, string updatedBy);
    Task<bool> SoftDeleteAsync(Guid id, string updatedBy);
}

public interface ICustomPageRevisionRepository
{
    Task<IEnumerable<CustomPageRevision>> GetByPageIdAsync(Guid pageId);
    Task<CustomPageRevision?> GetByIdAsync(Guid pageId, Guid revisionId);
    Task<int> GetNextRevisionNumberAsync(Guid pageId);
    Task<Guid> CreateAsync(CustomPageRevision revision);
}

public interface ICustomPageTemplateRepository
{
    Task<IEnumerable<CustomPageTemplate>> GetAllAsync(string? templateType = null);
    Task<CustomPageTemplate?> GetByIdAsync(Guid id);
    Task<CustomPageTemplate?> GetDefaultPageTemplateAsync();
    Task<CustomPageTemplate?> GetActiveByTypeAsync(string templateType);
    Task<bool> SlugExistsAsync(string slug, Guid? excludeId = null);
    Task<Guid> CreateAsync(CustomPageTemplate template);
    Task<bool> UpdateAsync(CustomPageTemplate template);
    Task<bool> SoftDeleteAsync(Guid id);
}

public interface ICustomPagePatternRepository
{
    Task<IEnumerable<CustomPagePattern>> GetAllAsync(string? category = null, bool? syncedOnly = null);
    Task<CustomPagePattern?> GetByIdAsync(Guid id);
    Task<Dictionary<Guid, CustomPagePattern>> GetByIdsAsync(IEnumerable<Guid> ids);
    Task<bool> SlugExistsAsync(string slug, Guid? excludeId = null);
    Task<Guid> CreateAsync(CustomPagePattern pattern);
    Task<bool> UpdateAsync(CustomPagePattern pattern);
    Task<bool> SoftDeleteAsync(Guid id);
}

public interface ICustomPageStylesRepository
{
    Task<CustomPageStyles?> GetAsync();
    Task<CustomPageStyles> UpsertAsync(CustomPageStyles styles);
}

public interface ICustomPagePreviewRepository
{
    Task<Guid> CreateAsync(CustomPagePreview preview);
    Task<CustomPagePreview?> GetValidByTokenAsync(string token);
    Task<int> DeleteExpiredAsync();
}

/// <summary>
/// Read-only boundary check against legacy pages table so custom_pages never silently collide with existing college routes.
/// </summary>
public interface ILegacySlugLookupRepository
{
    Task<bool> SlugExistsInLegacyPagesAsync(string slug);
}
