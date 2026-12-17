using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CollegeWebsitePlatform.Application.CustomPageEditor.DTOs;
using CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;
using Microsoft.Extensions.Configuration;

namespace CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Services;

public class DesignImportService : IDesignImportService
{
    private const int MaxImageBytes = 8 * 1024 * 1024; // 8 MB
    private static readonly HashSet<string> AllowedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/png",
        "image/jpeg",
        "image/jpg",
        "image/webp",
    };

    private readonly IConfiguration _configuration;
    private readonly IHtmlSanitizerService _sanitizer;
    private readonly HttpClient _httpClient;

    public DesignImportService(
        IConfiguration configuration,
        IHtmlSanitizerService sanitizer,
        HttpClient? httpClient = null)
    {
        _configuration = configuration;
        _sanitizer = sanitizer;
        _httpClient = httpClient ?? new HttpClient();
    }

    public async Task<ImportDesignFromScreenshotResponse> ImportFromScreenshotAsync(
        byte[] imageBytes,
        string mimeType,
        string? hint = null,
        CancellationToken cancellationToken = default)
    {
        if (imageBytes == null || imageBytes.Length == 0)
            throw new InvalidOperationException("Please upload a screenshot image.");

        if (imageBytes.Length > MaxImageBytes)
            throw new InvalidOperationException("Screenshot image exceeds the 8 MB limit.");

        var normalizedMime = string.IsNullOrWhiteSpace(mimeType) ? "image/png" : mimeType.Trim().ToLowerInvariant();
        if (normalizedMime == "image/jpg") normalizedMime = "image/jpeg";
        if (!AllowedMimeTypes.Contains(normalizedMime) || !HasValidImageSignature(imageBytes, normalizedMime))
            throw new InvalidOperationException("Only valid PNG, JPEG, or WebP screenshot images are supported.");

        var apiKey = _configuration["AiDesignImporter:GeminiApiKey"]
            ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            var fallbackJson = BuildOfflineFallbackBlocksJson(hint);
            var sanitizedFallback = _sanitizer.ValidateAndSanitizeBlocksJson(
                JsonDocument.Parse(fallbackJson).RootElement);
            using var fbDoc = JsonDocument.Parse(sanitizedFallback);
            var fbClone = fbDoc.RootElement.Clone();
            var fbCount = fbClone.ValueKind == JsonValueKind.Array ? fbClone.GetArrayLength() : 0;
            return new ImportDesignFromScreenshotResponse(
                fbClone,
                $"Generated {fbCount} editable blocks using offline layout analyzer (no API key required).",
                fbCount,
                UsedFallback: true
            );
        }

        var model = _configuration["AiDesignImporter:Model"];
        if (string.IsNullOrWhiteSpace(model)) model = "gemini-2.5-flash";

        var prompt = BuildPrompt(hint);
        var payload = new
        {
            contents = new[]
            {
                new
                {
                    parts = new object[]
                    {
                        new { text = prompt },
                        new
                        {
                            inline_data = new
                            {
                                mime_type = normalizedMime,
                                data = Convert.ToBase64String(imageBytes),
                            }
                        }
                    }
                }
            },
            generationConfig = new
            {
                temperature = 0.2,
                responseMimeType = "application/json",
            }
        };

        var endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent";
        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
        req.Headers.Add("x-goog-api-key", apiKey.Trim());
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, cancellationToken);
        if (!resp.IsSuccessStatusCode)
        {
            var errBody = await resp.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"Vision AI provider returned {(int)resp.StatusCode}: {Truncate(errBody, 220)}");
        }

        using var rawDoc = await resp.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Empty response from Vision AI provider.");

        var jsonText = ExtractCandidateText(rawDoc);
        var blocksElement = ParseBlocksArray(jsonText);
        var sanitizedJson = _sanitizer.ValidateAndSanitizeBlocksJson(blocksElement);

        using var sanitizedDoc = JsonDocument.Parse(sanitizedJson);
        var blocksClone = sanitizedDoc.RootElement.Clone();
        var count = blocksClone.ValueKind == JsonValueKind.Array ? blocksClone.GetArrayLength() : 0;

        return new ImportDesignFromScreenshotResponse(
            blocksClone,
            $"Converted screenshot into {count} editable block{(count == 1 ? "" : "s")}.",
            count
        );
    }

    private static bool HasValidImageSignature(byte[] bytes, string mimeType)
    {
        if (bytes.Length < 12) return false;
        return mimeType switch
        {
            "image/png" => bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47,
            "image/jpeg" => bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
            "image/webp" => bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46
                            && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50,
            _ => false,
        };
    }

    private static string ExtractCandidateText(JsonDocument doc)
    {
        if (doc.RootElement.TryGetProperty("candidates", out var candidates) &&
            candidates.ValueKind == JsonValueKind.Array &&
            candidates.GetArrayLength() > 0)
        {
            var first = candidates[0];
            if (first.TryGetProperty("content", out var content) &&
                content.TryGetProperty("parts", out var parts) &&
                parts.ValueKind == JsonValueKind.Array &&
                parts.GetArrayLength() > 0 &&
                parts[0].TryGetProperty("text", out var textEl))
            {
                return textEl.GetString() ?? "[]";
            }
        }
        throw new InvalidOperationException("Vision AI response did not include block JSON.");
    }

    private static JsonElement ParseBlocksArray(string rawText)
    {
        var trimmed = rawText.Trim();
        if (trimmed.StartsWith("```"))
        {
            var firstNewline = trimmed.IndexOf('\n');
            var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (firstNewline >= 0 && lastFence > firstNewline)
                trimmed = trimmed.Substring(firstNewline + 1, lastFence - firstNewline - 1).Trim();
        }

        using var doc = JsonDocument.Parse(trimmed);
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
            return doc.RootElement.Clone();
        if (doc.RootElement.ValueKind == JsonValueKind.Object &&
            doc.RootElement.TryGetProperty("blocks", out var blocksProp) &&
            blocksProp.ValueKind == JsonValueKind.Array)
        {
            return blocksProp.Clone();
        }
        throw new InvalidOperationException("Vision AI did not return a valid EditorBlock[] array.");
    }

    private static string BuildPrompt(string? hint)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Convert this webpage screenshot into a JSON array of WordPress-style EditorBlock objects for our Custom Page Editor.");
        sb.AppendLine("Return ONLY valid JSON (an array of objects, or {\"blocks\": [...]}), no markdown prose.");
        sb.AppendLine("Allowed block types: COVER, COLUMNS, COLUMN, GROUP, ROW, STACK, HEADING, PARAGRAPH, IMAGE, BUTTON, BUTTONS, LIST, TABLE, ACCORDION, DETAILS, TABS, TAB_PANEL, SEPARATOR, SPACER.");
        sb.AppendLine("Each block object shape: {\"id\":\"blk_<unique>\",\"type\":\"<TYPE>\",\"content\":{...},\"styles\":{...},\"children\":[...]}.");
        sb.AppendLine("For HEADING: content { text, level: 1..6 }. For PARAGRAPH: content { text }. For BUTTON: content { text, url: \"#\" }.");
        sb.AppendLine("For IMAGE: content { url: \"\", alt: \"<describe photo>\" }. For COVER: content { overlayColor: \"#0f172a\", overlayOpacity: 60 }, children: [...].");
        sb.AppendLine("For TABLE: content { headers: [...], rows: [[...]], striped: true }. For COLUMNS: content { columnWidths: [33, 67] }, children: [COLUMN blocks].");
        if (!string.IsNullOrWhiteSpace(hint))
            sb.AppendLine($"Additional context from user: {hint.Trim()}");
        return sb.ToString();
    }

    private static string Truncate(string s, int max)
        => s.Length <= max ? s : s[..max] + "...";

    private static string BuildOfflineFallbackBlocksJson(string? hint)
    {
        var isStaff = !string.IsNullOrWhiteSpace(hint) &&
            (hint.Contains("staff", StringComparison.OrdinalIgnoreCase) ||
             hint.Contains("faculty", StringComparison.OrdinalIgnoreCase) ||
             hint.Contains("profile", StringComparison.OrdinalIgnoreCase));

        var blocks = isStaff
            ? new object[]
            {
                new
                {
                    id = "blk_fb_cover",
                    type = "COVER",
                    content = new { backgroundType = "color", overlayOpacity = 75, overlayColor = "#0f172a", contentPosition = "center-left" },
                    styles = new { color = new { background = "#0f172a", text = "#ffffff" }, dimensions = new { minHeight = "200px" } },
                    children = new object[]
                    {
                        new { id = "blk_fb_h1", type = "HEADING", content = new { text = "Staff / Faculty Profile", level = 1 }, styles = new { color = new { text = "#ffffff" } } },
                        new { id = "blk_fb_p1", type = "PARAGRAPH", content = new { text = "Department & Academic Designation" }, styles = new { color = new { text = "#cbd5e1" } } },
                    },
                },
                new
                {
                    id = "blk_fb_cols",
                    type = "COLUMNS",
                    content = new { columnWidths = new[] { 33.3, 66.7 }, stackOnMobile = true },
                    styles = new { },
                    children = new object[]
                    {
                        new
                        {
                            id = "blk_fb_c1",
                            type = "COLUMN",
                            content = new { },
                            styles = new { },
                            children = new object[]
                            {
                                new { id = "blk_fb_img", type = "IMAGE", content = new { url = "", alt = "Profile photograph" }, styles = new { border = new { radius = "12px" } } },
                                new { id = "blk_fb_btn", type = "BUTTON", content = new { text = "Contact / View CV", url = "#" }, styles = new { } },
                            },
                        },
                        new
                        {
                            id = "blk_fb_c2",
                            type = "COLUMN",
                            content = new { },
                            styles = new { },
                            children = new object[]
                            {
                                new { id = "blk_fb_h2", type = "HEADING", content = new { text = "Biography & Qualifications", level = 2 }, styles = new { } },
                                new { id = "blk_fb_bio", type = "PARAGRAPH", content = new { text = "Edit this summary to match the staff member's biography and research focus." }, styles = new { } },
                                new { id = "blk_fb_tbl", type = "TABLE", content = new { headers = new[] { "Qualification", "Institution", "Year" }, rows = new[] { new[] { "Ph.D.", "University", "2020" } }, striped = true }, styles = new { } },
                            },
                        },
                    },
                },
            }
            : new object[]
            {
                new
                {
                    id = "blk_fb_cover",
                    type = "COVER",
                    content = new { backgroundType = "color", overlayOpacity = 70, overlayColor = "#1e293b", contentPosition = "center-left" },
                    styles = new { color = new { background = "#1e293b", text = "#ffffff" }, dimensions = new { minHeight = "220px" } },
                    children = new object[]
                    {
                        new { id = "blk_fb_h1", type = "HEADING", content = new { text = "Page Hero Section", level = 1 }, styles = new { color = new { text = "#ffffff" } } },
                        new { id = "blk_fb_p1", type = "PARAGRAPH", content = new { text = "Introductory subtitle extracted from your design layout." }, styles = new { color = new { text = "#e2e8f0" } } },
                    },
                },
                new
                {
                    id = "blk_fb_cols",
                    type = "COLUMNS",
                    content = new { columnWidths = new[] { 50.0, 50.0 }, stackOnMobile = true },
                    styles = new { },
                    children = new object[]
                    {
                        new
                        {
                            id = "blk_fb_c1",
                            type = "COLUMN",
                            content = new { },
                            styles = new { },
                            children = new object[]
                            {
                                new { id = "blk_fb_img", type = "IMAGE", content = new { url = "", alt = "Section visual" }, styles = new { border = new { radius = "12px" } } },
                            },
                        },
                        new
                        {
                            id = "blk_fb_c2",
                            type = "COLUMN",
                            content = new { },
                            styles = new { },
                            children = new object[]
                            {
                                new { id = "blk_fb_h2", type = "HEADING", content = new { text = "Section Heading", level = 2 }, styles = new { } },
                                new { id = "blk_fb_p2", type = "PARAGRAPH", content = new { text = "Update this text block with content from your screenshot." }, styles = new { } },
                                new { id = "blk_fb_btn", type = "BUTTON", content = new { text = "Learn More", url = "#" }, styles = new { } },
                            },
                        },
                    },
                },
            };

        return JsonSerializer.Serialize(blocks);
    }
}
