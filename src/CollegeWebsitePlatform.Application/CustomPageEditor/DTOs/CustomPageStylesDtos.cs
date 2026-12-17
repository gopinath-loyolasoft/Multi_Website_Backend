using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;

public class CustomPageStylesDto
{
    public Guid Id { get; set; }
    public string ActivePresetName { get; set; } = "College Default";
    public JsonElement Palette { get; set; }
    public JsonElement Typography { get; set; }
    public JsonElement Layout { get; set; }
    public JsonElement BlocksDefaultStyles { get; set; }
    public JsonElement SiteIdentity { get; set; }
    public JsonElement HomepageSettings { get; set; }
    public string? CustomCss { get; set; }
    public List<CustomPageStyleRevisionDto> Revisions { get; set; } = [];
    public string UpdatedBy { get; set; } = "system";
    public DateTime UpdatedAt { get; set; }
}

public class CustomPageStyleRevisionDto
{
    public string Id { get; set; } = string.Empty;
    public int RevisionNumber { get; set; }
    public string ActivePresetName { get; set; } = "College Default";
    public JsonElement Palette { get; set; }
    public JsonElement Typography { get; set; }
    public JsonElement Layout { get; set; }
    public JsonElement BlocksDefaultStyles { get; set; }
    public JsonElement SiteIdentity { get; set; }
    public JsonElement HomepageSettings { get; set; }
    public string? CustomCss { get; set; }
    public string Note { get; set; } = string.Empty;
    public string UpdatedBy { get; set; } = "system";
    public DateTime UpdatedAt { get; set; }
}

public class CustomPageSiteExportDto
{
    public DateTime ExportedAt { get; set; }
    public string SchemaVersion { get; set; } = "1.0";
    public CustomPageStylesDto GlobalStyles { get; set; } = new();
    public List<CustomPageTemplateDto> Templates { get; set; } = [];
    public List<CustomPagePatternDto> Patterns { get; set; } = [];
    public List<CustomPageDetailDto> Pages { get; set; } = [];
}

public class UpdateCustomPageStylesRequest
{
    [Required]
    [MaxLength(100)]
    public string ActivePresetName { get; set; } = "College Default";

    public JsonElement? Palette { get; set; }

    public JsonElement? Typography { get; set; }

    public JsonElement? Layout { get; set; }

    public JsonElement? BlocksDefaultStyles { get; set; }

    public JsonElement? SiteIdentity { get; set; }

    public JsonElement? HomepageSettings { get; set; }

    public string? CustomCss { get; set; }
}
