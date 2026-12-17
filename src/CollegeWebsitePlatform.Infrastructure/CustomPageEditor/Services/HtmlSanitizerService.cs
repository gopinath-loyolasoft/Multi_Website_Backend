using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CollegeWebsitePlatform.Application.CustomPageEditor.Interfaces;
using CollegeWebsitePlatform.Domain.CustomPageEditor.Constants;

namespace CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Services;

/// <summary>
/// Server-side XSS, URI, CSS, and JSON AST depth/allowlist validator for CustomPageEditor payloads.
/// </summary>
public partial class HtmlSanitizerService : IHtmlSanitizerService
{
    private static readonly HashSet<string> UrlFieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "url", "href", "src", "imageUrl", "videoUrl", "audioUrl", "fileUrl",
        "thumbnailUrl", "backgroundImage", "linkUrl", "embedUrl", "posterUrl", "ctaUrl"
    };

    private static readonly HashSet<string> HtmlFieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "html", "customHtml", "richText", "contentHtml", "captionHtml"
    };

    private static readonly HashSet<string> CssFieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "customBlockCss"
    };

    [GeneratedRegex(@"<\s*(script|object|embed|applet|base|meta|link|style|form)\b[^>]*>[\s\S]*?<\s*/\s*\1\s*>|<\s*(script|object|embed|applet|base|meta|link|style|form)\b[^>]*\/?>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DangerousTagRegex();

    [GeneratedRegex(@"<\s*iframe\b([^>]*)>([\s\S]*?)<\s*/\s*iframe\s*>|<\s*iframe\b([^>]*)\/?>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex IframeTagRegex();

    [GeneratedRegex(@"\bsrc\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SrcAttributeRegex();

    [GeneratedRegex(@"\s+on[a-z]+\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex InlineEventHandlerRegex();

    [GeneratedRegex(@"\b(href|src|action|formaction)\s*=\s*(?:""\s*(javascript|vbscript|data:text/html):[^""]*""|'\s*(javascript|vbscript|data:text/html):[^']*'|((javascript|vbscript|data:text/html):[^\s>]+))", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex UnsafeProtocolAttrRegex();

    [GeneratedRegex(@"(expression\s*\(|javascript\s*:|vbscript\s*:|@import\b|-moz-binding\s*:|behavior\s*:)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DangerousCssRegex();

    public string SanitizeHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;

        var clean = DangerousTagRegex().Replace(html, string.Empty);
        clean = InlineEventHandlerRegex().Replace(clean, string.Empty);
        clean = UnsafeProtocolAttrRegex().Replace(clean, "$1=\"#\"");

        // Validate <iframe> src strictly against the allowed embed host allowlist
        clean = IframeTagRegex().Replace(clean, match =>
        {
            var attrs = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[3].Value;
            var srcMatch = SrcAttributeRegex().Match(attrs);
            if (!srcMatch.Success) return string.Empty;

            var srcValue = srcMatch.Groups[1].Success ? srcMatch.Groups[1].Value
                         : srcMatch.Groups[2].Success ? srcMatch.Groups[2].Value
                         : srcMatch.Groups[3].Value;

            return IsAllowedEmbedUrl(srcValue) ? match.Value : string.Empty;
        });

        return clean.Trim();
    }

    public string SanitizeCss(string? css)
    {
        if (string.IsNullOrWhiteSpace(css)) return string.Empty;

        if (Encoding.UTF8.GetByteCount(css) > CustomPageEditorConstants.MaxCustomCssBytes)
            throw new InvalidOperationException($"Custom CSS exceeds the maximum allowed size of {CustomPageEditorConstants.MaxCustomCssBytes / 1024} KB.");

        var sanitized = DangerousCssRegex().Replace(css, "/* blocked */");
        // Prevent style tag breakout
        sanitized = sanitized.Replace("</style", "&lt;/style", StringComparison.OrdinalIgnoreCase);
        return sanitized.Trim();
    }

    public string? SanitizeSafeUrl(string? url, bool allowRelative = true)
    {
        if (string.IsNullOrWhiteSpace(url)) return url;

        var trimmed = url.Trim();
        if (trimmed.StartsWith('#')) return trimmed;

        if (allowRelative && trimmed.StartsWith('/') && !trimmed.StartsWith("//"))
            return trimmed;

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return allowRelative ? "#" : null;

        if (uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
            uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ||
            uri.Scheme.Equals("mailto", StringComparison.OrdinalIgnoreCase) ||
            uri.Scheme.Equals("tel", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        return "#";
    }

    public string ValidateAndSanitizeBlocksJson(JsonElement blocksElement)
    {
        if (blocksElement.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("Blocks payload must be a JSON array.");

        var raw = blocksElement.GetRawText();
        if (Encoding.UTF8.GetByteCount(raw) > CustomPageEditorConstants.MaxBlocksJsonBytes)
            throw new InvalidOperationException($"Page blocks payload exceeds the maximum limit of {CustomPageEditorConstants.MaxBlocksJsonBytes / (1024 * 1024)} MB.");

        var rootArray = JsonNode.Parse(raw) as JsonArray
            ?? throw new InvalidOperationException("Invalid blocks JSON array.");

        SanitizeJsonArray(rootArray, depth: 1);
        return rootArray.ToJsonString();
    }

    public string NormalizeJsonObjectOrDefault(JsonElement? element, string fallbackJson = "{}")
    {
        if (!element.HasValue || element.Value.ValueKind == JsonValueKind.Undefined || element.Value.ValueKind == JsonValueKind.Null)
            return fallbackJson;

        if (element.Value.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Expected a JSON object for settings/metadata payload.");

        return element.Value.GetRawText();
    }

    public string ValidateAndSanitizeCustomFieldsJson(JsonElement? element, string fallbackJson = "[]")
    {
        if (!element.HasValue || element.Value.ValueKind == JsonValueKind.Undefined || element.Value.ValueKind == JsonValueKind.Null)
            return fallbackJson;

        if (element.Value.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("Custom fields payload must be a JSON array.");

        var sanitizedList = new List<object>();
        foreach (var item in element.Value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            if (sanitizedList.Count >= CustomPageEditorConstants.MaxCustomFieldsCount)
                throw new InvalidOperationException($"Maximum {CustomPageEditorConstants.MaxCustomFieldsCount} custom fields allowed per page.");

            var rawKey = item.TryGetProperty("key", out var kProp) && kProp.ValueKind == JsonValueKind.String
                ? kProp.GetString()?.Trim()
                : null;
            if (string.IsNullOrWhiteSpace(rawKey)) continue;

            // Reject HTML tags in field keys
            var cleanKey = Regex.Replace(rawKey, "<.*?>", string.Empty).Trim();
            if (cleanKey.Length > 120) cleanKey = cleanKey[..120];
            if (string.IsNullOrWhiteSpace(cleanKey)) continue;

            var rawId = item.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String
                ? idProp.GetString()?.Trim()
                : null;
            var id = string.IsNullOrWhiteSpace(rawId) ? Guid.NewGuid().ToString("N")[..12] : rawId;

            var rawValue = item.TryGetProperty("value", out var vProp) && vProp.ValueKind == JsonValueKind.String
                ? (vProp.GetString() ?? string.Empty)
                : (vProp.ValueKind == JsonValueKind.Number || vProp.ValueKind == JsonValueKind.True || vProp.ValueKind == JsonValueKind.False
                    ? vProp.GetRawText()
                    : string.Empty);

            sanitizedList.Add(new { id, key = cleanKey, value = rawValue.Trim() });
        }

        return JsonSerializer.Serialize(sanitizedList);
    }

    private void SanitizeJsonArray(JsonArray array, int depth)
    {
        if (depth > CustomPageEditorConstants.MaxBlockNestingDepth)
            throw new InvalidOperationException($"Block nesting depth cannot exceed {CustomPageEditorConstants.MaxBlockNestingDepth} levels.");

        foreach (var item in array)
        {
            if (item is JsonObject blockObj)
            {
                SanitizeBlockObject(blockObj, depth);
            }
        }
    }

    private void SanitizeBlockObject(JsonObject blockObj, int depth)
    {
        if (blockObj.TryGetPropertyValue("type", out var typeNode) && typeNode != null)
        {
            var blockType = typeNode.ToString().Trim();
            if (!CustomPageEditorConstants.AllowedBlockTypes.Contains(blockType))
                throw new InvalidOperationException($"Unsupported block type '{blockType}'.");
        }

        SanitizeObjectProperties(blockObj, depth);

        if (blockObj.TryGetPropertyValue("children", out var childrenNode) && childrenNode is JsonArray childrenArr)
        {
            SanitizeJsonArray(childrenArr, depth + 1);
        }

        if (blockObj.TryGetPropertyValue("columns", out var columnsNode) && columnsNode is JsonArray columnsArr)
        {
            SanitizeJsonArray(columnsArr, depth + 1);
        }

        if (blockObj.TryGetPropertyValue("blocks", out var innerBlocksNode) && innerBlocksNode is JsonArray innerArr)
        {
            SanitizeJsonArray(innerArr, depth + 1);
        }
    }

    private void SanitizeObjectProperties(JsonObject obj, int depth)
    {
        var keys = obj.Select(kvp => kvp.Key).ToList();
        foreach (var key in keys)
        {
            if (key is "children" or "columns" or "blocks") continue;

            var valueNode = obj[key];
            if (valueNode is JsonObject nestedObj)
            {
                SanitizeObjectProperties(nestedObj, depth);
            }
            else if (valueNode is JsonArray nestedArr)
            {
                foreach (var entry in nestedArr)
                {
                    if (entry is JsonObject arrObj)
                    {
                        if (arrObj.ContainsKey("type"))
                            SanitizeBlockObject(arrObj, depth + 1);
                        else
                            SanitizeObjectProperties(arrObj, depth);
                    }
                }
            }
            else if (valueNode is JsonValue jsonVal && jsonVal.TryGetValue<string>(out var strVal))
            {
                if (HtmlFieldNames.Contains(key))
                {
                    obj[key] = SanitizeHtml(strVal);
                }
                else if (CssFieldNames.Contains(key))
                {
                    obj[key] = SanitizeCss(strVal);
                }
                else if (UrlFieldNames.Contains(key))
                {
                    obj[key] = SanitizeSafeUrl(strVal);
                }
            }
        }
    }

    private static bool IsAllowedEmbedUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return false;
        if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)) return false;

        return CustomPageEditorConstants.AllowedEmbedHosts.Contains(uri.Host);
    }
}
