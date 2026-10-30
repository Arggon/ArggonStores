using System.Net;
using ArggonStores.Api.Controllers;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;

namespace ArggonStores.Tests.Controllers;

/// <summary>#914: the server's MaxRequestBodySize tripping mid-read on a chunked body maps to 413, not 500.</summary>
public class MercadoPagoWebhookBodyLimitTests
{
    [Fact]
    public async Task Receive_WhenBodyReadThrowsRequestTooLarge_Returns413_WithoutErrorLog()
    {
        var logger = new CapturingLogger();
        var controller = new MercadoPagoWebhookController(
            new Mock<IWebhookEventRepository>(MockBehavior.Strict).Object,
            new Mock<IStoreMercadoPagoResolver>(MockBehavior.Strict).Object,
            new Mock<IStoreSettingsRepository>(MockBehavior.Strict).Object,
            new TenantContext(NullLogger<TenantContext>.Instance),
            TimeProvider.System,
            logger);

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Method = HttpMethods.Post;
        httpContext.Request.ContentType = "application/json";
        httpContext.Request.Body = new TooLargeBodyStream();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        var result = await controller.Receive();

        var status = Assert.IsType<StatusCodeResult>(result);
        Assert.Equal((int)HttpStatusCode.RequestEntityTooLarge, status.StatusCode);
        Assert.DoesNotContain(logger.Levels, l => l >= LogLevel.Error);
        Assert.Single(logger.Levels, l => l == LogLevel.Warning);
    }

    private sealed class TooLargeBodyStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw TooLarge();
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw TooLarge();
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => throw TooLarge();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private static BadHttpRequestException TooLarge() =>
            new("Request body too large.", StatusCodes.Status413PayloadTooLarge);
    }

    private sealed class CapturingLogger : ILogger<MercadoPagoWebhookController>
    {
        public List<LogLevel> Levels { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Levels.Add(logLevel);
    }
}
