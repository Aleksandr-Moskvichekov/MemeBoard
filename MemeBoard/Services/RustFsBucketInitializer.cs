using S3Storage;

namespace MemeBoard.Services;

public sealed class RustFsBucketInitializer(
    IS3Client client,
    IConfiguration configuration,
    ILogger<RustFsBucketInitializer> logger)
{
    private const int MaxAttempts = 10;

    public async Task EnsureBucketAsync(CancellationToken cancellationToken)
    {
        var bucketName = configuration["ObjectStorage:Bucket"] ?? "memes";

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                if (await client.BucketExistsAsync(bucketName))
                {
                    return;
                }

                await client.CreateBucketAsync(bucketName);
                logger.LogInformation("Created RustFS bucket {BucketName}.", bucketName);
                return;
            }
            catch (S3Exception exception) when (IsServiceNotReady(exception) && attempt < MaxAttempts)
            {
                var delay = TimeSpan.FromSeconds(Math.Min(attempt, 3));
                logger.LogWarning(
                    exception,
                    "RustFS bucket service is not ready; retrying attempt {Attempt}/{MaxAttempts} in {Delay}.",
                    attempt,
                    MaxAttempts,
                    delay);
                await Task.Delay(delay, cancellationToken);
            }
        }

        throw new InvalidOperationException($"Could not initialize RustFS bucket '{bucketName}'.");
    }

    private static bool IsServiceNotReady(S3Exception exception) =>
        exception.Message.Contains("HTTP 503", StringComparison.OrdinalIgnoreCase)
        || exception.Message.Contains("[503]", StringComparison.OrdinalIgnoreCase)
        || exception.Message.Contains("Service not ready", StringComparison.OrdinalIgnoreCase);
}
