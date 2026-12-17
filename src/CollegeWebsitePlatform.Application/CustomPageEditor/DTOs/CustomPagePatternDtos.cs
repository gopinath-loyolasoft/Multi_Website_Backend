using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;

public class CustomPagePatternDto
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = "General";
    public string? Description { get; set; }
    public bool IsSynced { get; set; }
    public JsonElement Blocks { get; set; }
    public string? ThumbnailUrl { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class CreateCustomPagePatternRequest
{
    [Required(ErrorMessage = "Pattern title is required.")]
    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(150)]
    public string? Slug { get; set; }

    [MaxLength(80)]
    public string Category { get; set; } = "General";

    [MaxLength(1000)]
    public string? Description { get; set; }

    public bool IsSynced { get; set; } = false;

    [Required]
    public JsonElement Blocks { get; set; }

    [MaxLength(500)]
    public string? ThumbnailUrl { get; set; }
}

public class UpdateCustomPagePatternRequest
{
    [Required(ErrorMessage = "Pattern title is required.")]
    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(150)]
    public string? Slug { get; set; }

    [MaxLength(80)]
    public string Category { get; set; } = "General";

    [MaxLength(1000)]
    public string? Description { get; set; }

    public bool IsSynced { get; set; } = false;

    [Required]
    public JsonElement Blocks { get; set; }

    [MaxLength(500)]
    public string? ThumbnailUrl { get; set; }
}
