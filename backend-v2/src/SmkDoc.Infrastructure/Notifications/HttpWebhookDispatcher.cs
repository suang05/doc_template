using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Polly.CircuitBreaker;
using Polly.RateLimiting;
using Polly.Timeout;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;

namespace SmkDoc.Infrastructure.Notifications;

public sealed class HttpWebhookDispatcher(
    HttpClient httpClient,
    TimeProvider timeProvider,
    ILogger<HttpWebhookDispatcher> logger) : IWebhookDispatcher
{
    public static readonly HttpRequestOptionsKey<IReadOnlyList<string>> AllowedCidrsOptionKey = new("SmkDoc.AllowedEgressCidrs");

    public async Task DispatchAsync(WebhookDispatchRequest request, CancellationToken ct)
    {
        var deliveryId = Guid.CreateVersion7().ToString("D");
        var unixTs = timeProvider.GetUtcNow().ToUnixTimeSeconds();
        var signatureHex = ComputeSignatureHex(unixTs, request.PayloadJson, request.HmacSecret);

        using var message = new HttpRequestMessage(HttpMethod.Post, request.CallbackUrl)
        {
            Content = new StringContent(request.PayloadJson, Encoding.UTF8, "application/json"),
        };

        message.Options.Set(AllowedCidrsOptionKey, request.AllowedEgressCidrs);
        message.Headers.Add("X-SmkDoc-Event", request.EventType);
        message.Headers.Add("X-SmkDoc-Delivery-Id", deliveryId);
        message.Headers.Add("X-SmkDoc-Signature", string.Create(CultureInfo.InvariantCulture, $"t={unixTs},v1={signatureHex}"));

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (TimeoutRejectedException ex)
        {
            throw new TimeoutException($"Webhook delivery '{deliveryId}' timed out.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"Webhook delivery '{deliveryId}' timed out.", ex);
        }
        catch (BrokenCircuitException ex)
        {
            throw new ExternalServiceException($"Webhook delivery '{deliveryId}' blocked by open host circuit breaker.", ex);
        }
        catch (RateLimiterRejectedException ex)
        {
            throw new ExternalServiceException($"Webhook delivery '{deliveryId}' rejected by concurrency limiter.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new ExternalServiceException($"Webhook delivery '{deliveryId}' failed due to network error.", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                NotificationLogEvents.WebhookDeliveryFailed(logger, deliveryId, request.EventType, status);
                throw new ExternalServiceException($"Webhook endpoint responded with HTTP {status}.");
            }

            NotificationLogEvents.WebhookDelivered(logger, deliveryId, request.EventType, (int)response.StatusCode);
        }
    }

    public static string ComputeSignatureHex(long unixTimestamp, string rawJsonBody, string hmacSecret)
    {
        var signedPayload = string.Create(CultureInfo.InvariantCulture, $"{unixTimestamp}.{rawJsonBody}");
        var keyBytes = Encoding.UTF8.GetBytes(hmacSecret);
        var payloadBytes = Encoding.UTF8.GetBytes(signedPayload);
        return Convert.ToHexStringLower(HMACSHA256.HashData(keyBytes, payloadBytes));
    }
}
