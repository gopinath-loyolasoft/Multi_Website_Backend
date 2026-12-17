using CollegeWebsitePlatform.Domain.Entities;

namespace CollegeWebsitePlatform.Domain.CustomPageEditor.Entities;

public class CustomPage : ISoftDeletable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Excerpt { get; set; }
    public string? FeaturedImageUrl { get; set; }
    public string Status { get; set; } = "DRAFT";
    public Guid? TemplateId { get; set; }
    public bool ShowHeaderFooter { get; set; } = true;
    public bool OverrideLegacyPage { get; set; } = false;
    public string BlocksJson { get; set; } = "[]";
    public string? DraftBlocksJson { get; set; }
    public string PageSettingsJson { get; set; } = "{}";
    public string SeoMetaJson { get; set; } = "{}";
    public string CustomFieldsJson { get; set; } = "[]";
    public string? CustomCss { get; set; }
    public int CurrentRevision { get; set; } = 1;
    public DateTime? PublishedAt { get; set; }
    public DateTime? ScheduledAt { get; set; }
    public bool IsDeleted { get; set; } = false;
    public DateTime? DeletedAt { get; set; }
    public string CreatedBy { get; set; } = "admin";
    public string UpdatedBy { get; set; } = "admin";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Computed projection populated on list queries
    public int RevisionCount { get; set; }
}

public class CustomPageRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PageId { get; set; }
    public int RevisionNumber { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string BlocksJson { get; set; } = "[]";
    public string PageSettingsJson { get; set; } = "{}";
    public string SeoMetaJson { get; set; } = "{}";
    public string CustomFieldsJson { get; set; } = "[]";
    public string? CustomCss { get; set; }
    public string? Note { get; set; }
    public string CreatedBy { get; set; } = "admin";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class CustomPageTemplate : ISoftDeletable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Slug { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string TemplateType { get; set; } = "PAGE";
    public string BlocksJson { get; set; } = "[]";
    public string SettingsJson { get; set; } = "{}";
    public bool IsDefault { get; set; } = false;
    public bool IsSystem { get; set; } = false;
    public bool IsDeleted { get; set; } = false;
    public DateTime? DeletedAt { get; set; }
    public string CreatedBy { get; set; } = "system";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class CustomPagePattern : ISoftDeletable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = "General";
    public string? Description { get; set; }
    public bool IsSynced { get; set; } = false;
    public string BlocksJson { get; set; } = "[]";
    public string? ThumbnailUrl { get; set; }
    public bool IsDeleted { get; set; } = false;
    public DateTime? DeletedAt { get; set; }
    public string CreatedBy { get; set; } = "admin";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class CustomPageStyles
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ActivePresetName { get; set; } = "College Default";
    public string PaletteJson { get; set; } = "{}";
    public string TypographyJson { get; set; } = "{}";
    public string LayoutJson { get; set; } = "{}";
    public string BlocksDefaultStylesJson { get; set; } = "{}";
    public string SiteIdentityJson { get; set; } = "{}";
    public string HomepageSettingsJson { get; set; } = "{}";
    public string RevisionsJson { get; set; } = "[]";
    public string? CustomCss { get; set; }
    public string UpdatedBy { get; set; } = "system";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class CustomPagePreview
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PageId { get; set; }
    public string Token { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public string CreatedBy { get; set; } = "admin";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
