using RiskOps.Application.Services;
using RiskOps.Domain.Common;

namespace RiskOps.Tests.Unit;

public sealed class FileAndCsvSecurityTests
{
    private const long TenMb = 10 * 1024 * 1024;

    [Fact]
    public void ValidateUpload_AcceptsValidPdfHeaderAndSanitizesPathTraversal()
    {
        byte[] pdfHeader = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37];
        var result = FileValidationHelper.ValidateUpload("../../evidence report?.pdf", "application/pdf", 1024, TenMb, pdfHeader);

        Assert.Equal(".pdf", result.Extension);
        Assert.Equal("application/pdf", result.NormalizedContentType);
        Assert.DoesNotContain("..", result.SafeName);
        Assert.DoesNotContain("/", result.SafeName);
        Assert.EndsWith(".pdf", result.SafeName);
    }

    [Fact]
    public void ValidateUpload_RejectsSpoofedPngWithExecutableBytes()
    {
        byte[] exeHeader = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00];
        Assert.Throws<ValidationDomainException>(() =>
            FileValidationHelper.ValidateUpload("photo.png", "image/png", 2048, TenMb, exeHeader));
    }

    [Theory]
    [InlineData("malware.exe")]
    [InlineData("script.ps1")]
    [InlineData("xss.svg")]
    [InlineData("page.html")]
    public void ValidateUpload_RejectsDisallowedExtensions(string fileName)
    {
        byte[] header = [0x41, 0x42, 0x43, 0x44];
        Assert.Throws<ValidationDomainException>(() =>
            FileValidationHelper.ValidateUpload(fileName, "application/octet-stream", 100, TenMb, header));
    }

    [Fact]
    public void ValidateUpload_RejectsOversizedAndEmptyFiles()
    {
        byte[] pdfHeader = [0x25, 0x50, 0x44, 0x46];
        Assert.Throws<ValidationDomainException>(() =>
            FileValidationHelper.ValidateUpload("empty.pdf", "application/pdf", 0, TenMb, pdfHeader));
        Assert.Throws<ValidationDomainException>(() =>
            FileValidationHelper.ValidateUpload("huge.pdf", "application/pdf", TenMb + 1, TenMb, pdfHeader));
    }

    [Theory]
    [InlineData("=SUM(A1:A2)", "'=SUM(A1:A2)")]
    [InlineData("+CMD|' /C calc'!A0", "'+CMD|' /C calc'!A0")]
    [InlineData("@HYPERLINK(\"http://evil\")", "\"'@HYPERLINK(\"\"http://evil\"\")\"")]
    [InlineData("Normal, \"quoted\"", "\"Normal, \"\"quoted\"\"\"")]
    public void EscapeCsv_NeutralizesFormulaInjectionAndQuotes(string input, string expected)
    {
        Assert.Equal(expected, CodeAndConcurrencyHelper.EscapeCsv(input));
    }

    [Theory]
    [InlineData("FAC", null, "FAC-0001")]
    [InlineData("FAC", "FAC-0005", "FAC-0006")]
    [InlineData("RSK-2026", "RSK-2026-0099", "RSK-2026-0100")]
    [InlineData("AST", "AST-9999", "AST-10000")]
    [InlineData("AST", "BAD-FORMAT", "AST-0001")]
    public void NextFormattedCode_IncrementsIndexedLatestCode(string prefix, string? latest, string expected)
    {
        Assert.Equal(expected, CodeAndConcurrencyHelper.NextFormattedCode(prefix, latest));
    }

    [Fact]
    public void IsUniqueConstraintViolation_MatchesSqlServerAndSqliteErrorsOnly()
    {
        var sql2627 = new Microsoft.EntityFrameworkCore.DbUpdateException("fail", new Exception("Violation of UNIQUE KEY constraint 2627"));
        var sqlite = new Microsoft.EntityFrameworkCore.DbUpdateException("fail", new Exception("SQLite Error 19: 'UNIQUE constraint failed: Facilities.Code'."));
        var fkErr = new Microsoft.EntityFrameworkCore.DbUpdateException("fail", new Exception("FOREIGN KEY constraint failed"));

        Assert.True(CodeAndConcurrencyHelper.IsUniqueConstraintViolation(sql2627));
        Assert.True(CodeAndConcurrencyHelper.IsUniqueConstraintViolation(sqlite));
        Assert.False(CodeAndConcurrencyHelper.IsUniqueConstraintViolation(fkErr));
    }

    [Fact]
    public void ValidateDateRange_AndIdempotencyKey_RejectInvalidInputs()
    {
        Assert.Throws<ValidationDomainException>(() =>
            CodeAndConcurrencyHelper.ValidateDateRange(new DateTime(2026, 6, 1), new DateTime(2026, 5, 1)));
        CodeAndConcurrencyHelper.ValidateDateRange(new DateTime(2026, 5, 1), new DateTime(2026, 5, 1));

        Assert.Null(CodeAndConcurrencyHelper.ValidateIdempotencyKey("   "));
        Assert.Equal("abc-123", CodeAndConcurrencyHelper.ValidateIdempotencyKey(" abc-123 "));
        Assert.Throws<ValidationDomainException>(() =>
            CodeAndConcurrencyHelper.ValidateIdempotencyKey(new string('k', 129)));
    }
}
