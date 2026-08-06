using Amazon.S3;
using Amazon.S3.Model;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Models;

namespace ProductManagerAws.Web.Services;

/// <summary>
/// Handles image upload, validation, S3 storage, and pre-signed URL generation.
/// Implements compensation logic for orphan image cleanup.
/// </summary>
public class ImageService : IImageService
{
    private const long MaxFileSizeBytes = 5 * 1024 * 1024; // 5 MB
    private const int MaxDimensionPixels = 4096;
    private static readonly TimeSpan PresignedUrlExpiration = TimeSpan.FromHours(1);
    private static readonly TimeSpan DeleteTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Maps file extensions to their valid Content-Type values.
    /// </summary>
    private static readonly Dictionary<string, string> ExtensionToContentType = new(StringComparer.OrdinalIgnoreCase)
    {
        { ".jpg", "image/jpeg" },
        { ".jpeg", "image/jpeg" },
        { ".png", "image/png" },
        { ".webp", "image/webp" }
    };

    private readonly IAmazonS3 _s3Client;
    private readonly string _bucketName;
    private readonly ILogger<ImageService> _logger;

    public ImageService(IAmazonS3 s3Client, EnvironmentConfig config, ILogger<ImageService> logger)
    {
        _s3Client = s3Client;
        _bucketName = config.S3ProductsBucket;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<Result<ImageUploadResult>> UploadAsync(Stream imageStream, string fileName, string contentType)
    {
        // 1. Validate file extension
        var extension = Path.GetExtension(fileName)?.ToLowerInvariant();
        if (string.IsNullOrEmpty(extension) || !ExtensionToContentType.ContainsKey(extension))
        {
            return Result<ImageUploadResult>.Failure(
                $"Invalid file format. Allowed formats: JPG, JPEG, PNG, WEBP.");
        }

        // 2. Validate Content-Type matches extension
        var expectedContentType = ExtensionToContentType[extension];
        if (!string.Equals(contentType, expectedContentType, StringComparison.OrdinalIgnoreCase))
        {
            return Result<ImageUploadResult>.Failure(
                $"Content-Type '{contentType}' is incompatible with file extension '{extension}'. " +
                $"Expected Content-Type: '{expectedContentType}'.");
        }

        // 3. Validate file size
        if (imageStream.Length > MaxFileSizeBytes)
        {
            return Result<ImageUploadResult>.Failure(
                $"File size exceeds the maximum allowed of 5 MB. Current size: {imageStream.Length / (1024.0 * 1024.0):F2} MB.");
        }

        // 4. Validate image dimensions
        var dimensionResult = await ValidateDimensionsAsync(imageStream);
        if (!dimensionResult.IsSuccess)
        {
            return Result<ImageUploadResult>.Failure(dimensionResult.ErrorMessage!);
        }

        // Reset stream position after reading dimensions
        imageStream.Position = 0;

        // 5. Generate unique key with GUID under "products/" prefix
        var imageKey = $"products/{Guid.NewGuid()}{extension}";

        // 6. Upload to S3
        try
        {
            var putRequest = new PutObjectRequest
            {
                BucketName = _bucketName,
                Key = imageKey,
                InputStream = imageStream,
                ContentType = contentType
            };

            await _s3Client.PutObjectAsync(putRequest);

            _logger.LogInformation(
                "Image uploaded successfully to S3. Key: {ImageKey}, Bucket: {BucketName}",
                imageKey, _bucketName);

            // Generate presigned URL for the newly uploaded image
            var imageUrl = await GetPresignedUrlAsync(imageKey);
            return Result<ImageUploadResult>.Success(new ImageUploadResult(imageKey, imageUrl));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upload image to S3. Key: {ImageKey}, Bucket: {BucketName}",
                imageKey, _bucketName);
            return Result<ImageUploadResult>.Failure("Failed to upload image. Please try again.");
        }
    }

    /// <inheritdoc />
    public async Task<string> GetPresignedUrlAsync(string imageKey)
    {
        var request = new GetPreSignedUrlRequest
        {
            BucketName = _bucketName,
            Key = imageKey,
            Expires = DateTime.UtcNow.Add(PresignedUrlExpiration)
        };

        var url = await Task.FromResult(_s3Client.GetPreSignedURL(request));

        _logger.LogInformation(
            "Generated pre-signed URL for image. Key: {ImageKey}, Expiration: {Expiration}",
            imageKey, PresignedUrlExpiration);

        return url;
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string imageKey)
    {
        using var cts = new CancellationTokenSource(DeleteTimeout);

        try
        {
            var deleteRequest = new DeleteObjectRequest
            {
                BucketName = _bucketName,
                Key = imageKey
            };

            await _s3Client.DeleteObjectAsync(deleteRequest, cts.Token);

            _logger.LogInformation(
                "Orphan image deleted from S3 successfully. Key: {ImageKey}, Bucket: {BucketName}",
                imageKey, _bucketName);
        }
        catch (OperationCanceledException)
        {
            _logger.LogError(
                "Orphan image deletion timed out after {Timeout}s. " +
                "Key: {ImageKey}, Bucket: {BucketName}. Event registered for reconciliation.",
                DeleteTimeout.TotalSeconds, imageKey, _bucketName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Failed to delete orphan image from S3. " +
                "Key: {ImageKey}, Bucket: {BucketName}. Event registered for reconciliation.",
                imageKey, _bucketName);
        }
    }

    /// <summary>
    /// Validates that image dimensions do not exceed 4096x4096 pixels.
    /// Reads the image header to determine dimensions without loading the full bitmap into memory.
    /// </summary>
    private static async Task<Result> ValidateDimensionsAsync(Stream imageStream)
    {
        try
        {
            imageStream.Position = 0;

            // Read the stream into a byte array for dimension checking
            using var memoryStream = new MemoryStream();
            await imageStream.CopyToAsync(memoryStream);
            memoryStream.Position = 0;

            var (width, height) = GetImageDimensions(memoryStream);

            if (width > MaxDimensionPixels || height > MaxDimensionPixels)
            {
                return Result.Failure(
                    $"Image dimensions exceed the maximum allowed of {MaxDimensionPixels}x{MaxDimensionPixels} pixels. " +
                    $"Current dimensions: {width}x{height}.");
            }

            // Reset the original stream position
            imageStream.Position = 0;

            return Result.Success();
        }
        catch (Exception)
        {
            return Result.Failure("Unable to read image dimensions. The file may be corrupted or not a valid image.");
        }
    }

    /// <summary>
    /// Reads image dimensions from the stream header bytes.
    /// Supports JPEG, PNG, and WEBP formats.
    /// </summary>
    private static (int Width, int Height) GetImageDimensions(Stream stream)
    {
        stream.Position = 0;
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);

        var header = reader.ReadBytes(30);

        // PNG: starts with 0x89 0x50 0x4E 0x47
        if (header.Length >= 24 &&
            header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47)
        {
            // Width at offset 16 (4 bytes big-endian), Height at offset 20 (4 bytes big-endian)
            var width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
            var height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
            return (width, height);
        }

        // JPEG: starts with 0xFF 0xD8
        if (header.Length >= 2 && header[0] == 0xFF && header[1] == 0xD8)
        {
            return GetJpegDimensions(stream);
        }

        // WEBP: starts with RIFF....WEBP
        if (header.Length >= 30 &&
            header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 && // RIFF
            header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50) // WEBP
        {
            return GetWebpDimensions(stream);
        }

        throw new InvalidOperationException("Unable to determine image format for dimension extraction.");
    }

    /// <summary>
    /// Reads JPEG dimensions by scanning for SOF markers.
    /// </summary>
    private static (int Width, int Height) GetJpegDimensions(Stream stream)
    {
        stream.Position = 2; // Skip SOI marker (FF D8)
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);

        while (stream.Position < stream.Length - 1)
        {
            var marker = reader.ReadByte();
            if (marker != 0xFF) continue;

            var markerType = reader.ReadByte();

            // Skip padding bytes
            if (markerType == 0xFF || markerType == 0x00) continue;

            // SOF markers (Start of Frame) contain image dimensions
            // SOF0=0xC0, SOF1=0xC1, SOF2=0xC2 (progressive)
            if (markerType >= 0xC0 && markerType <= 0xC3)
            {
                // Skip segment length (2 bytes) and precision (1 byte)
                reader.ReadBytes(3);
                var height = (reader.ReadByte() << 8) | reader.ReadByte();
                var width = (reader.ReadByte() << 8) | reader.ReadByte();
                return (width, height);
            }

            // Skip other segments
            if (markerType == 0xD9) break; // EOI
            if (markerType >= 0xD0 && markerType <= 0xD7) continue; // RST markers have no length

            // Read segment length and skip
            var segLength = (reader.ReadByte() << 8) | reader.ReadByte();
            if (segLength < 2) break;
            stream.Position += segLength - 2;
        }

        throw new InvalidOperationException("Could not find JPEG dimensions in SOF marker.");
    }

    /// <summary>
    /// Reads WebP dimensions from the VP8/VP8L/VP8X chunk.
    /// </summary>
    private static (int Width, int Height) GetWebpDimensions(Stream stream)
    {
        stream.Position = 12; // Skip RIFF header (12 bytes)
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);

        var chunkHeader = reader.ReadBytes(4);
        var chunkHeaderStr = System.Text.Encoding.ASCII.GetString(chunkHeader);

        if (chunkHeaderStr == "VP8 ")
        {
            // Lossy WebP: skip chunk size (4 bytes) + 6 bytes to reach dimensions
            reader.ReadBytes(4 + 6);
            var width = reader.ReadUInt16() & 0x3FFF;
            var height = reader.ReadUInt16() & 0x3FFF;
            return (width, height);
        }

        if (chunkHeaderStr == "VP8L")
        {
            // Lossless WebP: skip chunk size (4 bytes) + 1 signature byte
            reader.ReadBytes(4 + 1);
            var bits = reader.ReadUInt32();
            var width = (int)(bits & 0x3FFF) + 1;
            var height = (int)((bits >> 14) & 0x3FFF) + 1;
            return (width, height);
        }

        if (chunkHeaderStr == "VP8X")
        {
            // Extended WebP: skip chunk size (4 bytes) + flags (4 bytes)
            reader.ReadBytes(4 + 4);
            // Canvas width and height are 24-bit values (little-endian) + 1
            var widthBytes = reader.ReadBytes(3);
            var width = (widthBytes[0] | (widthBytes[1] << 8) | (widthBytes[2] << 16)) + 1;
            var heightBytes = reader.ReadBytes(3);
            var height = (heightBytes[0] | (heightBytes[1] << 8) | (heightBytes[2] << 16)) + 1;
            return (width, height);
        }

        throw new InvalidOperationException($"Unsupported WebP chunk type: {chunkHeaderStr}");
    }
}
