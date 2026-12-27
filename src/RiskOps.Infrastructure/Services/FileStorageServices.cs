using System.Buffers;
using System.Security.Cryptography;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Options;
using RiskOps.Application.Abstractions;
using RiskOps.Application.Common;
using RiskOps.Domain.Enums;

namespace RiskOps.Infrastructure.Services;

public sealed class LocalFileStorageService : IFileStorageService
{
    private readonly string _basePath;

    public StorageProviderType ProviderType => StorageProviderType.Local;

    public LocalFileStorageService(IOptions<StorageOptions> options)
    {
        var configured = options.Value.LocalBasePath;
        _basePath = Path.TrimEndingDirectorySeparator(Path.IsPathRooted(configured)
            ? Path.GetFullPath(configured)
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, configured)));
        Directory.CreateDirectory(_basePath);
    }

    public async Task<StoredFileResult> SaveAsync(
        Stream content,
        string extension,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        _ = contentType;
        var key = $"{DateTime.UtcNow:yyyy/MM}/{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        var fullPath = ResolveSafePath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        using var sha = SHA256.Create();
        await using var fs = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        await using var cs = new CryptoStream(fs, sha, CryptoStreamMode.Write);
        await content.CopyToAsync(cs, cancellationToken);
        await cs.FlushFinalBlockAsync(cancellationToken);

        var hash = Convert.ToHexStringLower(sha.Hash ?? []);
        return new StoredFileResult(key, hash, ProviderType);
    }

    public Task<Stream?> OpenReadAsync(string storedFileKey, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(storedFileKey);
        if (!File.Exists(fullPath))
            return Task.FromResult<Stream?>(null);

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        return Task.FromResult<Stream?>(stream);
    }

    public Task DeleteAsync(string storedFileKey, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(storedFileKey);
        if (File.Exists(fullPath))
            File.Delete(fullPath);
        return Task.CompletedTask;
    }

    private string ResolveSafePath(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || Path.IsPathRooted(key))
            throw new InvalidOperationException("Invalid storage key.");

        var normalized = key.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        if (normalized.Split(Path.DirectorySeparatorChar).Contains(".."))
            throw new InvalidOperationException("Attempted path traversal outside storage directory.");

        var fullPath = Path.GetFullPath(Path.Combine(_basePath, normalized));
        var baseWithSeparator = _basePath + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(baseWithSeparator, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Attempted path traversal outside storage directory.");
        return fullPath;
    }
}

public sealed class AzureBlobStorageService : IFileStorageService
{
    private readonly BlobContainerClient _container;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private volatile bool _containerEnsured;

    public StorageProviderType ProviderType => StorageProviderType.AzureBlob;

    public AzureBlobStorageService(IOptions<StorageOptions> options)
    {
        var cfg = options.Value;
        if (!string.IsNullOrWhiteSpace(cfg.AzureBlobServiceUri))
        {
            var serviceClient = new BlobServiceClient(new Uri(cfg.AzureBlobServiceUri), new DefaultAzureCredential());
            _container = serviceClient.GetBlobContainerClient(cfg.AzureBlobContainerName);
        }
        else if (!string.IsNullOrWhiteSpace(cfg.AzureBlobConnectionString))
        {
            _container = new BlobContainerClient(cfg.AzureBlobConnectionString, cfg.AzureBlobContainerName);
        }
        else
        {
            throw new InvalidOperationException(
                "Either Storage:AzureBlobServiceUri (Managed Identity) or Storage:AzureBlobConnectionString is required when Storage:Provider is 'AzureBlob'.");
        }
    }

    public async Task<StoredFileResult> SaveAsync(
        Stream content,
        string extension,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        if (!_containerEnsured)
        {
            await _initLock.WaitAsync(cancellationToken);
            try
            {
                if (!_containerEnsured)
                {
                    await _container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
                    _containerEnsured = true;
                }
            }
            finally
            {
                _initLock.Release();
            }
        }

        var key = $"{DateTime.UtcNow:yyyy/MM}/{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        var blob = _container.GetBlobClient(key);

        var (tempPath, hash) = await CopyToTempFileWithSha256Async(content, cancellationToken);
        try
        {
            await using var uploadStream = new FileStream(
                tempPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan | FileOptions.DeleteOnClose);

            await blob.UploadAsync(uploadStream, new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = contentType }
            }, cancellationToken);

            return new StoredFileResult(key, hash, ProviderType);
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
    }

    public static async Task<(string TempPath, string Sha256Hash)> CopyToTempFileWithSha256Async(
        Stream content,
        CancellationToken cancellationToken)
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"riskops-upload-{Guid.NewGuid():N}.tmp");
        try
        {
            using var sha = SHA256.Create();
            await using (var fs = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var cs = new CryptoStream(fs, sha, CryptoStreamMode.Write, leaveOpen: true))
            {
                await content.CopyToAsync(cs, 81920, cancellationToken);
                await cs.FlushFinalBlockAsync(cancellationToken);
            }

            return (tempPath, Convert.ToHexStringLower(sha.Hash ?? []));
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
    }

    private static void TryDeleteTempFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Best-effort temp cleanup
        }
    }

    public async Task<Stream?> OpenReadAsync(string storedFileKey, CancellationToken cancellationToken = default)
    {
        var blob = _container.GetBlobClient(storedFileKey);
        if (!await blob.ExistsAsync(cancellationToken)) return null;
        var response = await blob.DownloadStreamingAsync(cancellationToken: cancellationToken);
        return response.Value.Content;
    }

    public async Task DeleteAsync(string storedFileKey, CancellationToken cancellationToken = default)
    {
        var blob = _container.GetBlobClient(storedFileKey);
        await blob.DeleteIfExistsAsync(cancellationToken: cancellationToken);
    }
}
