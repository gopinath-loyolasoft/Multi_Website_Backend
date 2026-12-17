using System.Text.Json;

namespace CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;

public record ImportDesignFromScreenshotResponse(
    JsonElement Blocks,
    string Summary,
    int BlockCount,
    bool UsedFallback = false
);
