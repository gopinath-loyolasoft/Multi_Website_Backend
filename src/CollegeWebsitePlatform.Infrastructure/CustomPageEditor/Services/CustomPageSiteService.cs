using System.Text.Json;
using System.Text.Json.Nodes;
using CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;
using CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;
using CollegeWebsitePlatform.Domain.Common;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Constants;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Entities;

namespace CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Services;

public class CustomPageSiteService : ICustomPageSiteService
{
    private readonly ICustomPageRepository _pageRepo;
    private readonly ICustomPageTemplateRepository _templateRepo;
    private readonly ICustomPagePatternRepository _patternRepo;
    private readonly ICustomPageStylesRepository _stylesRepo;
    private readonly ICustomPagePreviewRepository _previewRepo;

    public CustomPageSiteService(
        ICustomPageRepository pageRepo,
        ICustomPageTemplateRepository templateRepo,
        ICustomPagePatternRepository patternRepo,
        ICustomPageStylesRepository stylesRepo,
        ICustomPagePreviewRepository previewRepo)
    {
        _pageRepo = pageRepo;
        _templateRepo = templateRepo;
        _patternRepo = patternRepo;
        _stylesRepo = stylesRepo;
        _previewRepo = previewRepo;
    }

    public async Task<PublicCustomPageDto?> GetPublicPageBySlugAsync(
        string slug,
        bool includeDraft = false,
        string? previewToken = null)
    {
        var normalizedSlug = SlugHelper.Slugify(slug);
        if (string.IsNullOrWhiteSpace(normalizedSlug)) return null;

        var styles = await _stylesRepo.GetAsync() ?? CustomPageEditorService.CreateDefaultStyles("system");

        // WordPress Reading & Front Page Template Precedence when resolving site root ('home')
        if (normalizedSlug == "home" && !includeDraft && string.IsNullOrWhiteSpace(previewToken))
        {
            var frontPageTpl = await _templateRepo.GetActiveByTypeAsync(CustomTemplateType.FrontPage);
            if (frontPageTpl != null)
            {
                var frontBlocks = await ExpandSyncedPatternsAsync(frontPageTpl.BlocksJson);
                return new PublicCustomPageDto
                {
                    Id = frontPageTpl.Id,
                    Slug = "home",
                    Title = frontPageTpl.Name,
                    ShowHeaderFooter = true,
                    OverrideLegacyPage = true,
                    IsPreview = false,
                    Blocks = frontBlocks,
                    PageSettings = CustomPageEditorService.ParseJsonElement(frontPageTpl.SettingsJson, "{}"),
                    SeoMeta = CustomPageEditorService.ParseJsonElement("{}", "{}"),
                    CustomFields = CustomPageEditorService.ParseJsonElement("[]", "[]"),
                    Template = CustomPageEditorService.MapToTemplateDto(frontPageTpl),
                    GlobalStyles = CustomPageEditorService.MapToStylesDto(styles),
                    PublishedAt = frontPageTpl.UpdatedAt
                };
            }

            if (TryExtractStaticHomepageId(styles.HomepageSettingsJson, out var staticHomeId))
            {
                var staticHome = await _pageRepo.GetByIdAsync(staticHomeId);
                if (staticHome != null && IsPageLive(staticHome)
                    && CustomPageEditorService.ExtractPageVisibility(staticHome.PageSettingsJson) == "PUBLIC")
                {
                    var staticBlocks = await ExpandSyncedPatternsAsync(staticHome.BlocksJson);
                    var staticTemplate = staticHome.TemplateId.HasValue ? await _templateRepo.GetByIdAsync(staticHome.TemplateId.Value) : null;
                    return new PublicCustomPageDto
                    {
                        Id = staticHome.Id,
                        Slug = staticHome.Slug,
                        Title = staticHome.Title,
                        Excerpt = staticHome.Excerpt,
                        FeaturedImageUrl = staticHome.FeaturedImageUrl,
                        ShowHeaderFooter = staticHome.ShowHeaderFooter,
                        OverrideLegacyPage = true,
                        IsPreview = false,
                        Blocks = staticBlocks,
                        PageSettings = CustomPageEditorService.ParsePublicPageSettingsElement(staticHome.PageSettingsJson),
                        SeoMeta = CustomPageEditorService.ParseJsonElement(staticHome.SeoMetaJson, "{}"),
                        CustomFields = CustomPageEditorService.ParseJsonElement(staticHome.CustomFieldsJson, "[]"),
                        CustomCss = staticHome.CustomCss,
                        Template = staticTemplate == null ? null : CustomPageEditorService.MapToTemplateDto(staticTemplate),
                        GlobalStyles = CustomPageEditorService.MapToStylesDto(styles),
                        PublishedAt = staticHome.PublishedAt
                    };
                }
            }
        }

        var page = await _pageRepo.GetBySlugAsync(normalizedSlug);
        if (page == null) return null;

        bool hasValidPreviewToken = false;
        if (!string.IsNullOrWhiteSpace(previewToken))
        {
            var tokenEntry = await _previewRepo.GetValidByTokenAsync(previewToken.Trim());
            hasValidPreviewToken = tokenEntry != null && tokenEntry.PageId == page.Id;
        }

        var canViewDraft = includeDraft || hasValidPreviewToken;
        var isLive = IsPageLive(page);

        if (!isLive && !canViewDraft)
            return null;

        var visibility = CustomPageEditorService.ExtractPageVisibility(page.PageSettingsJson);
        if (visibility == "PRIVATE" && !canViewDraft)
            return null;

        var isPasswordProtected = visibility == "PASSWORD";
        if (isPasswordProtected && !canViewDraft)
        {
            return new PublicCustomPageDto
            {
                Id = page.Id,
                Slug = page.Slug,
                Title = page.Title,
                ShowHeaderFooter = page.ShowHeaderFooter,
                OverrideLegacyPage = page.OverrideLegacyPage,
                IsPreview = false,
                IsPasswordProtected = true,
                IsPasswordLocked = true,
                Blocks = CustomPageEditorService.ParseJsonElement("[]", "[]"),
                PageSettings = CustomPageEditorService.ParsePublicPageSettingsElement(page.PageSettingsJson),
                SeoMeta = CustomPageEditorService.ParseJsonElement("{}", "{}"),
                CustomFields = CustomPageEditorService.ParseJsonElement("[]", "[]"),
                GlobalStyles = CustomPageEditorService.MapToStylesDto(styles),
                PublishedAt = page.PublishedAt
            };
        }

        var rawBlocksJson = canViewDraft && !string.IsNullOrWhiteSpace(page.DraftBlocksJson)
            ? page.DraftBlocksJson
            : page.BlocksJson;

        var expandedBlocks = await ExpandSyncedPatternsAsync(rawBlocksJson);
        var template = page.TemplateId.HasValue ? await _templateRepo.GetByIdAsync(page.TemplateId.Value) : null;
        CustomPageTemplateDto? templateDto = null;
        if (template != null)
        {
            templateDto = CustomPageEditorService.MapToTemplateDto(template);
            templateDto.Blocks = await ExpandSyncedPatternsAsync(template.BlocksJson);
        }

        return new PublicCustomPageDto
        {
            Id = page.Id,
            Slug = page.Slug,
            Title = page.Title,
            Excerpt = page.Excerpt,
            FeaturedImageUrl = page.FeaturedImageUrl,
            ShowHeaderFooter = page.ShowHeaderFooter,
            OverrideLegacyPage = page.OverrideLegacyPage,
            IsPreview = canViewDraft && (!isLive || !string.IsNullOrWhiteSpace(page.DraftBlocksJson)),
            IsPasswordProtected = isPasswordProtected,
            IsPasswordLocked = false,
            Blocks = expandedBlocks,
            PageSettings = CustomPageEditorService.ParsePublicPageSettingsElement(page.PageSettingsJson),
            SeoMeta = CustomPageEditorService.ParseJsonElement(page.SeoMetaJson, "{}"),
            CustomFields = CustomPageEditorService.ParseJsonElement(page.CustomFieldsJson, "[]"),
            CustomCss = page.CustomCss,
            Template = templateDto,
            GlobalStyles = CustomPageEditorService.MapToStylesDto(styles),
            PublishedAt = page.PublishedAt
        };
    }

    public async Task<PublicCustomPageDto?> UnlockPublicPageAsync(string slug, string password)
    {
        var normalizedSlug = SlugHelper.Slugify(slug);
        if (string.IsNullOrWhiteSpace(normalizedSlug) || string.IsNullOrWhiteSpace(password))
            return null;

        var page = await _pageRepo.GetBySlugAsync(normalizedSlug);
        if (page == null || !IsPageLive(page)) return null;

        var visibility = CustomPageEditorService.ExtractPageVisibility(page.PageSettingsJson);
        if (visibility == "PRIVATE") return null;

        if (visibility == "PASSWORD" && !CustomPageEditorService.VerifyPagePassword(page.PageSettingsJson, password))
            return null;

        var styles = await _stylesRepo.GetAsync() ?? CustomPageEditorService.CreateDefaultStyles("system");
        var expandedBlocks = await ExpandSyncedPatternsAsync(page.BlocksJson);
        var template = page.TemplateId.HasValue ? await _templateRepo.GetByIdAsync(page.TemplateId.Value) : null;
        CustomPageTemplateDto? templateDto = null;
        if (template != null)
        {
            templateDto = CustomPageEditorService.MapToTemplateDto(template);
            templateDto.Blocks = await ExpandSyncedPatternsAsync(template.BlocksJson);
        }

        return new PublicCustomPageDto
        {
            Id = page.Id,
            Slug = page.Slug,
            Title = page.Title,
            Excerpt = page.Excerpt,
            FeaturedImageUrl = page.FeaturedImageUrl,
            ShowHeaderFooter = page.ShowHeaderFooter,
            OverrideLegacyPage = page.OverrideLegacyPage,
            IsPreview = false,
            IsPasswordProtected = visibility == "PASSWORD",
            IsPasswordLocked = false,
            Blocks = expandedBlocks,
            PageSettings = CustomPageEditorService.ParsePublicPageSettingsElement(page.PageSettingsJson),
            SeoMeta = CustomPageEditorService.ParseJsonElement(page.SeoMetaJson, "{}"),
            CustomFields = CustomPageEditorService.ParseJsonElement(page.CustomFieldsJson, "[]"),
            CustomCss = page.CustomCss,
            Template = templateDto,
            GlobalStyles = CustomPageEditorService.MapToStylesDto(styles),
            PublishedAt = page.PublishedAt
        };
    }

    public async Task<IEnumerable<CustomPageNavItemDto>> GetPublishedNavListAsync()
    {
        var pages = await _pageRepo.GetPublishedNavListAsync();
        return pages
            .Where(p => CustomPageEditorService.ExtractPageVisibility(p.PageSettingsJson) != "PRIVATE")
            .Select(p => new CustomPageNavItemDto
            {
                Id = p.Id,
                Slug = p.Slug,
                Title = p.Title,
                Excerpt = p.Excerpt,
                PublishedAt = p.PublishedAt
            });
    }

    public async Task<CustomPageStylesDto> GetPublicGlobalStylesAsync()
    {
        var styles = await _stylesRepo.GetAsync() ?? CustomPageEditorService.CreateDefaultStyles("system");
        return CustomPageEditorService.MapToStylesDto(styles);
    }

    private static bool IsPageLive(CustomPage page) =>
        string.Equals(page.Status, CustomPageStatus.Published, StringComparison.OrdinalIgnoreCase)
        || (string.Equals(page.Status, CustomPageStatus.Scheduled, StringComparison.OrdinalIgnoreCase)
            && page.ScheduledAt.HasValue && page.ScheduledAt.Value <= DateTime.UtcNow);

    private static bool TryExtractStaticHomepageId(string? homepageJson, out Guid pageId)
    {
        pageId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(homepageJson)) return false;
        try
        {
            using var doc = JsonDocument.Parse(homepageJson);
            var root = doc.RootElement;
            if (!root.TryGetProperty("mode", out var modeProp) ||
                !string.Equals(modeProp.GetString(), "STATIC_PAGE", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            if (root.TryGetProperty("homepagePageId", out var idProp) && idProp.ValueKind == JsonValueKind.String)
            {
                return Guid.TryParse(idProp.GetString(), out pageId);
            }
        }
        catch
        {
            return false;
        }
        return false;
    }

    private async Task<JsonElement> ExpandSyncedPatternsAsync(string? rawBlocksJson)
    {
        var json = string.IsNullOrWhiteSpace(rawBlocksJson) ? "[]" : rawBlocksJson;
        var rootArray = JsonNode.Parse(json) as JsonArray;
        if (rootArray == null) return CustomPageEditorService.ParseJsonElement("[]", "[]");

        var patternIds = new HashSet<Guid>();
        var templateIds = new HashSet<Guid>();
        CollectBlockRefIds(rootArray, patternIds, templateIds);

        var patternsMap = patternIds.Count > 0
            ? await _patternRepo.GetByIdsAsync(patternIds)
            : new Dictionary<Guid, CustomPagePattern>();

        Dictionary<Guid, CustomPageTemplate> templatesMap;
        if (templateIds.Count > 0)
        {
            var allTemplates = await _templateRepo.GetAllAsync();
            templatesMap = allTemplates.ToDictionary(t => t.Id);
            // Collect any synced pattern IDs referenced inside resolved template parts too
            foreach (var tplId in templateIds)
            {
                if (templatesMap.TryGetValue(tplId, out var tpl) &&
                    JsonNode.Parse(string.IsNullOrWhiteSpace(tpl.BlocksJson) ? "[]" : tpl.BlocksJson) is JsonArray tplArr)
                {
                    var extraPatternIds = new HashSet<Guid>();
                    var extraTemplateIds = new HashSet<Guid>();
                    CollectBlockRefIds(tplArr, extraPatternIds, extraTemplateIds);
                    foreach (var ep in extraPatternIds) patternIds.Add(ep);
                }
            }
            if (patternIds.Count > patternsMap.Count)
            {
                patternsMap = await _patternRepo.GetByIdsAsync(patternIds);
            }
        }
        else
        {
            templatesMap = new Dictionary<Guid, CustomPageTemplate>();
        }

        if (patternsMap.Count > 0 || templatesMap.Count > 0)
        {
            ExpandNodes(
                rootArray,
                patternsMap,
                templatesMap,
                visitedPatternIds: new HashSet<Guid>(),
                visitedTemplateIds: new HashSet<Guid>(),
                depth: 0);
        }

        using var doc = JsonDocument.Parse(rootArray.ToJsonString());
        return doc.RootElement.Clone();
    }

    private static void CollectBlockRefIds(JsonArray array, HashSet<Guid> patternIds, HashSet<Guid> templateIds)
    {
        foreach (var item in array)
        {
            if (item is not JsonObject obj) continue;

            if (IsSyncedPatternNode(obj, out var patternId))
                patternIds.Add(patternId);

            if (IsTemplatePartNode(obj, out var templateId))
                templateIds.Add(templateId);

            if (obj.TryGetPropertyValue("children", out var ch) && ch is JsonArray chArr) CollectBlockRefIds(chArr, patternIds, templateIds);
            if (obj.TryGetPropertyValue("columns", out var cols) && cols is JsonArray colsArr) CollectBlockRefIds(colsArr, patternIds, templateIds);
            if (obj.TryGetPropertyValue("blocks", out var bl) && bl is JsonArray blArr) CollectBlockRefIds(blArr, patternIds, templateIds);
        }
    }

    private static void ExpandNodes(
        JsonArray array,
        Dictionary<Guid, CustomPagePattern> patternsMap,
        Dictionary<Guid, CustomPageTemplate> templatesMap,
        HashSet<Guid> visitedPatternIds,
        HashSet<Guid> visitedTemplateIds,
        int depth)
    {
        if (depth >= CustomPageEditorConstants.MaxBlockNestingDepth) return;

        foreach (var item in array)
        {
            if (item is not JsonObject obj) continue;

            if (IsSyncedPatternNode(obj, out var patternId)
                && !visitedPatternIds.Contains(patternId)
                && patternsMap.TryGetValue(patternId, out var pattern))
            {
                var patternBlocks = JsonNode.Parse(string.IsNullOrWhiteSpace(pattern.BlocksJson) ? "[]" : pattern.BlocksJson) as JsonArray;
                if (patternBlocks != null)
                {
                    visitedPatternIds.Add(patternId);
                    ExpandNodes(patternBlocks, patternsMap, templatesMap, visitedPatternIds, visitedTemplateIds, depth + 1);
                    obj["resolvedBlocks"] = patternBlocks;
                    visitedPatternIds.Remove(patternId);
                }
            }
            else if (IsTemplatePartNode(obj, out var templatePartId)
                && !visitedTemplateIds.Contains(templatePartId)
                && templatesMap.TryGetValue(templatePartId, out var part))
            {
                var partBlocks = JsonNode.Parse(string.IsNullOrWhiteSpace(part.BlocksJson) ? "[]" : part.BlocksJson) as JsonArray;
                if (partBlocks != null)
                {
                    visitedTemplateIds.Add(templatePartId);
                    ExpandNodes(partBlocks, patternsMap, templatesMap, visitedPatternIds, visitedTemplateIds, depth + 1);
                    obj["resolvedBlocks"] = partBlocks;
                    visitedTemplateIds.Remove(templatePartId);
                }
            }

            if (obj.TryGetPropertyValue("children", out var ch) && ch is JsonArray chArr)
                ExpandNodes(chArr, patternsMap, templatesMap, visitedPatternIds, visitedTemplateIds, depth + 1);
            if (obj.TryGetPropertyValue("columns", out var cols) && cols is JsonArray colsArr)
                ExpandNodes(colsArr, patternsMap, templatesMap, visitedPatternIds, visitedTemplateIds, depth + 1);
            if (obj.TryGetPropertyValue("blocks", out var bl) && bl is JsonArray blArr)
                ExpandNodes(blArr, patternsMap, templatesMap, visitedPatternIds, visitedTemplateIds, depth + 1);
        }
    }

    private static bool IsSyncedPatternNode(JsonObject obj, out Guid patternId)
    {
        patternId = Guid.Empty;
        if (!obj.TryGetPropertyValue("type", out var typeNode) ||
            !string.Equals(typeNode?.ToString(), "SYNCED_PATTERN", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (obj.TryGetPropertyValue("patternId", out var directId) && Guid.TryParse(directId?.ToString(), out patternId))
            return true;

        if (obj.TryGetPropertyValue("content", out var contentNode) && contentNode is JsonObject contentObj &&
            contentObj.TryGetPropertyValue("patternId", out var nestedId) && Guid.TryParse(nestedId?.ToString(), out patternId))
            return true;

        return false;
    }

    private static bool IsTemplatePartNode(JsonObject obj, out Guid templatePartId)
    {
        templatePartId = Guid.Empty;
        if (!obj.TryGetPropertyValue("type", out var typeNode) ||
            !string.Equals(typeNode?.ToString(), "TEMPLATE_PART", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (obj.TryGetPropertyValue("content", out var contentNode) && contentNode is JsonObject contentObj &&
            contentObj.TryGetPropertyValue("templatePartId", out var nestedId) && Guid.TryParse(nestedId?.ToString(), out templatePartId))
            return true;

        if (obj.TryGetPropertyValue("templatePartId", out var directId) && Guid.TryParse(directId?.ToString(), out templatePartId))
            return true;

        return false;
    }
}
