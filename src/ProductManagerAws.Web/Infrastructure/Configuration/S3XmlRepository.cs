using System.Xml.Linq;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.AspNetCore.DataProtection.Repositories;

namespace ProductManagerAws.Web.Infrastructure.Configuration;

/// <summary>
/// Custom IXmlRepository that stores Data Protection keys in S3
/// for shared access across multiple Elastic Beanstalk instances.
/// </summary>
public class S3XmlRepository : IXmlRepository
{
    private readonly IAmazonS3 _s3Client;
    private readonly string _bucketName;
    private readonly string _keyPrefix;
    private readonly ILogger<S3XmlRepository> _logger;

    public S3XmlRepository(IAmazonS3 s3Client, string bucketName, string keyPrefix, ILogger<S3XmlRepository> logger)
    {
        _s3Client = s3Client;
        _bucketName = bucketName;
        _keyPrefix = keyPrefix;
        _logger = logger;
    }

    public IReadOnlyCollection<XElement> GetAllElements()
    {
        var elements = new List<XElement>();

        try
        {
            var request = new ListObjectsV2Request
            {
                BucketName = _bucketName,
                Prefix = _keyPrefix
            };

            var response = _s3Client.ListObjectsV2Async(request).GetAwaiter().GetResult();

            foreach (var s3Object in response.S3Objects)
            {
                try
                {
                    var getRequest = new GetObjectRequest
                    {
                        BucketName = _bucketName,
                        Key = s3Object.Key
                    };

                    using var getResponse = _s3Client.GetObjectAsync(getRequest).GetAwaiter().GetResult();
                    using var reader = new StreamReader(getResponse.ResponseStream);
                    var xml = reader.ReadToEnd();
                    elements.Add(XElement.Parse(xml));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to read Data Protection key from S3: {Key}", s3Object.Key);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list Data Protection keys from S3 bucket: {Bucket}", _bucketName);
            throw;
        }

        return elements.AsReadOnly();
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        var key = $"{_keyPrefix}{friendlyName ?? Guid.NewGuid().ToString()}.xml";

        try
        {
            var request = new PutObjectRequest
            {
                BucketName = _bucketName,
                Key = key,
                ContentBody = element.ToString(SaveOptions.DisableFormatting),
                ContentType = "application/xml"
            };

            _s3Client.PutObjectAsync(request).GetAwaiter().GetResult();
            _logger.LogInformation("Data Protection key stored in S3: {Key}", key);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to store Data Protection key in S3: {Key}", key);
            throw;
        }
    }
}
