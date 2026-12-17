using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;

public class CustomPageTemplateDto
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string TemplateType { get; set; } = "PAGE";
    public JsonElement Blocks { get; set; }
    public JsonElement Settings { get; set; }
    public bool IsDefault { get; set; }
    public bool IsSystem { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class CreateCustomPageTemplateRequest
{
    [Required(ErrorMessage = "Template name is required.")]
    [MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(150)]
    public string? Slug { get; set; }

    [MaxLength(1000)]
    public string? Description { get; set; }

    [Required]
    [MaxLength(30)]
    public string TemplateType { get; set; } = "PAGE";

    [Required]
    public JsonElement Blocks { get; set; }

    public JsonElement? Settings { get; set; }

    public bool IsDefault { get; set; } = false;
}

public class UpdateCustomPageTemplateRequest
{
    [Required(ErrorMessage = "Template name is required.")]
    [MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(150)]
    public string? Slug { get; set; }

    [MaxLength(1000)]
    public string? Description { get; set; }

    [Required]
    [MaxLength(30)]
    public string TemplateType { get; set; } = "PAGE";

    [Required]
    public JsonElement Blocks { get; set; }

    public JsonElement? Settings { get; set; }

    public bool IsDefault { get; set; } = false;
}
