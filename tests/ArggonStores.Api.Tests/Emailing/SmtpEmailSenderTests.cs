using System.Net.Mail;
using ArggonStores.Application.Email;
using ArggonStores.Infrastructure.Emailing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Emailing;

public class SmtpEmailSenderTests
{
    [Fact]
    public async Task SendAsync_HtmlAndText_SendsBothAlternateViews()
    {
        var capture = new CapturingSmtpClientFactory();
        var sender = CreateSender(capture);

        var result = await sender.SendAsync(new EmailMessage
        {
            To = "merchant@example.com",
            Subject = "Trial ends",
            HtmlBody = "<p>Reminder</p>",
            TextBody = "Reminder",
        });

        Assert.True(result.Succeeded);
        Assert.NotNull(capture.LastMessage);
        Assert.Equal(2, capture.LastMessage!.AlternateViews.Count);
        Assert.Contains(capture.LastMessage.AlternateViews, v => v.ContentType.MediaType == "text/plain");
        Assert.Contains(capture.LastMessage.AlternateViews, v => v.ContentType.MediaType == "text/html");
        // Body must stay empty so System.Net.Mail does not re-emit HTML as text/plain.
        Assert.True(string.IsNullOrEmpty(capture.LastMessage.Body));
    }

    [Fact]
    public async Task SendAsync_HtmlOnly_UsesBodyIsHtml()
    {
        var capture = new CapturingSmtpClientFactory();
        var sender = CreateSender(capture);

        var result = await sender.SendAsync(new EmailMessage
        {
            To = "merchant@example.com",
            Subject = "Html only",
            HtmlBody = "<p>Hi</p>",
            TextBody = null,
        });

        Assert.True(result.Succeeded);
        Assert.NotNull(capture.LastMessage);
        Assert.Empty(capture.LastMessage!.AlternateViews);
        Assert.Equal("<p>Hi</p>", capture.LastMessage.Body);
        Assert.True(capture.LastMessage.IsBodyHtml);
    }

    [Fact]
    public void BuildMailMessage_HtmlAndText_DoesNotPutHtmlInBody()
    {
        var mail = SmtpEmailSender.BuildMailMessage(
            new EmailMessage
            {
                To = "a@b.com",
                Subject = "s",
                HtmlBody = "<b>x</b>",
                TextBody = "x",
            },
            fromAddress: "from@example.com",
            fromDisplayName: null);

        using (mail)
        {
            Assert.True(string.IsNullOrEmpty(mail.Body));
            Assert.Equal(2, mail.AlternateViews.Count);
            Assert.Contains(mail.AlternateViews, v => v.ContentType.MediaType == "text/html");
            Assert.Contains(mail.AlternateViews, v => v.ContentType.MediaType == "text/plain");
        }
    }

    private static SmtpEmailSender CreateSender(ISmtpClientFactory factory)
    {
        var options = Options.Create(new EmailOptions
        {
            Provider = EmailProvider.Smtp,
            FromAddress = "noreply@example.com",
            Smtp = new SmtpEmailOptions { Host = "smtp.example.com", Port = 587, TimeoutSeconds = 15 },
        });
        return new SmtpEmailSender(options, factory, NullLogger<SmtpEmailSender>.Instance);
    }

    private sealed class CapturingSmtpClientFactory : ISmtpClientFactory
    {
        public MailMessage? LastMessage { get; set; }

        public ISmtpClient Create(SmtpEmailOptions smtp) => new CapturingSmtpClient(this);
    }

    private sealed class CapturingSmtpClient(CapturingSmtpClientFactory owner) : ISmtpClient
    {
        public Task SendMailAsync(MailMessage message, CancellationToken cancellationToken = default)
        {
            // Clone essential bits — MailMessage is disposed by sender after send.
            owner.LastMessage = CloneForAssert(message);
            return Task.CompletedTask;
        }

        public void Dispose()
        {
        }

        private static MailMessage CloneForAssert(MailMessage source)
        {
            var clone = new MailMessage
            {
                Subject = source.Subject,
                Body = source.Body,
                IsBodyHtml = source.IsBodyHtml,
            };
            foreach (MailAddress to in source.To)
            {
                clone.To.Add(to.Address);
            }

            foreach (AlternateView view in source.AlternateViews)
            {
                using var reader = new StreamReader(view.ContentStream);
                view.ContentStream.Position = 0;
                var body = reader.ReadToEnd();
                view.ContentStream.Position = 0;
                clone.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
                    body,
                    null,
                    view.ContentType.MediaType));
            }

            return clone;
        }
    }
}
