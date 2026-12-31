using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace protectZ.api.Common.Security;

public sealed class DataEncryptionOptions
{
    /// <summary>
    /// Folder of the keys that encrypt MFA secrets and waiting emails. Every API instance needs the same folder. Restrict access to it and
    /// back it up: without the keys, every user must set up MFA again.
    /// </summary>
    public string? KeyDirectory { get; set; }
}

public static class DataEncryptionExtensions
{
    public static IServiceCollection AddDataEncryption(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var section = configuration.GetSection("DataProtection");
        services.AddOptions<DataEncryptionOptions>().Bind(section)
            .Validate(o => environment.IsDevelopment() || !string.IsNullOrEmpty(o.KeyDirectory),
                "DataProtection:KeyDirectory must be a persistent, protected folder.").ValidateOnStart();
        var builder = services.AddDataProtection().SetApplicationName("protectZ");
        // In development the default is used: the profile of the signed-in Windows or Linux user.
        if (section["KeyDirectory"] is { Length: > 0 } directory) builder.PersistKeysToFileSystem(new DirectoryInfo(directory));
        return services;
    }
}
