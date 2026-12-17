using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CollegeWebsitePlatform.Application.Common.Interfaces;
using CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;
using CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;
using CollegeWebsitePlatform.Application.DTOs;
using CollegeWebsitePlatform.Application.Interfaces;
using CollegeWebsitePlatform.Domain.Common;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Constants;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Entities;

namespace CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Services;

public class CustomPageEditorService : ICustomPageEditorService
{
    private readonly ICustomPageRepository _pageRepo;
    private readonly ICustomPageRevisionRepository _revisionRepo;
    private readonly ICustomPageTemplateRepository _templateRepo;
    private readonly ICustomPagePatternRepository _patternRepo;
    private readonly ICustomPageStylesRepository _stylesRepo;
    private readonly ICustomPagePreviewRepository _previewRepo;
    private readonly ILegacySlugLookupRepository _legacySlugRepo;
    private readonly IHtmlSanitizerService _sanitizer;
    private readonly IAuditService _audit;
    private readonly ITenantContext _tenantContext;

    public CustomPageEditorService(
        ICustomPageRepository pageRepo,
        ICustomPageRevisionRepository revisionRepo,
        ICustomPageTemplateRepository templateRepo,
        ICustomPagePatternRepository patternRepo,
        ICustomPageStylesRepository stylesRepo,
        ICustomPagePreviewRepository previewRepo,
        ILegacySlugLookupRepository legacySlugRepo,
        IHtmlSanitizerService sanitizer,
        IAuditService audit,
        ITenantContext tenantContext)
    {
        _pageRepo = pageRepo;
        _revisionRepo = revisionRepo;
        _templateRepo = templateRepo;
        _patternRepo = patternRepo;
        _stylesRepo = stylesRepo;
        _previewRepo = previewRepo;
        _legacySlugRepo = legacySlugRepo;
        _sanitizer = sanitizer;
        _audit = audit;
        _tenantContext = tenantContext;
    }

    // ───────────────────────────────────────────────────────────────────────────
    // Pages CRUD, Draft, Publish, Trash & Revisions
    // ───────────────────────────────────────────────────────────────────────────

    public async Task<PaginatedResponse<CustomPageSummaryDto>> GetPagesAsync(CustomPageFilterRequest filter)
    {
        var paged = await _pageRepo.GetPaginatedAsync(filter);
        return new PaginatedResponse<CustomPageSummaryDto>
        {
            Items = paged.Items.Select(MapToSummary).ToList(),
            Page = paged.Page,
            PageSize = paged.PageSize,
            TotalCount = paged.TotalCount
        };
    }

    public async Task<CustomPageDetailDto?> GetPageByIdAsync(Guid id)
    {
        var page = await _pageRepo.GetByIdAsync(id);
        return page == null ? null : MapToDetail(page);
    }

    public async Task<CustomPageDetailDto> CreatePageAsync(CreateCustomPageRequest request, string currentUser)
    {
        var slug = NormalizeAndValidateSlug(string.IsNullOrWhiteSpace(request.Slug) ? request.Title : request.Slug);
        if (request.AutoDeduplicateSlug)
        {
            slug = await ResolveUniqueAvailableSlugAsync(slug, request.OverrideLegacyPage);
        }
        else
        {
            await EnsureSlugAvailableAsync(slug, excludePageId: null, request.OverrideLegacyPage);
        }

        Guid? templateId = request.TemplateId;
        string starterBlocksJson = "[]";

        if (request.StarterBlocks.HasValue && request.StarterBlocks.Value.ValueKind == JsonValueKind.Array)
        {
            starterBlocksJson = _sanitizer.ValidateAndSanitizeBlocksJson(request.StarterBlocks.Value);
        }
        else if (templateId.HasValue)
        {
            var template = await _templateRepo.GetByIdAsync(templateId.Value)
                ?? throw new InvalidOperationException("Selected page template was not found.");
            starterBlocksJson = template.BlocksJson;
        }
        else
        {
            var defaultTemplate = await _templateRepo.GetDefaultPageTemplateAsync();
            if (defaultTemplate != null)
            {
                templateId = defaultTemplate.Id;
                starterBlocksJson = defaultTemplate.BlocksJson;
            }
        }

        var page = new CustomPage
        {
            Id = Guid.NewGuid(),
            Slug = slug,
            Title = request.Title.Trim(),
            Excerpt = request.Excerpt?.Trim(),
            FeaturedImageUrl = _sanitizer.SanitizeSafeUrl(request.FeaturedImageUrl),
            Status = CustomPageStatus.Draft,
            TemplateId = templateId,
            ShowHeaderFooter = request.ShowHeaderFooter,
            OverrideLegacyPage = request.OverrideLegacyPage,
            BlocksJson = "[]",
            DraftBlocksJson = starterBlocksJson,
            PageSettingsJson = SecurePageSettingsJson(_sanitizer.NormalizeJsonObjectOrDefault(request.PageSettings, "{}"), existingSettingsJson: null),
            SeoMetaJson = _sanitizer.NormalizeJsonObjectOrDefault(request.SeoMeta, "{}"),
            CustomFieldsJson = _sanitizer.ValidateAndSanitizeCustomFieldsJson(request.CustomFields, "[]"),
            CurrentRevision = 1,
            CreatedBy = currentUser,
            UpdatedBy = currentUser
        };

        await _pageRepo.CreateAsync(page);
        await _revisionRepo.CreateAsync(new CustomPageRevision
        {
            PageId = page.Id,
            RevisionNumber = 1,
            Title = page.Title,
            Slug = page.Slug,
            BlocksJson = starterBlocksJson,
            PageSettingsJson = page.PageSettingsJson,
            SeoMetaJson = page.SeoMetaJson,
            CustomFieldsJson = page.CustomFieldsJson,
            Note = "Initial draft created",
            CreatedBy = currentUser
        });

        await LogAuditSafeAsync(currentUser, "CREATE_CUSTOM_PAGE", "CustomPage", page.Id.ToString(), $"Created '{page.Title}' (/{page.Slug})");
        return (await GetPageByIdAsync(page.Id)) ?? MapToDetail(page);
    }

    public async Task<CustomPageDetailDto> SaveDraftAsync(Guid id, SaveCustomPageDraftRequest request, string currentUser)
    {
        var existing = await _pageRepo.GetByIdAsync(id)
            ?? throw new KeyNotFoundException("Custom page not found.");

        var normalizedSlug = NormalizeAndValidateSlug(request.Slug);
        await EnsureSlugAvailableAsync(normalizedSlug, excludePageId: id, request.OverrideLegacyPage);

        var sanitizedBlocks = _sanitizer.ValidateAndSanitizeBlocksJson(request.Blocks);
        var pageSettingsJson = request.PageSettings.HasValue
            ? SecurePageSettingsJson(_sanitizer.NormalizeJsonObjectOrDefault(request.PageSettings, existing.PageSettingsJson), existing.PageSettingsJson)
            : existing.PageSettingsJson;
        var seoMetaJson = request.SeoMeta.HasValue
            ? _sanitizer.NormalizeJsonObjectOrDefault(request.SeoMeta, existing.SeoMetaJson)
            : existing.SeoMetaJson;
        var customFieldsJson = request.CustomFields.HasValue
            ? _sanitizer.ValidateAndSanitizeCustomFieldsJson(request.CustomFields, existing.CustomFieldsJson)
            : existing.CustomFieldsJson;
        var sanitizedCss = _sanitizer.SanitizeCss(request.CustomCss);

        existing.Slug = normalizedSlug;
        existing.Title = request.Title.Trim();
        existing.Excerpt = request.Excerpt?.Trim();
        existing.FeaturedImageUrl = _sanitizer.SanitizeSafeUrl(request.FeaturedImageUrl);
        existing.TemplateId = request.TemplateId;
        existing.ShowHeaderFooter = request.ShowHeaderFooter;
        existing.OverrideLegacyPage = request.OverrideLegacyPage;
        existing.DraftBlocksJson = sanitizedBlocks;
        existing.PageSettingsJson = pageSettingsJson;
        existing.SeoMetaJson = seoMetaJson;
        existing.CustomFieldsJson = customFieldsJson;
        existing.CustomCss = string.IsNullOrWhiteSpace(sanitizedCss) ? null : sanitizedCss;
        existing.UpdatedBy = currentUser;

        await _pageRepo.SaveDraftAsync(existing);

        if (request.CreateRevisionSnapshot)
        {
            var nextRev = await _revisionRepo.GetNextRevisionNumberAsync(id);
            await _revisionRepo.CreateAsync(new CustomPageRevision
            {
                PageId = id,
                RevisionNumber = nextRev,
                Title = existing.Title,
                Slug = existing.Slug,
                BlocksJson = sanitizedBlocks,
                PageSettingsJson = pageSettingsJson,
                SeoMetaJson = seoMetaJson,
                CustomFieldsJson = customFieldsJson,
                CustomCss = existing.CustomCss,
                Note = string.IsNullOrWhiteSpace(request.RevisionNote) ? "Manual draft checkpoint" : request.RevisionNote.Trim(),
                CreatedBy = currentUser
            });
        }

        return (await GetPageByIdAsync(id))!;
    }

    public async Task<CustomPageDetailDto> PublishPageAsync(Guid id, PublishCustomPageRequest? request, string currentUser)
    {
        var page = await _pageRepo.GetByIdAsync(id)
            ?? throw new KeyNotFoundException("Custom page not found.");

        var blocksToPublish = !string.IsNullOrWhiteSpace(page.DraftBlocksJson)
            ? page.DraftBlocksJson
            : page.BlocksJson;

        var now = DateTime.UtcNow;
        var isScheduled = request?.ScheduledAt.HasValue == true && request.ScheduledAt.Value > now;
        var status = isScheduled ? CustomPageStatus.Scheduled : CustomPageStatus.Published;
        DateTime? publishedAt = isScheduled ? page.PublishedAt : now;
        DateTime? scheduledAt = isScheduled ? request!.ScheduledAt : null;

        var nextRevision = await _revisionRepo.GetNextRevisionNumberAsync(id);
        await _pageRepo.PublishAsync(id, blocksToPublish, nextRevision, publishedAt, scheduledAt, status, currentUser);

        await _revisionRepo.CreateAsync(new CustomPageRevision
        {
            PageId = id,
            RevisionNumber = nextRevision,
            Title = page.Title,
            Slug = page.Slug,
            BlocksJson = blocksToPublish,
            PageSettingsJson = page.PageSettingsJson,
            SeoMetaJson = page.SeoMetaJson,
            CustomFieldsJson = page.CustomFieldsJson,
            CustomCss = page.CustomCss,
            Note = string.IsNullOrWhiteSpace(request?.RevisionNote)
                ? (isScheduled ? $"Scheduled for {scheduledAt:u}" : "Published live")
                : request!.RevisionNote.Trim(),
            CreatedBy = currentUser
        });

        await LogAuditSafeAsync(currentUser, "PUBLISH_CUSTOM_PAGE", "CustomPage", id.ToString(), $"Status={status}, Slug=/{page.Slug}");
        return (await GetPageByIdAsync(id))!;
    }

    public async Task<bool> UnpublishPageAsync(Guid id, string currentUser)
    {
        var updated = await _pageRepo.UpdateStatusAsync(id, CustomPageStatus.Draft, currentUser);
        if (updated) await LogAuditSafeAsync(currentUser, "UNPUBLISH_CUSTOM_PAGE", "CustomPage", id.ToString());
        return updated;
    }

    public async Task<bool> MoveToTrashAsync(Guid id, string currentUser)
    {
        var updated = await _pageRepo.UpdateStatusAsync(id, CustomPageStatus.Trash, currentUser);
        if (updated) await LogAuditSafeAsync(currentUser, "TRASH_CUSTOM_PAGE", "CustomPage", id.ToString());
        return updated;
    }

    public async Task<bool> RestoreFromTrashAsync(Guid id, string currentUser)
    {
        var restored = await _pageRepo.RestoreFromTrashAsync(id, currentUser);
        if (restored) await LogAuditSafeAsync(currentUser, "RESTORE_CUSTOM_PAGE", "CustomPage", id.ToString());
        return restored;
    }

    public async Task<bool> DeletePageAsync(Guid id, string currentUser)
    {
        var deleted = await _pageRepo.SoftDeleteAsync(id, currentUser);
        if (deleted) await LogAuditSafeAsync(currentUser, "DELETE_CUSTOM_PAGE", "CustomPage", id.ToString());
        return deleted;
    }

    public async Task<CustomPageDetailDto> DuplicatePageAsync(Guid id, string currentUser)
    {
        var source = await _pageRepo.GetByIdAsync(id)
            ?? throw new KeyNotFoundException("Source custom page not found.");

        var baseSlug = $"{source.Slug}-copy";
        var candidateSlug = baseSlug;
        var suffix = 2;
        while (await _pageRepo.SlugExistsAsync(candidateSlug) || await _legacySlugRepo.SlugExistsInLegacyPagesAsync(candidateSlug))
        {
            candidateSlug = $"{baseSlug}-{suffix++}";
        }

        var copyBlocks = source.DraftBlocksJson ?? source.BlocksJson;
        var duplicate = new CustomPage
        {
            Id = Guid.NewGuid(),
            Slug = candidateSlug,
            Title = $"{source.Title} (Copy)",
            Excerpt = source.Excerpt,
            FeaturedImageUrl = source.FeaturedImageUrl,
            Status = CustomPageStatus.Draft,
            TemplateId = source.TemplateId,
            ShowHeaderFooter = source.ShowHeaderFooter,
            OverrideLegacyPage = false,
            BlocksJson = "[]",
            DraftBlocksJson = copyBlocks,
            PageSettingsJson = source.PageSettingsJson,
            SeoMetaJson = source.SeoMetaJson,
            CustomFieldsJson = source.CustomFieldsJson,
            CustomCss = source.CustomCss,
            CurrentRevision = 1,
            CreatedBy = currentUser,
            UpdatedBy = currentUser
        };

        await _pageRepo.CreateAsync(duplicate);
        await _revisionRepo.CreateAsync(new CustomPageRevision
        {
            PageId = duplicate.Id,
            RevisionNumber = 1,
            Title = duplicate.Title,
            Slug = duplicate.Slug,
            BlocksJson = copyBlocks,
            PageSettingsJson = duplicate.PageSettingsJson,
            SeoMetaJson = duplicate.SeoMetaJson,
            CustomFieldsJson = duplicate.CustomFieldsJson,
            CustomCss = duplicate.CustomCss,
            Note = $"Duplicated from '/{source.Slug}'",
            CreatedBy = currentUser
        });

        await LogAuditSafeAsync(currentUser, "DUPLICATE_CUSTOM_PAGE", "CustomPage", duplicate.Id.ToString(), $"Duplicated from {id}");
        return (await GetPageByIdAsync(duplicate.Id))!;
    }

    public async Task<IEnumerable<CustomPageRevisionDto>> GetRevisionsAsync(Guid pageId)
    {
        var revisions = await _revisionRepo.GetByPageIdAsync(pageId);
        return revisions.Select(r => new CustomPageRevisionDto
        {
            Id = r.Id,
            PageId = r.PageId,
            RevisionNumber = r.RevisionNumber,
            Title = r.Title,
            Slug = r.Slug,
            Blocks = ParseJsonElement(r.BlocksJson, "[]"),
            PageSettings = ParsePublicPageSettingsElement(r.PageSettingsJson),
            SeoMeta = ParseJsonElement(r.SeoMetaJson, "{}"),
            CustomFields = ParseJsonElement(r.CustomFieldsJson, "[]"),
            CustomCss = r.CustomCss,
            Note = r.Note,
            CreatedBy = r.CreatedBy,
            CreatedAt = r.CreatedAt
        });
    }

    public async Task<CustomPageDetailDto> RestoreRevisionToDraftAsync(Guid pageId, Guid revisionId, string currentUser)
    {
        var page = await _pageRepo.GetByIdAsync(pageId)
            ?? throw new KeyNotFoundException("Custom page not found.");
        var rev = await _revisionRepo.GetByIdAsync(pageId, revisionId)
            ?? throw new KeyNotFoundException("Revision not found.");

        page.Title = rev.Title;
        page.DraftBlocksJson = rev.BlocksJson;
        page.PageSettingsJson = rev.PageSettingsJson;
        page.SeoMetaJson = rev.SeoMetaJson;
        page.CustomFieldsJson = string.IsNullOrWhiteSpace(rev.CustomFieldsJson) ? "[]" : rev.CustomFieldsJson;
        page.CustomCss = rev.CustomCss;
        page.UpdatedBy = currentUser;

        await _pageRepo.SaveDraftAsync(page);
        await LogAuditSafeAsync(currentUser, "RESTORE_CUSTOM_PAGE_REVISION", "CustomPage", pageId.ToString(), $"Restored revision #{rev.RevisionNumber} into draft");
        return (await GetPageByIdAsync(pageId))!;
    }

    public async Task<IEnumerable<string>> GetDistinctCustomFieldKeysAsync()
        => await _pageRepo.GetDistinctCustomFieldKeysAsync();

    public async Task<CustomPagePreviewTokenDto> CreatePreviewTokenAsync(Guid pageId, string currentUser)
    {
        var page = await _pageRepo.GetByIdAsync(pageId)
            ?? throw new KeyNotFoundException("Custom page not found.");

        await _previewRepo.DeleteExpiredAsync();
        var tokenBytes = RandomNumberGenerator.GetBytes(32);
        var token = Convert.ToHexString(tokenBytes).ToLowerInvariant();
        var expiresAt = DateTime.UtcNow.AddHours(CustomPageEditorConstants.PreviewTokenExpiryHours);

        await _previewRepo.CreateAsync(new CustomPagePreview
        {
            PageId = page.Id,
            Token = token,
            ExpiresAt = expiresAt,
            CreatedBy = currentUser
        });

        return new CustomPagePreviewTokenDto
        {
            Token = token,
            PreviewPath = $"/{page.Slug}?editor_preview=1&preview_token={token}",
            ExpiresAt = expiresAt
        };
    }

    // ───────────────────────────────────────────────────────────────────────────
    // Templates
    // ───────────────────────────────────────────────────────────────────────────

    public async Task<IEnumerable<CustomPageTemplateDto>> GetTemplatesAsync(string? templateType = null)
    {
        await EnsureStarterTemplatesIfEmptyAsync();
        var list = await _templateRepo.GetAllAsync(templateType);
        return list.Select(MapToTemplateDto);
    }

    private async Task EnsureStarterTemplatesIfEmptyAsync()
    {
        var existing = (await _templateRepo.GetAllAsync(null)).ToList();
        if (existing.Any(t => string.Equals(t.TemplateType, "PAGE", StringComparison.OrdinalIgnoreCase)))
            return;

        var defaultBlocks = "[" +
            "{\"id\":\"" + Guid.NewGuid() + "\",\"type\":\"POST_TITLE\",\"content\":{\"level\":1},\"styles\":{}}," +
            "{\"id\":\"" + Guid.NewGuid() + "\",\"type\":\"POST_CONTENT\",\"content\":{},\"styles\":{}}" +
            "]";

        var sidebarBlocks = "[" +
            "{\"id\":\"" + Guid.NewGuid() + "\",\"type\":\"COLUMNS\",\"content\":{\"columnWidths\":[70,30],\"stackOnMobile\":true},\"styles\":{\"dimensions\":{\"blockGap\":\"32px\"}},\"children\":[" +
            "{\"id\":\"" + Guid.NewGuid() + "\",\"type\":\"COLUMN\",\"content\":{},\"styles\":{},\"children\":[" +
            "{\"id\":\"" + Guid.NewGuid() + "\",\"type\":\"POST_CONTENT\",\"content\":{},\"styles\":{}}" +
            "]}," +
            "{\"id\":\"" + Guid.NewGuid() + "\",\"type\":\"COLUMN\",\"content\":{},\"styles\":{},\"children\":[" +
            "{\"id\":\"" + Guid.NewGuid() + "\",\"type\":\"SEARCH\",\"content\":{},\"styles\":{}}," +
            "{\"id\":\"" + Guid.NewGuid() + "\",\"type\":\"LATEST_POSTS\",\"content\":{},\"styles\":{}}" +
            "]}" +
            "]}" +
            "]";

        var noTitleBlocks = "[" +
            "{\"id\":\"" + Guid.NewGuid() + "\",\"type\":\"GROUP\",\"content\":{},\"layout\":{\"type\":\"constrained\",\"contentSize\":\"840px\"},\"styles\":{},\"children\":[" +
            "{\"id\":\"" + Guid.NewGuid() + "\",\"type\":\"POST_CONTENT\",\"content\":{},\"styles\":{}}" +
            "]}" +
            "]";

        var starters = new (string Slug, string Name, string Description, string Blocks, string Settings)[ ]
        {
            ("default", "Default", "Page title followed by the page content slot.", defaultBlocks, "{}"),
            ("pages-sidebar", "Pages Sidebar", "Content slot with a sidebar of widgets.", sidebarBlocks, "{}"),
            ("pages-no-title", "Pages No Title", "Page content slot without the page title header.", noTitleBlocks, "{\"showPageTitle\":false}"),
        };

        foreach (var starter in starters)
        {
            if (await _templateRepo.SlugExistsAsync(starter.Slug)) continue;
            try
            {
                using var doc = JsonDocument.Parse(starter.Blocks);
                var sanitized = _sanitizer.ValidateAndSanitizeBlocksJson(doc.RootElement);
                await _templateRepo.CreateAsync(new CustomPageTemplate
                {
                    Id = Guid.NewGuid(),
                    Slug = starter.Slug,
                    Name = starter.Name,
                    Description = starter.Description,
                    TemplateType = "PAGE",
                    BlocksJson = sanitized,
                    SettingsJson = starter.Settings,
                    IsDefault = false,
                    IsSystem = true,
                    CreatedBy = "system"
                });
            }
            catch
            {
                // Never fail template listing if starter seeding fails for any reason
            }
        }
    }

    public async Task<CustomPageTemplateDto?> GetTemplateByIdAsync(Guid id)
    {
        var item = await _templateRepo.GetByIdAsync(id);
        return item == null ? null : MapToTemplateDto(item);
    }

    public async Task<CustomPageTemplateDto> CreateTemplateAsync(CreateCustomPageTemplateRequest request, string currentUser)
    {
        if (!CustomTemplateType.All.Contains(request.TemplateType.Trim()))
            throw new InvalidOperationException($"Invalid template type '{request.TemplateType}'.");

        var slug = SlugHelper.Slugify(string.IsNullOrWhiteSpace(request.Slug) ? request.Name : request.Slug);
        if (string.IsNullOrWhiteSpace(slug))
            throw new InvalidOperationException("A valid template slug is required.");
        if (await _templateRepo.SlugExistsAsync(slug))
            throw new InvalidOperationException($"Template slug '{slug}' already exists.");

        var template = new CustomPageTemplate
        {
            Id = Guid.NewGuid(),
            Slug = slug,
            Name = request.Name.Trim(),
            Description = request.Description?.Trim(),
            TemplateType = request.TemplateType.Trim().ToUpperInvariant(),
            BlocksJson = _sanitizer.ValidateAndSanitizeBlocksJson(request.Blocks),
            SettingsJson = _sanitizer.NormalizeJsonObjectOrDefault(request.Settings, "{}"),
            IsDefault = request.IsDefault,
            IsSystem = false,
            CreatedBy = currentUser
        };

        await _templateRepo.CreateAsync(template);
        return (await GetTemplateByIdAsync(template.Id)) ?? MapToTemplateDto(template);
    }

    public async Task<CustomPageTemplateDto> UpdateTemplateAsync(Guid id, UpdateCustomPageTemplateRequest request, string currentUser)
    {
        var existing = await _templateRepo.GetByIdAsync(id)
            ?? throw new KeyNotFoundException("Template not found.");

        if (!CustomTemplateType.All.Contains(request.TemplateType.Trim()))
            throw new InvalidOperationException($"Invalid template type '{request.TemplateType}'.");

        var slug = SlugHelper.Slugify(string.IsNullOrWhiteSpace(request.Slug) ? request.Name : request.Slug);
        if (string.IsNullOrWhiteSpace(slug))
            throw new InvalidOperationException("A valid template slug is required.");
        if (await _templateRepo.SlugExistsAsync(slug, id))
            throw new InvalidOperationException($"Template slug '{slug}' already exists.");

        existing.Slug = slug;
        existing.Name = request.Name.Trim();
        existing.Description = request.Description?.Trim();
        existing.TemplateType = request.TemplateType.Trim().ToUpperInvariant();
        existing.BlocksJson = _sanitizer.ValidateAndSanitizeBlocksJson(request.Blocks);
        existing.SettingsJson = _sanitizer.NormalizeJsonObjectOrDefault(request.Settings, existing.SettingsJson);
        existing.IsDefault = request.IsDefault;

        await _templateRepo.UpdateAsync(existing);
        return (await GetTemplateByIdAsync(id)) ?? MapToTemplateDto(existing);
    }

    public async Task<bool> DeleteTemplateAsync(Guid id, string currentUser)
    {
        var existing = await _templateRepo.GetByIdAsync(id);
        if (existing == null) return false;
        if (existing.IsSystem)
            throw new InvalidOperationException("Built-in system templates cannot be deleted.");

        var deleted = await _templateRepo.SoftDeleteAsync(id);
        if (deleted) await LogAuditSafeAsync(currentUser, "DELETE_CUSTOM_TEMPLATE", "CustomPageTemplate", id.ToString());
        return deleted;
    }

    // ───────────────────────────────────────────────────────────────────────────
    // Patterns & Synced Patterns
    // ───────────────────────────────────────────────────────────────────────────

    public async Task<IEnumerable<CustomPagePatternDto>> GetPatternsAsync(string? category = null, bool? syncedOnly = null)
    {
        var list = await _patternRepo.GetAllAsync(category, syncedOnly);
        return list.Select(MapToPatternDto);
    }

    public async Task<CustomPagePatternDto?> GetPatternByIdAsync(Guid id)
    {
        var item = await _patternRepo.GetByIdAsync(id);
        return item == null ? null : MapToPatternDto(item);
    }

    public async Task<CustomPagePatternDto> CreatePatternAsync(CreateCustomPagePatternRequest request, string currentUser)
    {
        var slug = SlugHelper.Slugify(string.IsNullOrWhiteSpace(request.Slug) ? request.Title : request.Slug);
        if (string.IsNullOrWhiteSpace(slug))
            throw new InvalidOperationException("A valid pattern slug is required.");
        if (await _patternRepo.SlugExistsAsync(slug))
            throw new InvalidOperationException($"Pattern slug '{slug}' already exists.");

        var sanitizedBlocks = _sanitizer.ValidateAndSanitizeBlocksJson(request.Blocks);
        EnsureNoTemplatePartsInPattern(sanitizedBlocks);

        var pattern = new CustomPagePattern
        {
            Id = Guid.NewGuid(),
            Slug = slug,
            Title = request.Title.Trim(),
            Category = string.IsNullOrWhiteSpace(request.Category) ? "General" : request.Category.Trim(),
            Description = request.Description?.Trim(),
            IsSynced = request.IsSynced,
            BlocksJson = sanitizedBlocks,
            ThumbnailUrl = _sanitizer.SanitizeSafeUrl(request.ThumbnailUrl),
            CreatedBy = currentUser
        };

        await _patternRepo.CreateAsync(pattern);
        return (await GetPatternByIdAsync(pattern.Id)) ?? MapToPatternDto(pattern);
    }

    public async Task<CustomPagePatternDto> UpdatePatternAsync(Guid id, UpdateCustomPagePatternRequest request, string currentUser)
    {
        var existing = await _patternRepo.GetByIdAsync(id)
            ?? throw new KeyNotFoundException("Pattern not found.");

        var slug = SlugHelper.Slugify(string.IsNullOrWhiteSpace(request.Slug) ? request.Title : request.Slug);
        if (string.IsNullOrWhiteSpace(slug))
            throw new InvalidOperationException("A valid pattern slug is required.");
        if (await _patternRepo.SlugExistsAsync(slug, id))
            throw new InvalidOperationException($"Pattern slug '{slug}' already exists.");

        var sanitizedBlocks = _sanitizer.ValidateAndSanitizeBlocksJson(request.Blocks);
        EnsureNoTemplatePartsInPattern(sanitizedBlocks);

        existing.Slug = slug;
        existing.Title = request.Title.Trim();
        existing.Category = string.IsNullOrWhiteSpace(request.Category) ? "General" : request.Category.Trim();
        existing.Description = request.Description?.Trim();
        existing.IsSynced = request.IsSynced;
        existing.BlocksJson = sanitizedBlocks;
        existing.ThumbnailUrl = _sanitizer.SanitizeSafeUrl(request.ThumbnailUrl);

        await _patternRepo.UpdateAsync(existing);
        return (await GetPatternByIdAsync(id)) ?? MapToPatternDto(existing);
    }

    public async Task<bool> DeletePatternAsync(Guid id, string currentUser)
    {
        var deleted = await _patternRepo.SoftDeleteAsync(id);
        if (deleted) await LogAuditSafeAsync(currentUser, "DELETE_CUSTOM_PATTERN", "CustomPagePattern", id.ToString());
        return deleted;
    }

    private static void EnsureNoTemplatePartsInPattern(string blocksJson)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(blocksJson) ? "[]" : blocksJson);
        if (ContainsTemplatePart(doc.RootElement))
        {
            throw new InvalidOperationException(
                "Template Parts represent site structure and cannot be placed inside a Pattern or Synced Pattern.");
        }
    }

    private static bool ContainsTemplatePart(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (ContainsTemplatePart(item)) return true;
            }
            return false;
        }

        if (element.ValueKind != JsonValueKind.Object) return false;

        if (element.TryGetProperty("type", out var typeProp) &&
            typeProp.ValueKind == JsonValueKind.String &&
            string.Equals(typeProp.GetString(), "TEMPLATE_PART", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var childKey in new[] { "children", "columns", "blocks" })
        {
            if (element.TryGetProperty(childKey, out var nested) && ContainsTemplatePart(nested))
                return true;
        }

        return false;
    }

    // ───────────────────────────────────────────────────────────────────────────
    // Global Styles
    // ───────────────────────────────────────────────────────────────────────────

    public async Task<CustomPageStylesDto> GetGlobalStylesAsync()
    {
        var existing = await _stylesRepo.GetAsync();
        if (existing != null) return MapToStylesDto(existing);

        var created = await _stylesRepo.UpsertAsync(CreateDefaultStyles("system"));
        return MapToStylesDto(created);
    }

    public async Task<CustomPageStylesDto> UpdateGlobalStylesAsync(UpdateCustomPageStylesRequest request, string currentUser)
    {
        var current = await _stylesRepo.GetAsync() ?? CreateDefaultStyles(currentUser);
        var updatedRevisionsJson = AppendStyleRevision(current, currentUser, $"Before updating to {request.ActivePresetName.Trim()}");

        var updated = new CustomPageStyles
        {
            Id = current.Id,
            ActivePresetName = request.ActivePresetName.Trim(),
            PaletteJson = request.Palette.HasValue
                ? _sanitizer.NormalizeJsonObjectOrDefault(request.Palette, current.PaletteJson)
                : current.PaletteJson,
            TypographyJson = request.Typography.HasValue
                ? _sanitizer.NormalizeJsonObjectOrDefault(request.Typography, current.TypographyJson)
                : current.TypographyJson,
            LayoutJson = request.Layout.HasValue
                ? _sanitizer.NormalizeJsonObjectOrDefault(request.Layout, current.LayoutJson)
                : current.LayoutJson,
            BlocksDefaultStylesJson = request.BlocksDefaultStyles.HasValue
                ? _sanitizer.NormalizeJsonObjectOrDefault(request.BlocksDefaultStyles, current.BlocksDefaultStylesJson)
                : current.BlocksDefaultStylesJson,
            SiteIdentityJson = request.SiteIdentity.HasValue
                ? _sanitizer.NormalizeJsonObjectOrDefault(request.SiteIdentity, current.SiteIdentityJson)
                : current.SiteIdentityJson,
            HomepageSettingsJson = request.HomepageSettings.HasValue
                ? _sanitizer.NormalizeJsonObjectOrDefault(request.HomepageSettings, current.HomepageSettingsJson)
                : current.HomepageSettingsJson,
            RevisionsJson = updatedRevisionsJson,
            CustomCss = string.IsNullOrWhiteSpace(request.CustomCss) ? null : _sanitizer.SanitizeCss(request.CustomCss),
            UpdatedBy = currentUser
        };

        var saved = await _stylesRepo.UpsertAsync(updated);
        await LogAuditSafeAsync(currentUser, "UPDATE_CUSTOM_GLOBAL_STYLES", "CustomPageStyles", saved.Id.ToString());
        return MapToStylesDto(saved);
    }

    public async Task<CustomPageStylesDto> ResetGlobalStylesAsync(string currentUser)
    {
        var current = await _stylesRepo.GetAsync();
        var defaults = CreateDefaultStyles(currentUser);
        if (current != null)
        {
            defaults.RevisionsJson = AppendStyleRevision(current, currentUser, "Before reset to defaults");
        }

        var saved = await _stylesRepo.UpsertAsync(defaults);
        await LogAuditSafeAsync(currentUser, "RESET_CUSTOM_GLOBAL_STYLES", "CustomPageStyles", saved.Id.ToString());
        return MapToStylesDto(saved);
    }

    public async Task<CustomPageStylesDto> RestoreStyleRevisionAsync(string revisionId, string currentUser)
    {
        var current = await _stylesRepo.GetAsync()
            ?? throw new InvalidOperationException("Global styles have not been initialized yet.");

        var entries = DeserializeStyleRevisions(current.RevisionsJson);
        var target = entries.FirstOrDefault(r => string.Equals(r.Id, revisionId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException("Style revision not found.");

        var updatedRevisionsJson = AppendStyleRevision(current, currentUser, $"Before restoring Style Rev #{target.RevisionNumber}");

        var restored = new CustomPageStyles
        {
            Id = current.Id,
            ActivePresetName = string.IsNullOrWhiteSpace(target.ActivePresetName) ? "College Default" : target.ActivePresetName,
            PaletteJson = string.IsNullOrWhiteSpace(target.PaletteJson) ? "{}" : target.PaletteJson,
            TypographyJson = string.IsNullOrWhiteSpace(target.TypographyJson) ? "{}" : target.TypographyJson,
            LayoutJson = string.IsNullOrWhiteSpace(target.LayoutJson) ? "{}" : target.LayoutJson,
            BlocksDefaultStylesJson = string.IsNullOrWhiteSpace(target.BlocksDefaultStylesJson) ? "{}" : target.BlocksDefaultStylesJson,
            SiteIdentityJson = string.IsNullOrWhiteSpace(target.SiteIdentityJson) ? current.SiteIdentityJson : target.SiteIdentityJson,
            HomepageSettingsJson = string.IsNullOrWhiteSpace(target.HomepageSettingsJson) ? current.HomepageSettingsJson : target.HomepageSettingsJson,
            RevisionsJson = updatedRevisionsJson,
            CustomCss = target.CustomCss,
            UpdatedBy = currentUser
        };

        var saved = await _stylesRepo.UpsertAsync(restored);
        await LogAuditSafeAsync(currentUser, "RESTORE_CUSTOM_GLOBAL_STYLE_REVISION", "CustomPageStyles", saved.Id.ToString(), $"Restored style revision #{target.RevisionNumber}");
        return MapToStylesDto(saved);
    }

    public async Task<CustomPageSiteExportDto> ExportSitePackageAsync()
    {
        var styles = await GetGlobalStylesAsync();
        var templates = (await GetTemplatesAsync()).ToList();
        var patterns = (await GetPatternsAsync()).ToList();
        var pagesResult = await _pageRepo.GetPaginatedAsync(new CustomPageFilterRequest { Page = 1, PageSize = 500 });

        return new CustomPageSiteExportDto
        {
            ExportedAt = DateTime.UtcNow,
            SchemaVersion = "1.0",
            GlobalStyles = styles,
            Templates = templates,
            Patterns = patterns,
            Pages = pagesResult.Items.Select(MapToDetail).ToList()
        };
    }

    // ───────────────────────────────────────────────────────────────────────────
    // Helpers
    // ───────────────────────────────────────────────────────────────────────────

    private static string NormalizeAndValidateSlug(string rawSlug)
    {
        var slug = SlugHelper.Slugify(rawSlug);
        if (string.IsNullOrWhiteSpace(slug))
            throw new InvalidOperationException("A valid URL slug is required.");

        if (CustomPageEditorConstants.ReservedSlugs.Contains(slug))
            throw new InvalidOperationException($"Slug '{slug}' is reserved by the platform.");

        return slug;
    }

    private async Task EnsureSlugAvailableAsync(string slug, Guid? excludePageId, bool overrideLegacyPage)
    {
        if (await _pageRepo.SlugExistsAsync(slug, excludePageId))
            throw new InvalidOperationException($"A custom page with slug '{slug}' already exists.");

        if (!overrideLegacyPage && await _legacySlugRepo.SlugExistsInLegacyPagesAsync(slug))
            throw new InvalidOperationException($"Slug '{slug}' is already used by an existing website page. Choose another slug or enable 'Override legacy page'.");
    }

    private async Task<string> ResolveUniqueAvailableSlugAsync(string baseSlug, bool overrideLegacyPage)
    {
        var candidate = baseSlug;
        for (var i = 2; i <= 100; i++)
        {
            var customExists = await _pageRepo.SlugExistsAsync(candidate, null);
            var legacyExists = !overrideLegacyPage && await _legacySlugRepo.SlugExistsInLegacyPagesAsync(candidate);
            if (!customExists && !legacyExists)
                return candidate;

            candidate = $"{baseSlug}-{i}";
        }

        return $"{baseSlug}-{Guid.NewGuid().ToString("N")[..6]}";
    }

    private async Task LogAuditSafeAsync(string username, string action, string entityType, string entityId, string? details = null)
    {
        try
        {
            var tenantId = _tenantContext.IsResolved ? _tenantContext.TenantId : (Guid?)null;
            await _audit.LogActionAsync(username, action, entityType, entityId, details, tenantId);
        }
        catch
        {
            // Never fail primary CMS persistence if audit log insertion fails
        }
    }

    internal static CustomPageSummaryDto MapToSummary(CustomPage page) => new()
    {
        Id = page.Id,
        Slug = page.Slug,
        Title = page.Title,
        Excerpt = page.Excerpt,
        FeaturedImageUrl = page.FeaturedImageUrl,
        Status = page.Status,
        TemplateId = page.TemplateId,
        ShowHeaderFooter = page.ShowHeaderFooter,
        OverrideLegacyPage = page.OverrideLegacyPage,
        CurrentRevision = page.CurrentRevision,
        RevisionCount = page.RevisionCount,
        HasUnpublishedChanges = !string.IsNullOrWhiteSpace(page.DraftBlocksJson),
        PublishedAt = page.PublishedAt,
        ScheduledAt = page.ScheduledAt,
        CreatedBy = page.CreatedBy,
        UpdatedBy = page.UpdatedBy,
        CreatedAt = page.CreatedAt,
        UpdatedAt = page.UpdatedAt
    };

    internal static CustomPageDetailDto MapToDetail(CustomPage page) => new()
    {
        Id = page.Id,
        Slug = page.Slug,
        Title = page.Title,
        Excerpt = page.Excerpt,
        FeaturedImageUrl = page.FeaturedImageUrl,
        Status = page.Status,
        TemplateId = page.TemplateId,
        ShowHeaderFooter = page.ShowHeaderFooter,
        OverrideLegacyPage = page.OverrideLegacyPage,
        CurrentRevision = page.CurrentRevision,
        RevisionCount = page.RevisionCount,
        HasUnpublishedChanges = !string.IsNullOrWhiteSpace(page.DraftBlocksJson),
        PublishedAt = page.PublishedAt,
        ScheduledAt = page.ScheduledAt,
        CreatedBy = page.CreatedBy,
        UpdatedBy = page.UpdatedBy,
        CreatedAt = page.CreatedAt,
        UpdatedAt = page.UpdatedAt,
        Blocks = ParseJsonElement(page.BlocksJson, "[]"),
        DraftBlocks = string.IsNullOrWhiteSpace(page.DraftBlocksJson) ? null : ParseJsonElement(page.DraftBlocksJson, "[]"),
        PageSettings = ParsePublicPageSettingsElement(page.PageSettingsJson),
        SeoMeta = ParseJsonElement(page.SeoMetaJson, "{}"),
        CustomFields = ParseJsonElement(page.CustomFieldsJson, "[]"),
        CustomCss = page.CustomCss
    };

    internal static CustomPageTemplateDto MapToTemplateDto(CustomPageTemplate template) => new()
    {
        Id = template.Id,
        Slug = template.Slug,
        Name = template.Name,
        Description = template.Description,
        TemplateType = template.TemplateType,
        Blocks = ParseJsonElement(template.BlocksJson, "[]"),
        Settings = ParseJsonElement(template.SettingsJson, "{}"),
        IsDefault = template.IsDefault,
        IsSystem = template.IsSystem,
        CreatedBy = template.CreatedBy,
        CreatedAt = template.CreatedAt,
        UpdatedAt = template.UpdatedAt
    };

    internal static CustomPagePatternDto MapToPatternDto(CustomPagePattern pattern) => new()
    {
        Id = pattern.Id,
        Slug = pattern.Slug,
        Title = pattern.Title,
        Category = pattern.Category,
        Description = pattern.Description,
        IsSynced = pattern.IsSynced,
        Blocks = ParseJsonElement(pattern.BlocksJson, "[]"),
        ThumbnailUrl = pattern.ThumbnailUrl,
        CreatedBy = pattern.CreatedBy,
        CreatedAt = pattern.CreatedAt,
        UpdatedAt = pattern.UpdatedAt
    };

    internal static CustomPageStylesDto MapToStylesDto(CustomPageStyles styles)
    {
        var storedRevisions = DeserializeStyleRevisions(styles.RevisionsJson);
        return new CustomPageStylesDto
        {
            Id = styles.Id,
            ActivePresetName = styles.ActivePresetName,
            Palette = ParseJsonElement(styles.PaletteJson, "{}"),
            Typography = ParseJsonElement(styles.TypographyJson, "{}"),
            Layout = ParseJsonElement(styles.LayoutJson, "{}"),
            BlocksDefaultStyles = ParseJsonElement(styles.BlocksDefaultStylesJson, "{}"),
            SiteIdentity = ParseJsonElement(styles.SiteIdentityJson, "{\"logoUrl\":\"\",\"siteIconUrl\":\"\",\"useLogoAsIcon\":false,\"siteTitle\":\"\",\"siteTagline\":\"\"}"),
            HomepageSettings = ParseJsonElement(styles.HomepageSettingsJson, "{\"mode\":\"DEFAULT\",\"homepagePageId\":null}"),
            CustomCss = styles.CustomCss,
            Revisions = storedRevisions.Select(r => new CustomPageStyleRevisionDto
            {
                Id = r.Id,
                RevisionNumber = r.RevisionNumber,
                ActivePresetName = r.ActivePresetName,
                Palette = ParseJsonElement(r.PaletteJson, "{}"),
                Typography = ParseJsonElement(r.TypographyJson, "{}"),
                Layout = ParseJsonElement(r.LayoutJson, "{}"),
                BlocksDefaultStyles = ParseJsonElement(r.BlocksDefaultStylesJson, "{}"),
                SiteIdentity = ParseJsonElement(r.SiteIdentityJson, "{\"logoUrl\":\"\",\"siteIconUrl\":\"\",\"useLogoAsIcon\":false,\"siteTitle\":\"\",\"siteTagline\":\"\"}"),
                HomepageSettings = ParseJsonElement(r.HomepageSettingsJson, "{\"mode\":\"DEFAULT\",\"homepagePageId\":null}"),
                CustomCss = r.CustomCss,
                Note = r.Note,
                UpdatedBy = r.UpdatedBy,
                UpdatedAt = r.UpdatedAt
            }).ToList(),
            UpdatedBy = styles.UpdatedBy,
            UpdatedAt = styles.UpdatedAt
        };
    }

    private sealed class StoredStyleRevisionEntry
    {
        public string Id { get; set; } = string.Empty;
        public int RevisionNumber { get; set; }
        public string ActivePresetName { get; set; } = "College Default";
        public string PaletteJson { get; set; } = "{}";
        public string TypographyJson { get; set; } = "{}";
        public string LayoutJson { get; set; } = "{}";
        public string BlocksDefaultStylesJson { get; set; } = "{}";
        public string SiteIdentityJson { get; set; } = "{}";
        public string HomepageSettingsJson { get; set; } = "{}";
        public string? CustomCss { get; set; }
        public string Note { get; set; } = string.Empty;
        public string UpdatedBy { get; set; } = "system";
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }

    private static List<StoredStyleRevisionEntry> DeserializeStyleRevisions(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<StoredStyleRevisionEntry>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static string AppendStyleRevision(CustomPageStyles current, string actor, string note)
    {
        var list = DeserializeStyleRevisions(current.RevisionsJson);
        var nextNumber = list.Count == 0 ? 1 : list.Max(r => r.RevisionNumber) + 1;
        list.Insert(0, new StoredStyleRevisionEntry
        {
            Id = Guid.NewGuid().ToString("N"),
            RevisionNumber = nextNumber,
            ActivePresetName = current.ActivePresetName,
            PaletteJson = current.PaletteJson,
            TypographyJson = current.TypographyJson,
            LayoutJson = current.LayoutJson,
            BlocksDefaultStylesJson = current.BlocksDefaultStylesJson,
            SiteIdentityJson = current.SiteIdentityJson,
            HomepageSettingsJson = current.HomepageSettingsJson,
            CustomCss = current.CustomCss,
            Note = note,
            UpdatedBy = string.IsNullOrWhiteSpace(current.UpdatedBy) ? actor : current.UpdatedBy,
            UpdatedAt = current.UpdatedAt == default ? DateTime.UtcNow : current.UpdatedAt
        });

        // Cap stored style snapshots cleanly to the most recent 30 entries
        if (list.Count > 30)
        {
            list = list.Take(30).ToList();
        }

        return JsonSerializer.Serialize(list);
    }

    internal static CustomPageStyles CreateDefaultStyles(string updatedBy) => new()
    {
        Id = Guid.NewGuid(),
        ActivePresetName = "College Default",
        PaletteJson = "{\"primary\":\"#1d4ed8\",\"secondary\":\"#0f172a\",\"accent\":\"#f59e0b\",\"background\":\"#ffffff\",\"surface\":\"#f8fafc\",\"text\":\"#0f172a\",\"mutedText\":\"#475569\"}",
        TypographyJson = "{\"headingFont\":\"Inter, system-ui, sans-serif\",\"bodyFont\":\"Inter, system-ui, sans-serif\",\"baseFontSize\":\"16px\",\"lineHeight\":\"1.6\",\"customFonts\":[]}",
        LayoutJson = "{\"contentSize\":\"840px\",\"wideSize\":\"1240px\",\"blockGap\":\"24px\",\"paddingX\":\"24px\"}",
        BlocksDefaultStylesJson = "{}",
        SiteIdentityJson = "{\"logoUrl\":\"\",\"siteIconUrl\":\"\",\"useLogoAsIcon\":false,\"siteTitle\":\"\",\"siteTagline\":\"\"}",
        HomepageSettingsJson = "{\"mode\":\"DEFAULT\",\"homepagePageId\":null}",
        RevisionsJson = "[]",
        CustomCss = null,
        UpdatedBy = updatedBy
    };

    internal static JsonElement ParseJsonElement(string? rawJson, string fallback)
    {
        var json = string.IsNullOrWhiteSpace(rawJson) ? fallback : rawJson;
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    public static string ExtractPageVisibility(string? rawSettingsJson)
    {
        if (string.IsNullOrWhiteSpace(rawSettingsJson)) return "PUBLIC";
        try
        {
            if (JsonNode.Parse(rawSettingsJson) is JsonObject obj &&
                obj.TryGetPropertyValue("visibility", out var vNode) &&
                vNode != null)
            {
                var v = vNode.ToString().Trim().ToUpperInvariant();
                if (v is "PRIVATE" or "PASSWORD" or "PUBLIC") return v;
            }
        }
        catch
        {
            // Fall back safely to PUBLIC
        }
        return "PUBLIC";
    }

    public static bool VerifyPagePassword(string? rawSettingsJson, string candidatePassword)
    {
        if (string.IsNullOrWhiteSpace(rawSettingsJson) || string.IsNullOrWhiteSpace(candidatePassword))
            return false;
        try
        {
            if (JsonNode.Parse(rawSettingsJson) is JsonObject obj &&
                obj.TryGetPropertyValue("passwordHash", out var hashNode) &&
                hashNode != null)
            {
                var hash = hashNode.ToString();
                if (!string.IsNullOrWhiteSpace(hash))
                    return BCrypt.Net.BCrypt.Verify(candidatePassword, hash);
            }
        }
        catch
        {
            return false;
        }
        return false;
    }

    public static JsonElement ParsePublicPageSettingsElement(string? rawSettingsJson)
    {
        if (string.IsNullOrWhiteSpace(rawSettingsJson))
            return ParseJsonElement("{}", "{}");
        try
        {
            if (JsonNode.Parse(rawSettingsJson) is JsonObject obj)
            {
                var hasHash = obj.TryGetPropertyValue("passwordHash", out var hn) && !string.IsNullOrWhiteSpace(hn?.ToString());
                obj.Remove("passwordHash");
                obj.Remove("newPassword");
                obj.Remove("pagePassword");
                if (hasHash) obj["hasPassword"] = true;
                return ParseJsonElement(obj.ToJsonString(), "{}");
            }
        }
        catch
        {
            // Fallback empty settings object
        }
        return ParseJsonElement("{}", "{}");
    }

    public static string SecurePageSettingsJson(string rawNewSettingsJson, string? existingSettingsJson)
    {
        try
        {
            var nextObj = JsonNode.Parse(string.IsNullOrWhiteSpace(rawNewSettingsJson) ? "{}" : rawNewSettingsJson) as JsonObject
                ?? new JsonObject();

            var visibility = nextObj.TryGetPropertyValue("visibility", out var visNode) && visNode != null
                ? visNode.ToString().Trim().ToUpperInvariant()
                : "PUBLIC";
            if (visibility is not ("PUBLIC" or "PRIVATE" or "PASSWORD"))
                visibility = "PUBLIC";
            nextObj["visibility"] = visibility;

            string? plainNewPwd = null;
            if (nextObj.TryGetPropertyValue("newPassword", out var newPwdNode) && newPwdNode != null)
                plainNewPwd = newPwdNode.ToString();
            else if (nextObj.TryGetPropertyValue("pagePassword", out var legPwdNode) && legPwdNode != null)
                plainNewPwd = legPwdNode.ToString();

            nextObj.Remove("newPassword");
            nextObj.Remove("pagePassword");

            string? preservedHash = null;
            if (!string.IsNullOrWhiteSpace(existingSettingsJson) &&
                JsonNode.Parse(existingSettingsJson) is JsonObject prevObj &&
                prevObj.TryGetPropertyValue("passwordHash", out var prevHashNode))
            {
                preservedHash = prevHashNode?.ToString();
            }

            if (visibility == "PASSWORD")
            {
                if (!string.IsNullOrWhiteSpace(plainNewPwd))
                {
                    nextObj["passwordHash"] = BCrypt.Net.BCrypt.HashPassword(plainNewPwd);
                    nextObj["hasPassword"] = true;
                }
                else if (!string.IsNullOrWhiteSpace(preservedHash))
                {
                    nextObj["passwordHash"] = preservedHash;
                    nextObj["hasPassword"] = true;
                }
                else
                {
                    nextObj.Remove("passwordHash");
                    nextObj["hasPassword"] = false;
                }
            }
            else
            {
                nextObj.Remove("passwordHash");
                nextObj["hasPassword"] = false;
            }

            return nextObj.ToJsonString();
        }
        catch
        {
            return "{}";
        }
    }
}
