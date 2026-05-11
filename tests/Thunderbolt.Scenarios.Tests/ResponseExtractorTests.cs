using System.Text;
using FluentAssertions;
using Thunderbolt.Core.Protocols;
using Thunderbolt.Scenarios.Extraction;
using Thunderbolt.Scenarios.Parsing;

namespace Thunderbolt.Scenarios.Tests;

/// <summary>
/// Tests for ResponseExtractor — validates regex, json_path, header, and cookie extraction types.
/// </summary>
public sealed class ResponseExtractorTests
{
    // ─── Regex extraction ──────────────────────────────────────────

    [Fact]
    public void RegexCaptureGroupExtractsFirstGroup()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "regex",
            Name = "csrfToken",
            Pattern = @"<meta name=""csrf-token"" content=""([^""]+)"""
        };

        var result = MakeResponse(
            body: @"<html><meta name=""csrf-token"" content=""abc123def""></html>");

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().Be("abc123def");
    }

    [Fact]
    public void RegexNoCaptureGroupReturnsFullMatch()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "regex",
            Name = "match",
            Pattern = @"\d{4}-\d{2}-\d{2}"
        };

        var result = MakeResponse(body: "Date: 2026-04-07 is today");

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().Be("2026-04-07");
    }

    [Fact]
    public void RegexNoMatchReturnsNull()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "regex",
            Name = "missing",
            Pattern = @"not-found-(\d+)"
        };

        var result = MakeResponse(body: "hello world");

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().BeNull();
    }

    [Fact]
    public void RegexNullBodyReturnsNull()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "regex",
            Name = "token",
            Pattern = @"token=(\w+)"
        };

        var result = MakeResponse(body: null);

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().BeNull();
    }

    // ─── JSON path extraction ──────────────────────────────────────

    [Fact]
    public void JsonPathSimplePropertyExtractsString()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "json_path",
            Name = "cartId",
            Pattern = "cartId"
        };

        var result = MakeResponse(body: """{"cartId":"CART-999","total":42.5}""");

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().Be("CART-999");
    }

    [Fact]
    public void JsonPathNestedPropertyExtractsValue()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "json_path",
            Name = "userId",
            Pattern = "data.user.id"
        };

        var result = MakeResponse(body: """{"data":{"user":{"id":"U-123","name":"Ali"}}}""");

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().Be("U-123");
    }

    [Fact]
    public void JsonPathNumberValueExtractsAsString()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "json_path",
            Name = "itemCount",
            Pattern = "itemCount"
        };

        var result = MakeResponse(body: """{"itemCount":3}""");

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().Be("3");
    }

    [Fact]
    public void JsonPathBooleanValueExtractsAsString()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "json_path",
            Name = "success",
            Pattern = "success"
        };

        var result = MakeResponse(body: """{"success":true}""");

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().Be("true");
    }

    [Fact]
    public void JsonPathArrayIndexerExtractsElement()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "json_path",
            Name = "firstItem",
            Pattern = "items[0].name"
        };

        var result = MakeResponse(
            body: """{"items":[{"name":"Shoes"},{"name":"Bag"}]}""");

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().Be("Shoes");
    }

    [Fact]
    public void JsonPathMissingPropertyReturnsNull()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "json_path",
            Name = "missing",
            Pattern = "data.nonexistent"
        };

        var result = MakeResponse(body: """{"data":{"id":1}}""");

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().BeNull();
    }

    [Fact]
    public void JsonPathNullBodyReturnsNull()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "json_path",
            Name = "id",
            Pattern = "id"
        };

        var result = MakeResponse(body: null);

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().BeNull();
    }

    [Fact]
    public void JsonPathArrayOutOfBoundsReturnsNull()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "json_path",
            Name = "item",
            Pattern = "items[99]"
        };

        var result = MakeResponse(body: """{"items":["a","b"]}""");

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().BeNull();
    }

    // ─── Header extraction ─────────────────────────────────────────

    [Fact]
    public void HeaderExistingHeaderExtractsValue()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "header",
            Name = "location",
            Pattern = "Location"
        };

        var result = MakeResponse(
            headers: new() { ["Location"] = "https://example.com/redirected" });

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().Be("https://example.com/redirected");
    }

    [Fact]
    public void HeaderMissingHeaderReturnsNull()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "header",
            Name = "missing",
            Pattern = "X-Not-Present"
        };

        var result = MakeResponse(
            headers: new() { ["Content-Type"] = "text/html" });

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().BeNull();
    }

    // ─── Cookie extraction ─────────────────────────────────────────

    [Fact]
    public void CookieSingleSetCookieExtractsValue()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "cookie",
            Name = "sessionId",
            Pattern = "JSESSIONID"
        };

        var result = MakeResponse(
            headers: new() { ["Set-Cookie"] = "JSESSIONID=abc123; Path=/; HttpOnly" });

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().Be("abc123");
    }

    [Fact]
    public void CookieMultipleCookiesCommaSeparatedExtractsCorrectOne()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "cookie",
            Name = "tracking",
            Pattern = "_track"
        };

        var result = MakeResponse(
            headers: new()
            {
                ["Set-Cookie"] = "JSESSIONID=abc123; Path=/, _track=xyz789; Path=/; Secure"
            });

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().Be("xyz789");
    }

    [Fact]
    public void CookieCaseInsensitiveMatch()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "cookie",
            Name = "sid",
            Pattern = "jsessionid"  // lowercase
        };

        var result = MakeResponse(
            headers: new() { ["Set-Cookie"] = "JSESSIONID=session999; Path=/" });

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().Be("session999");
    }

    [Fact]
    public void CookieNoSetCookieHeaderReturnsNull()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "cookie",
            Name = "session",
            Pattern = "JSESSIONID"
        };

        var result = MakeResponse(headers: new());

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().BeNull();
    }

    [Fact]
    public void CookieNotFoundReturnsNull()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "cookie",
            Name = "missing",
            Pattern = "NOT_PRESENT"
        };

        var result = MakeResponse(
            headers: new() { ["Set-Cookie"] = "JSESSIONID=abc; Path=/" });

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().BeNull();
    }

    // ─── Extract (multi-extractor) ─────────────────────────────────

    [Fact]
    public void ExtractMultipleExtractorsReturnsAllMatchedVariables()
    {
        var extractors = new List<ExtractorDefinition>
        {
            new()
            {
                Type = "regex",
                Name = "csrf",
                Pattern = @"csrf=(\w+)"
            },
            new()
            {
                Type = "header",
                Name = "server",
                Pattern = "Server"
            },
            new()
            {
                Type = "cookie",
                Name = "sid",
                Pattern = "SID"
            }
        };

        var result = MakeResponse(
            body: "csrf=token42&other=data",
            headers: new()
            {
                ["Server"] = "nginx",
                ["Set-Cookie"] = "SID=s1234; Path=/"
            });

        var vars = ResponseExtractor.Extract(extractors, result);

        vars.Should().HaveCount(3);
        vars["csrf"].Should().Be("token42");
        vars["server"].Should().Be("nginx");
        vars["sid"].Should().Be("s1234");
    }

    [Fact]
    public void ExtractNoMatchUsesDefaultValue()
    {
        var extractors = new List<ExtractorDefinition>
        {
            new()
            {
                Type = "regex",
                Name = "token",
                Pattern = @"notfound=(\w+)",
                DefaultValue = "fallback-token"
            }
        };

        var result = MakeResponse(body: "nothing useful here");

        var vars = ResponseExtractor.Extract(extractors, result);

        vars.Should().HaveCount(1);
        vars["token"].Should().Be("fallback-token");
    }

    [Fact]
    public void ExtractNoMatchAndNoDefaultVariableNotSet()
    {
        var extractors = new List<ExtractorDefinition>
        {
            new()
            {
                Type = "regex",
                Name = "missing",
                Pattern = @"notfound=(\w+)"
                // no defaultValue
            }
        };

        var result = MakeResponse(body: "nothing here");

        var vars = ResponseExtractor.Extract(extractors, result);

        vars.Should().BeEmpty();
    }

    [Fact]
    public void ExtractUnknownTypeSkipsGracefully()
    {
        var extractors = new List<ExtractorDefinition>
        {
            new()
            {
                Type = "unknown_type",
                Name = "x",
                Pattern = "something",
                DefaultValue = "fallback"
            }
        };

        var result = MakeResponse(body: "data");

        var vars = ResponseExtractor.Extract(extractors, result);

        vars.Should().HaveCount(1);
        vars["x"].Should().Be("fallback");
    }

    [Fact]
    public void JsonPathAlternateTypeNameJsonpathWorks()
    {
        var extractor = new ExtractorDefinition
        {
            Type = "jsonpath", // without underscore
            Name = "id",
            Pattern = "id"
        };

        var result = MakeResponse(body: """{"id":"42"}""");

        var value = ResponseExtractor.ApplySingle(extractor, result);

        value.Should().Be("42");
    }

    // ─── Helpers ───────────────────────────────────────────────────

    private static ResponseResult MakeResponse(
        string? body = null,
        Dictionary<string, string>? headers = null)
    {
        return new ResponseResult
        {
            StatusCode = 200,
            DurationMs = 50,
            ResponseBody = body != null ? Encoding.UTF8.GetBytes(body) : null,
            ResponseHeaders = headers ?? new Dictionary<string, string>()
        };
    }
}

