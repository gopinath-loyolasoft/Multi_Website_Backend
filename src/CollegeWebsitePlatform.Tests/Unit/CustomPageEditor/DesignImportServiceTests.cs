using System.Net;
using System.Text;
using CollegeWebsitePlatform.Infrastructure.CustomPageEditor.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace CollegeWebsitePlatform.Tests.Unit.CustomPageEditor;

public class DesignImportServiceTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;
        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) => _handler = handler;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_handler(request));
    }

    private static readonly byte[] MinimalPngBytes =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D,
    ];

    [Fact]
    public async Task ImportFromScreenshotAsync_ReturnsFallbackBlocks_WhenApiKeyMissing()
    {
        var config = new ConfigurationBuilder().Build();
        var service = new DesignImportService(config, new HtmlSanitizerService());

        var result = await service.ImportFromScreenshotAsync(MinimalPngBytes, "image/png", "Staff Profile");

        Assert.True(result.UsedFallback);
        Assert.True(result.BlockCount >= 2);
        Assert.Contains("Staff", result.Blocks.GetRawText());
    }

    [Fact]
    public async Task ImportFromScreenshotAsync_RejectsInvalidImageSignature()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AiDesignImporter:GeminiApiKey"] = "test-key" })
            .Build();
        var service = new DesignImportService(config, new HtmlSanitizerService());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ImportFromScreenshotAsync(Encoding.UTF8.GetBytes("not-a-real-png-file"), "image/png"));
    }

    [Fact]
    public async Task ImportFromScreenshotAsync_SanitizesAndReturnsBlocks_WhenVisionSucceeds()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AiDesignImporter:GeminiApiKey"] = "test-key" })
            .Build();

        const string geminiPayload = """
        {
          "candidates": [
            {
              "content": {
                "parts": [
                  {
                    "text": "[{\"id\":\"b1\",\"type\":\"HEADING\",\"content\":{\"text\":\"Dr. A. Kumar\",\"level\":2},\"styles\":{}},{\"id\":\"b2\",\"type\":\"PARAGRAPH\",\"content\":{\"text\":\"<script>alert(1)</script>Professor of CS\"},\"styles\":{}}]"
                  }
                ]
              }
            }
          ]
        }
        """;

        var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(geminiPayload, Encoding.UTF8, "application/json"),
            }));

        var service = new DesignImportService(config, new HtmlSanitizerService(), client);
        var result = await service.ImportFromScreenshotAsync(MinimalPngBytes, "image/png", "Staff Profile");

        Assert.Equal(2, result.BlockCount);
        var json = result.Blocks.GetRawText();
        Assert.Contains("Dr. A. Kumar", json);
        Assert.DoesNotContain("<script>", json, StringComparison.OrdinalIgnoreCase);
    }
}
