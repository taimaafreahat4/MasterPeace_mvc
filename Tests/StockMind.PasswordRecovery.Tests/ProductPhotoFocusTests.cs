using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StockMind.Models;
using StockMind.Services;
using Xunit;

namespace StockMind.PasswordRecovery.Tests;

public sealed class ProductPhotoFocusTests
{
    [Fact]
    public async Task NativeVisionCoordinatesAreNormalizedBeforeCropping()
    {
        var factory = new VisionFactory("{\"confident\":true,\"left\":252,\"top\":82,\"right\":920,\"bottom\":942}");
        var region = await Service(factory).FindAsync([1, 2, 3], "image/jpeg", "Gloves", CancellationToken.None);
        Assert.NotNull(region);
        Assert.InRange(region.Left, .251f, .253f);
        Assert.InRange(region.Top, .081f, .083f);
        Assert.InRange(region.Right, .919f, .921f);
        Assert.InRange(region.Bottom, .941f, .943f);
        Assert.True(factory.Called);
    }

    [Theory]
    [InlineData("{\"confident\":false,\"left\":0,\"top\":0,\"right\":1000,\"bottom\":1000}")]
    [InlineData("{\"confident\":true,\"left\":-1,\"top\":0,\"right\":1000,\"bottom\":1000}")]
    [InlineData("{\"confident\":true,\"left\":0,\"top\":0,\"right\":1001,\"bottom\":1000}")]
    [InlineData("{\"confident\":true,\"left\":500,\"top\":0,\"right\":400,\"bottom\":1000}")]
    [InlineData("{\"confident\":true,\"left\":500,\"top\":0,\"right\":510,\"bottom\":1000}")]
    [InlineData("{\"unexpected\":true}")]
    public async Task UncertainOrUnsafeFramingFallsBackToManualSelection(string result)
    {
        Assert.Null(await Service(new VisionFactory(result)).FindAsync([1], "image/jpeg", "Gloves", CancellationToken.None));
    }

    [Fact]
    public async Task MissingConfigurationDoesNotSendThePhoto()
    {
        var factory = new VisionFactory("{}");
        var service = new ProductPhotoFocus(factory, Options.Create(new CustomerAIOptions()), NullLogger<ProductPhotoFocus>.Instance);
        Assert.Null(await service.FindAsync([1], "image/jpeg", "Gloves", CancellationToken.None));
        Assert.False(factory.Called);
    }

    private static ProductPhotoFocus Service(VisionFactory factory)
    {
        var options = new CustomerAIOptions();
        options.Gemini.ApiKey = "test-only-key";
        return new(factory, Options.Create(options), NullLogger<ProductPhotoFocus>.Instance);
    }

    private sealed class VisionFactory(string result) : HttpMessageHandler, IHttpClientFactory
    {
        public bool Called { get; private set; }
        public HttpClient CreateClient(string name) => new(this, false)
            { BaseAddress = new Uri("https://vision-test.invalid/") };
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Called = true;
            var envelope = JsonSerializer.Serialize(new { candidates = new[] { new { content = new { parts = new[] { new { text = result } } } } } });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent(envelope, Encoding.UTF8, "application/json") });
        }
    }
}
