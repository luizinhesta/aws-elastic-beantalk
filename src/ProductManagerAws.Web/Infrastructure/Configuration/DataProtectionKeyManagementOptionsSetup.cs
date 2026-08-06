using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Options;

namespace ProductManagerAws.Web.Infrastructure.Configuration;

/// <summary>
/// Configures Data Protection key management to use the S3-based IXmlRepository.
/// This avoids calling BuildServiceProvider during startup configuration.
/// </summary>
public class DataProtectionKeyManagementOptionsSetup : IConfigureOptions<KeyManagementOptions>
{
    private readonly IXmlRepository _xmlRepository;

    public DataProtectionKeyManagementOptionsSetup(IXmlRepository xmlRepository)
    {
        _xmlRepository = xmlRepository;
    }

    public void Configure(KeyManagementOptions options)
    {
        options.XmlRepository = _xmlRepository;
    }
}
