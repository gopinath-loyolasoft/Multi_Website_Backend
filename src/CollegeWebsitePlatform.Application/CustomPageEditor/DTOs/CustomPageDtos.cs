using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using CollegeWebsitePlatform.Application.DTOs;

namespace CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;

public class CustomPageFilterRequest : PaginationFilter
{
    [MaxLength(20)]
    public string? Status { get; set; }
}

public class CustomPageSummaryDto
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Excerpt { get; set; }
    public string? FeaturedImageUrl { get; set; }
    public string Status { get; set; } = "DRAFT";
    public Guid? TemplateId { get; set; }
    public bool ShowHeaderFooter { get; set; } = true;
    public bool OverrideLegacyPage { get; set; }
    public int CurrentRevision { get; set; }
    public int RevisionCount { get; set; }
    public bool HasUnpublishedChanges { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime? ScheduledAt { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public string UpdatedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class CustomPageDetailDto : CustomPageSummaryDto
{
    public JsonElement Blocks { get; set; }
    public JsonElement? DraftBlocks { get; set; }
    public JsonElement PageSettings { get; set; }
    public JsonElement SeoMeta { get; set; }
    public JsonElement CustomFields { get; set; }
    public string? CustomCss { get; set; }
}

public class CreateCustomPageRequest
{
    [Required(ErrorMessage = "Page title is required.")]
    [MaxLength(255)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(150)]
    public string? Slug { get; set; }

    [MaxLength(1000)]
    public string? Excerpt { get; set; }

    [MaxLength(500)]
    public string? FeaturedImageUrl { get; set; }

    public Guid? TemplateId { get; set; }

    public bool ShowHeaderFooter { get; set; } = true;

    public bool OverrideLegacyPage { get; set; } = false;

    public bool AutoDeduplicateSlug { get; set; } = false;

    public JsonElement? StarterBlocks { get; set; }

    public JsonElement? PageSettings { get; set; }

    public JsonElement? SeoMeta { get; set; }

    public JsonElement? CustomFields { get; set; }
}

public class SaveCustomPageDraftRequest
{
    [Required(ErrorMessage = "Page title is required.")]
    [MaxLength(255)]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Slug is required.")]
    [MaxLength(150)]
    public string Slug { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string? Excerpt { get; set; }

    [MaxLength(500)]
    public string? FeaturedImageUrl { get; set; }

    public Guid? TemplateId { get; set; }

    public bool ShowHeaderFooter { get; set; } = true;

    public bool OverrideLegacyPage { get; set; } = false;

    [Required(ErrorMessage = "Blocks payload is required.")]
    public JsonElement Blocks { get; set; }

    public JsonElement? PageSettings { get; set; }

    public JsonElement? SeoMeta { get; set; }

    public JsonElement? CustomFields { get; set; }

    public string? CustomCss { get; set; }

    public bool CreateRevisionSnapshot { get; set; } = false;

    [MaxLength(255)]
    public string? RevisionNote { get; set; }
}

public class PublishCustomPageRequest
{
    public DateTime? ScheduledAt { get; set; }

    [MaxLength(255)]
    public string? RevisionNote { get; set; }
}

public class CustomPageRevisionDto
{
    public Guid Id { get; set; }
    public Guid PageId { get; set; }
    public int RevisionNumber { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public JsonElement Blocks { get; set; }
    public JsonElement PageSettings { get; set; }
    public JsonElement SeoMeta { get; set; }
    public JsonElement CustomFields { get; set; }
    public string? CustomCss { get; set; }
    public string? Note { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class CustomPagePreviewTokenDto
{
    public string Token { get; set; } = string.Empty;
    public string PreviewPath { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
}

public class CustomPageNavItemDto
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Excerpt { get; set; }
    public DateTime? PublishedAt { get; set; }
}

public class PublicCustomPageDto
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Excerpt { get; set; }
    public string? FeaturedImageUrl { get; set; }
    public bool ShowHeaderFooter { get; set; }
    public bool OverrideLegacyPage { get; set; }
    public bool IsPreview { get; set; }
    public bool IsPasswordProtected { get; set; }
    public bool IsPasswordLocked { get; set; }
    public JsonElement Blocks { get; set; }
    public JsonElement PageSettings { get; set; }
    public JsonElement SeoMeta { get; set; }
    public JsonElement CustomFields { get; set; }
    public string? CustomCss { get; set; }
    public CustomPageTemplateDto? Template { get; set; }
    public CustomPageStylesDto GlobalStyles { get; set; } = new();
    public DateTime? PublishedAt { get; set; }
}

public class UnlockCustomPageRequest
{
    [Required]
    [MaxLength(200)]
    public string Password { get; set; } = string.Empty;
}
