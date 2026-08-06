using ProductManagerAws.Web.Models;

namespace ProductManagerAws.Web.Services;

/// <summary>
/// Service responsible for image upload, validation, pre-signed URL generation,
/// and S3 storage management for product images.
/// </summary>
public interface IImageService
{
    /// <summary>
    /// Validates and uploads an image to S3.
    /// Returns the image key and URL on success, or an error message on failure.
    /// </summary>
    Task<Result<ImageUploadResult>> UploadAsync(Stream imageStream, string fileName, string contentType);

    /// <summary>
    /// Generates a pre-signed URL for the specified image key with 1-hour expiration.
    /// </summary>
    Task<string> GetPresignedUrlAsync(string imageKey);

    /// <summary>
    /// Deletes an image from S3. Used for compensation when DynamoDB fails after upload.
    /// If deletion fails, logs an event for later reconciliation.
    /// Timeout: 30 seconds.
    /// </summary>
    Task DeleteAsync(string imageKey);
}

/// <summary>
/// Result of a successful image upload containing the S3 key and accessible URL.
/// </summary>
public record ImageUploadResult(string ImageKey, string ImageUrl);
