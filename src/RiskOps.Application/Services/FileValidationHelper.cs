using System.Text.RegularExpressions;
using RiskOps.Domain.Common;

namespace RiskOps.Application.Services;

public static partial class FileValidationHelper
{
    private static readonly Dictionary<string, string[]> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = ["image/jpeg"],
        [".jpeg"] = ["image/jpeg"],
        [".png"] = ["image/png"],
        [".webp"] = ["image/webp"],
        [".pdf"] = ["application/pdf"],
        [".txt"] = ["text/plain"],
        [".csv"] = ["text/csv", "text/plain", "application/vnd.ms-excel"]
    };

    public static (string SafeName, string Extension, string NormalizedContentType) ValidateUpload(
        string originalFileName,
        string? declaredContentType,
        long sizeBytes,
        long maxFileSizeBytes,
        ReadOnlySpan<byte> headerBytes)
    {
        if (string.IsNullOrWhiteSpace(originalFileName))
            throw new ValidationDomainException("File name is required.");

        if (sizeBytes <= 0)
            throw new ValidationDomainException("Uploaded file is empty.");

        if (sizeBytes > maxFileSizeBytes)
        {
            var maxMb = Math.Round(maxFileSizeBytes / (1024d * 1024d), 1);
            throw new ValidationDomainException($"File exceeds maximum allowed size of {maxMb} MB.");
        }

        var baseName = Path.GetFileName(originalFileName);
        var ext = Path.GetExtension(baseName).ToLowerInvariant();
        if (!AllowedExtensions.TryGetValue(ext, out var allowedMimes))
        {
            throw new ValidationDomainException(
                $"File type '{ext}' is not allowed. Permitted types: {string.Join(", ", AllowedExtensions.Keys)}.");
        }

        // Verify magic-byte signature for binary formats to prevent spoofed extensions
        if (!VerifyMagicBytes(ext, headerBytes))
        {
            throw new ValidationDomainException($"File content does not match the declared '{ext}' format.");
        }

        var normalizedMime = declaredContentType is not null && allowedMimes.Contains(declaredContentType, StringComparer.OrdinalIgnoreCase)
            ? declaredContentType
            : allowedMimes[0];

        var safeName = SanitizeFileName(baseName, ext);
        return (safeName, ext, normalizedMime);
    }

    public static bool VerifyMagicBytes(string extension, ReadOnlySpan<byte> header)
    {
        return extension switch
        {
            ".pdf" => header.Length >= 4 && header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46, // %PDF
            ".png" => header.Length >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                      header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,
            ".jpg" or ".jpeg" => header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".webp" => header.Length >= 12 &&
                       header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F' &&
                       header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P',
            ".txt" or ".csv" => !ContainsNullByte(header),
            _ => false
        };
    }

    private static bool ContainsNullByte(ReadOnlySpan<byte> bytes)
    {
        foreach (var b in bytes)
        {
            if (b == 0x00) return true;
        }
        return false;
    }

    private static string SanitizeFileName(string fileName, string ext)
    {
        var nameWithoutExt = Path.GetFileNameWithoutExtension(fileName);
        var cleaned = UnsafeCharsRegex().Replace(nameWithoutExt, "_").Trim('_', '.', ' ');
        if (string.IsNullOrWhiteSpace(cleaned)) cleaned = "attachment";
        if (cleaned.Length > 100) cleaned = cleaned[..100];
        return cleaned + ext;
    }

    [GeneratedRegex(@"[^a-zA-Z0-9_\- .()]")]
    private static partial Regex UnsafeCharsRegex();
}
