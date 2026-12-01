using System.Text;
using System.Text.Json;
using Application.Modules.Identity.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Persistence.Modules.Identity;

public sealed class BrevoEmailOtpSender(
    HttpClient client,
    IConfiguration configuration,
    ILogger<BrevoEmailOtpSender> logger) : IEmailOtpSender, IVendorApprovalEmailSender
{
    public async Task SendAsync(string email, string code, CancellationToken ct)
    {
        var payload = new { sender = new { email = GetSenderEmail(), name = GetSenderName() },
            to = new[] { new { email } }, subject = "Your OwambeMarket sign-in code",
            textContent = $"Your OwambeMarket verification code is {code}. It expires in 10 minutes. If you did not request this, ignore this email.",
            htmlContent = $"""
                <!doctype html>
                <html lang="en">
                <body style="margin:0;padding:24px;background:#ffffff;font-family:Arial,Helvetica,sans-serif;color:#202124;">
                  <div style="max-width:600px;margin:0 auto;">
                    <p style="margin:0 0 16px;font-size:16px;">Use this verification code to sign in to OwambeMarket:</p>
                    <div style="box-sizing:border-box;padding:20px 24px;background:#f0f4f9;border-radius:12px;">
                      <p style="margin:0 0 12px;font-size:14px;color:#3c4043;">Your verification code</p>
                      <p style="margin:0;font-family:Consolas,'Courier New',monospace;font-size:30px;letter-spacing:8px;color:#202124;">{System.Net.WebUtility.HtmlEncode(code)}</p>
                    </div>
                    <p style="margin:16px 0 0;font-size:14px;color:#5f6368;">This code expires in 10 minutes. If you did not request it, you can ignore this email.</p>
                  </div>
                </body>
                </html>
                """ };
        await SendAsync(payload, "verification", ct);
    }

    public async Task SendVendorApprovedAsync(string email, string vendorName, CancellationToken ct)
    {
        var greetingName = string.IsNullOrWhiteSpace(vendorName) ? "Vendor" : vendorName.Trim();
        var body = $"Hi {greetingName},\n\n" +
            "Welcome to Owambe Marketplace - we're so excited to have you on board!\n\n" +
            "Your vendor account has been successfully created, and your shop is now ready. You can now showcase your clothes, shoes, bags, jewellery, and other fashion items to thousands of buyers across the country.\n\n" +
            "Here's what you can do now:\n" +
            "- Upload your products with photos and prices\n" +
            "- Set up your shop profile and brand\n" +
            "- Start receiving orders from buyers nationwide\n\n" +
            "This is your stage to exhibit your skills, grow your brand, and turn your talent into real profit.\n\n" +
            "If you need help setting up your shop or uploading your first product, just reply to this email - our team is happy to help.\n\n" +
            "Welcome again to the Owambe family. Let's make it a celebration of sales! \U0001F6CD\uFE0F\n\n" +
            "Warm regards,\nThe Owambe Marketplace Team";
        var payload = new { sender = new { email = GetSenderEmail(), name = GetSenderName() },
            to = new[] { new { email } }, subject = "Welcome to Owambe Marketplace!",
            textContent = body };
        await SendAsync(payload, "vendor approval", ct);
    }

    private async Task SendAsync<T>(T payload, string emailType, CancellationToken ct)
    {
        var key = configuration["Brevo:ApiKey"] ?? throw new InvalidOperationException("Brevo:ApiKey is not configured.");
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("api-key", key);
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await client.SendAsync(request, ct);
        if (response.IsSuccessStatusCode)
            return;

        var responseBody = await response.Content.ReadAsStringAsync(ct);
        string? errorCode = null;
        string? errorMessage = null;
        try
        {
            using var error = JsonDocument.Parse(responseBody);
            if (error.RootElement.TryGetProperty("code", out var providerCode))
                errorCode = providerCode.GetString();
            if (error.RootElement.TryGetProperty("message", out var message))
                errorMessage = message.GetString();
        }
        catch (JsonException)
        {
            logger.LogError("Brevo email request failed with HTTP {StatusCode} and a non-JSON error response.",
                (int)response.StatusCode);
            throw new InvalidOperationException(
                $"Brevo could not send the {emailType} email (HTTP {(int)response.StatusCode}).");
        }

        logger.LogError(
            "Brevo email request failed with HTTP {StatusCode}. Provider code: {ProviderCode}; message: {ProviderMessage}",
            (int)response.StatusCode, errorCode, errorMessage);
        throw new InvalidOperationException(
            $"Brevo could not send the {emailType} email (HTTP {(int)response.StatusCode}).");
    }

    private string GetSenderEmail() => configuration["Brevo:SenderEmail"]
        ?? throw new InvalidOperationException("Brevo:SenderEmail is not configured.");

    private string GetSenderName() => configuration["Brevo:SenderName"] ?? "OwambeMarket";
}
