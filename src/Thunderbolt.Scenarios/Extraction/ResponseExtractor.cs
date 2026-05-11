using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Thunderbolt.Core.Protocols;
using Thunderbolt.Scenarios.Parsing;

namespace Thunderbolt.Scenarios.Extraction;

/// <summary>
/// Applies step extractors against a response to produce variable key-value pairs.
/// Supports regex (body), json_path (body), header, and cookie extraction types.
/// </summary>
public static class ResponseExtractor
{
    /// <summary>
    /// Applies all extractors defined on a step and returns the extracted variables.
    /// If an extractor fails or finds no match, it uses the default value (if set).
    /// </summary>
    public static Dictionary<string, string> Extract(
        IReadOnlyList<ExtractorDefinition> extractors,
        ResponseResult result)
    {
        var variables = new Dictionary<string, string>();

        foreach (var extractor in extractors)
        {
            var extracted = ApplySingle(extractor, result);

            if (extracted != null)
            {
                variables[extractor.Name] = extracted;
            }
            else if (extractor.DefaultValue != null)
            {
                variables[extractor.Name] = extractor.DefaultValue;
            }
            // else: leave variable unset — caller decides what to do
        }

        return variables;
    }

    /// <summary>
    /// Applies a single extractor against a response result.
    /// Returns the extracted value or null if no match was found.
    /// </summary>
    public static string? ApplySingle(ExtractorDefinition extractor, ResponseResult result)
    {
        return extractor.Type.ToLowerInvariant() switch
        {
            "regex" => ExtractByRegex(extractor, result),
            "json_path" or "jsonpath" => ExtractByJsonPath(extractor, result),
            "header" => ExtractByHeader(extractor, result),
            "cookie" => ExtractByCookie(extractor, result),
            _ => null
        };
    }

    private static string? ExtractByRegex(ExtractorDefinition extractor, ResponseResult result)
    {
        string? source = extractor.Source.ToLowerInvariant() switch
        {
            "header" => result.ResponseHeaders.TryGetValue(extractor.Pattern, out var hv) ? hv : null,
            _ => result.ResponseBody != null ? Encoding.UTF8.GetString(result.ResponseBody) : null
        };

        if (source == null) return null;

        var match = Regex.Match(source, extractor.Pattern);
        return match.Success
            ? match.Groups.Count > 1 ? match.Groups[1].Value : match.Value
            : null;
    }

    private static string? ExtractByJsonPath(ExtractorDefinition extractor, ResponseResult result)
    {
        if (result.ResponseBody == null || result.ResponseBody.Length == 0)
            return null;

        var json = Encoding.UTF8.GetString(result.ResponseBody);
        using var doc = JsonDocument.Parse(json);
        var element = doc.RootElement;

        // Navigate dot-notation path, e.g. "data.cart.id" or "items[0].name"
        foreach (var segment in extractor.Pattern.Split('.'))
        {
            // Handle array indexer: "items[0]"
            var bracketIdx = segment.IndexOf('[');
            if (bracketIdx >= 0)
            {
                var propName = segment[..bracketIdx];
                var indexStr = segment[(bracketIdx + 1)..segment.IndexOf(']')];

                if (propName.Length > 0)
                {
                    if (!element.TryGetProperty(propName, out element))
                        return null;
                }

                if (int.TryParse(indexStr, out var arrIdx) &&
                    element.ValueKind == JsonValueKind.Array &&
                    arrIdx < element.GetArrayLength())
                {
                    element = element[arrIdx];
                }
                else
                {
                    return null;
                }
            }
            else
            {
                if (!element.TryGetProperty(segment, out element))
                    return null;
            }
        }

        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null => null,
            _ => element.GetRawText()
        };
    }

    private static string? ExtractByHeader(ExtractorDefinition extractor, ResponseResult result)
    {
        return result.ResponseHeaders.TryGetValue(extractor.Pattern, out var value)
            ? value
            : null;
    }

    private static string? ExtractByCookie(ExtractorDefinition extractor, ResponseResult result)
    {
        // Look for the cookie name in Set-Cookie headers
        if (!result.ResponseHeaders.TryGetValue("Set-Cookie", out var setCookieHeader))
            return null;

        // Set-Cookie may contain multiple cookies separated by commas (when combined)
        // or the header value may be a single cookie: "name=value; Path=/; ..."
        foreach (var cookie in setCookieHeader.Split(','))
        {
            var trimmed = cookie.Trim();
            var eqIdx = trimmed.IndexOf('=');
            if (eqIdx <= 0) continue;

            var cookieName = trimmed[..eqIdx].Trim();
            if (!string.Equals(cookieName, extractor.Pattern, StringComparison.OrdinalIgnoreCase))
                continue;

            // Extract value up to first semicolon
            var valueStart = eqIdx + 1;
            var semiIdx = trimmed.IndexOf(';', valueStart);
            return semiIdx >= 0
                ? trimmed[valueStart..semiIdx].Trim()
                : trimmed[valueStart..].Trim();
        }

        return null;
    }
}

