using System.Text.Json;
using CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;
using CollegeWebsitePlatform.Application.DTOs;

namespace CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;

public interface ICustomPageEditorService
{
    // Pages
    Task<PaginatedResponse<CustomPageSummaryDto>> GetPagesAsync(CustomPageFilterRequest filter);
    Task<CustomPageDetailDto?> GetPageByIdAsync(Guid id);
    Task<CustomPageDetailDto> CreatePageAsync(CreateCustomPageRequest request, string currentUser);
    Task<CustomPageDetailDto> SaveDraftAsync(Guid id, SaveCustomPageDraftRequest request, string currentUser);
    Task<CustomPageDetailDto> PublishPageAsync(Guid id, PublishCustomPageRequest? request, string currentUser);
    Task<bool> UnpublishPageAsync(Guid id, string currentUser);
    Task<bool> MoveToTrashAsync(Guid id, string currentUser);
    Task<bool> RestoreFromTrashAsync(Guid id, string currentUser);
    Task<bool> DeletePageAsync(Guid id, string currentUser);
    Task<CustomPageDetailDto> DuplicatePageAsync(Guid id, string currentUser);

    // Revisions & Previews
    Task<IEnumerable<CustomPageRevisionDto>> GetRevisionsAsync(Guid pageId);
    Task<CustomPageDetailDto> RestoreRevisionToDraftAsync(Guid pageId, Guid revisionId, string currentUser);
    Task<CustomPagePreviewTokenDto> CreatePreviewTokenAsync(Guid pageId, string currentUser);
    Task<IEnumerable<string>> GetDistinctCustomFieldKeysAsync();

    // Templates
    Task<IEnumerable<CustomPageTemplateDto>> GetTemplatesAsync(string? templateType = null);
    Task<CustomPageTemplateDto?> GetTemplateByIdAsync(Guid id);
    Task<CustomPageTemplateDto> CreateTemplateAsync(CreateCustomPageTemplateRequest request, string currentUser);
    Task<CustomPageTemplateDto> UpdateTemplateAsync(Guid id, UpdateCustomPageTemplateRequest request, string currentUser);
    Task<bool> DeleteTemplateAsync(Guid id, string currentUser);

    // Patterns & Synced Patterns
    Task<IEnumerable<CustomPagePatternDto>> GetPatternsAsync(string? category = null, bool? syncedOnly = null);
    Task<CustomPagePatternDto?> GetPatternByIdAsync(Guid id);
    Task<CustomPagePatternDto> CreatePatternAsync(CreateCustomPagePatternRequest request, string currentUser);
    Task<CustomPagePatternDto> UpdatePatternAsync(Guid id, UpdateCustomPagePatternRequest request, string currentUser);
    Task<bool> DeletePatternAsync(Guid id, string currentUser);

    // Global Styles & Export
    Task<CustomPageStylesDto> GetGlobalStylesAsync();
    Task<CustomPageStylesDto> UpdateGlobalStylesAsync(UpdateCustomPageStylesRequest request, string currentUser);
    Task<CustomPageStylesDto> ResetGlobalStylesAsync(string currentUser);
    Task<CustomPageStylesDto> RestoreStyleRevisionAsync(string revisionId, string currentUser);
    Task<CustomPageSiteExportDto> ExportSitePackageAsync();
}

public interface ICustomPageSiteService
{
    Task<PublicCustomPageDto?> GetPublicPageBySlugAsync(string slug, bool includeDraft = false, string? previewToken = null);
    Task<PublicCustomPageDto?> UnlockPublicPageAsync(string slug, string password);
    Task<IEnumerable<CustomPageNavItemDto>> GetPublishedNavListAsync();
    Task<CustomPageStylesDto> GetPublicGlobalStylesAsync();
}

public interface IHtmlSanitizerService
{
    string SanitizeHtml(string? html);
    string SanitizeCss(string? css);
    string? SanitizeSafeUrl(string? url, bool allowRelative = true);
    string ValidateAndSanitizeBlocksJson(JsonElement blocksElement);
    string ValidateAndSanitizeCustomFieldsJson(JsonElement? element, string fallbackJson = "[]");
    string NormalizeJsonObjectOrDefault(JsonElement? element, string fallbackJson = "{}");
}

public interface IDesignImportService
{
    Task<ImportDesignFromScreenshotResponse> ImportFromScreenshotAsync(
        byte[] imageBytes,
        string mimeType,
        string? hint = null,
        CancellationToken cancellationToken = default);
}
