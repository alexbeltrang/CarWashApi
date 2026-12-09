using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Carwash.Printing.Contracts;
using Carwash.Printing.Windows;
using Microsoft.Extensions.Options;

namespace Carwash.PrintAgent;

public sealed class PrintAgentWorker(
    IHttpClientFactory clients,
    IOptions<PrintAgentOptions> options,
    IAgentCredentialStore credentials,
    IReceiptPrinter printer,
    ILogger<PrintAgentWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!Uri.TryCreate(settings.ApiBaseUrl, UriKind.Absolute, out var baseAddress)
            || baseAddress.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("PRINT_AGENT_HTTPS_URL_REQUIRED");
        if (string.IsNullOrWhiteSpace(settings.PrinterName)
            || settings.PollIntervalSeconds is < 1 or > 60
            || settings.MaximumPaperWidthMm is not (58 or 60 or 80))
            throw new InvalidOperationException("PRINT_AGENT_CONFIGURATION_INVALID");

        string token;
        try { token = credentials.Load(); }
        catch (FileNotFoundException)
        {
            logger.LogError("PRINT_AGENT_CREDENTIAL_NOT_CONFIGURED");
            throw new InvalidOperationException("PRINT_AGENT_CREDENTIAL_NOT_CONFIGURED");
        }
        catch (CryptographicException)
        {
            logger.LogError("PRINT_AGENT_CREDENTIAL_UNAVAILABLE");
            throw new InvalidOperationException("PRINT_AGENT_CREDENTIAL_UNAVAILABLE");
        }

        var client = clients.CreateClient("PrintAgent");
        client.BaseAddress = baseAddress;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var sessionId = Guid.NewGuid();
        while (!stoppingToken.IsCancellationRequested)
        {
            var sessionReady = await StartSessionAsync(client, sessionId, stoppingToken);
            if (!sessionReady)
            {
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
                sessionId = Guid.NewGuid();
                continue;
            }

            var claimRequestId = Guid.NewGuid();
            var nextPoll = TimeSpan.FromSeconds(settings.PollIntervalSeconds);
            while (!stoppingToken.IsCancellationRequested)
            {
                var response = await ClaimAsync(client, new(sessionId, claimRequestId), stoppingToken);
                if (response.Kind == ResponseKind.Unauthorized) break;
                if (response.Kind == ResponseKind.Retry)
                {
                    await Task.Delay(response.Delay, stoppingToken);
                    continue;
                }
                if (response.Job is null)
                {
                    claimRequestId = Guid.NewGuid();
                    await Task.Delay(nextPoll, stoppingToken);
                    continue;
                }

                var job = response.Job;
                if (job.Estado == "PROCESSING")
                {
                    var result = Submit(job, settings);
                    if (!await ReportAsync(client, job, result, stoppingToken)) break;
                }
                claimRequestId = Guid.NewGuid();
            }
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            sessionId = Guid.NewGuid();
        }
    }

    private async Task<bool> StartSessionAsync(HttpClient client, Guid sessionId, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var response = await client.PostAsJsonAsync("api/print-agent/session",
                    new AgentSessionRequest(sessionId), cancellationToken);
                if (response.IsSuccessStatusCode) return true;
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    logger.LogError("PRINT_AGENT_AUTHORIZATION_REJECTED");
                    return false;
                }
                if (!IsTransient(response.StatusCode))
                {
                    logger.LogError("PRINT_AGENT_SESSION_FAILED {StatusCode}", (int)response.StatusCode);
                    return false;
                }
                await Task.Delay(GetRetryDelay(response), cancellationToken);
            }
            catch (HttpRequestException)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            }
        }
        return false;
    }

    private async Task<ClaimResponse> ClaimAsync(HttpClient client, ClaimPrintJobRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.PostAsJsonAsync("api/print-agent/jobs/claim", request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NoContent) return new(ResponseKind.Empty, null, TimeSpan.Zero);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                logger.LogError("PRINT_AGENT_AUTHORIZATION_REJECTED");
                return new(ResponseKind.Unauthorized, null, TimeSpan.Zero);
            }
            if (IsTransient(response.StatusCode))
                return new(ResponseKind.Retry, null, GetRetryDelay(response));
            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("PRINT_AGENT_CLAIM_FAILED {StatusCode}", (int)response.StatusCode);
                return new(ResponseKind.Unauthorized, null, TimeSpan.Zero);
            }
            var job = await response.Content.ReadFromJsonAsync<ClaimedPrintJobDto>(cancellationToken);
            if (job is null || job.SolicitudId == Guid.Empty || job.SessionId != request.SessionId
                || job.ClaimRequestId != request.ClaimRequestId
                || job.Estado is not ("PROCESSING" or "SUBMITTED" or "FAILED" or "UNKNOWN")
                || job.AnchoMm is not (58 or 60 or 80) || string.IsNullOrWhiteSpace(job.Snapshot))
            {
                logger.LogError("PRINT_AGENT_RESPONSE_INVALID");
                return new(ResponseKind.Unauthorized, null, TimeSpan.Zero);
            }
            return new(ResponseKind.Job, job, TimeSpan.Zero);
        }
        catch (HttpRequestException)
        {
            return new(ResponseKind.Retry, null, TimeSpan.FromSeconds(5));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(ResponseKind.Retry, null, TimeSpan.FromSeconds(5));
        }
    }

    private PrintResult Submit(ClaimedPrintJobDto job, PrintAgentOptions settings)
    {
        try
        {
            printer.Submit(settings.PrinterName, job.Snapshot, job.AnchoMm, "CarWash-" + job.SolicitudId);
            logger.LogInformation("PRINT_AGENT_SPOOLER_ACCEPTED {JobId}", job.SolicitudId);
            return new("SUBMITTED", null);
        }
        catch (PrinterUnavailableException)
        {
            logger.LogWarning("PRINT_AGENT_PRINTER_UNAVAILABLE {JobId}", job.SolicitudId);
            return new("FAILED", "PRINTER_UNAVAILABLE");
        }
        catch (PrintPreparationException)
        {
            logger.LogWarning("PRINT_AGENT_PREPARATION_FAILED {JobId}", job.SolicitudId);
            return new("FAILED", "PRINT_PREPARATION_FAILED");
        }
        catch (PrintSubmissionUnknownException)
        {
            logger.LogError("PRINT_AGENT_RESULT_UNKNOWN {JobId}", job.SolicitudId);
            return new("UNKNOWN", "PRINT_RESULT_UNKNOWN");
        }
    }

    private async Task<bool> ReportAsync(HttpClient client, ClaimedPrintJobDto job, PrintResult result,
        CancellationToken cancellationToken)
    {
        var request = new ReportPrintResultRequest(job.SessionId, job.ClaimRequestId, result.State, result.ErrorCode);
        var path = $"api/print-agent/jobs/{job.SolicitudId:D}/result";
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var response = await client.PostAsJsonAsync(path, request, cancellationToken);
                if (response.IsSuccessStatusCode) return true;
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    logger.LogError("PRINT_AGENT_AUTHORIZATION_REJECTED_AFTER_SUBMISSION {JobId}", job.SolicitudId);
                    return false;
                }
                if (!IsTransient(response.StatusCode))
                {
                    logger.LogError("PRINT_AGENT_RESULT_REPORT_FAILED {JobId} {StatusCode}",
                        job.SolicitudId, (int)response.StatusCode);
                    return false;
                }
                await Task.Delay(GetRetryDelay(response), cancellationToken);
            }
            catch (HttpRequestException)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            }
        }
        return false;
    }

    private static bool IsTransient(HttpStatusCode status) =>
        status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
            || (int)status >= 500;

    private static TimeSpan GetRetryDelay(HttpResponseMessage response)
    {
        var delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5);
        return TimeSpan.FromSeconds(Math.Clamp(delay.TotalSeconds, 1, 60));
    }

    private enum ResponseKind { Empty, Job, Retry, Unauthorized }

    private sealed record ClaimResponse(ResponseKind Kind, ClaimedPrintJobDto? Job, TimeSpan Delay);
    private sealed record PrintResult(string State, string? ErrorCode);
}
