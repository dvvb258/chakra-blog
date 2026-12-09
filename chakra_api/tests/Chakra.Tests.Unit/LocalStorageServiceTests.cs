using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Platform.Application.Common;
using Platform.Infrastructure.Services;
using Xunit;

namespace ChakraCore.Tests.Unit;

public class LocalStorageServiceTests
{
    private sealed class TestWebHostEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";

        public string ApplicationName { get; set; } = "ChakraCore.Tests";

        public string WebRootPath { get; set; } = string.Empty;

        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

        public string ContentRootPath { get; set; } = string.Empty;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public async Task DeleteAsync_PathTraversal_ShouldBeBlocked_AndNotDeleteOutsideFile()
    {
        var testRootDir = Path.Combine(Path.GetTempPath(), "chakracore_test_" + Guid.NewGuid().ToString("N"));
        var uploadsDir = Path.Combine(testRootDir, "uploads");
        Directory.CreateDirectory(uploadsDir);

        var sensitiveFileOutside = Path.Combine(testRootDir, "sensitive_config.json");
        await File.WriteAllTextAsync(sensitiveFileOutside, "{ \"secret\": \"do-not-delete\" }");

        var env = new TestWebHostEnvironment { ContentRootPath = testRootDir };
        var options = Options.Create(new LocalStorageSettings
        {
            UploadDir = uploadsDir,
            RequestPath = "/uploads",
        });

        var service = new LocalStorageService(
            options,
            env,
            new HttpContextAccessor(),
            NullLogger<LocalStorageService>.Instance);

        await service.DeleteAsync("/uploads/../sensitive_config.json");

        File.Exists(sensitiveFileOutside).Should().BeTrue();

        try
        {
            Directory.Delete(testRootDir, true);
        }
        catch
        {
            // Ignore temp directory cleanup errors.
        }
    }

    [Fact]
    public async Task DeleteAsync_ValidInsideFile_ShouldDeleteSuccessfully()
    {
        var testRootDir = Path.Combine(Path.GetTempPath(), "chakracore_test_" + Guid.NewGuid().ToString("N"));
        var uploadsDir = Path.Combine(testRootDir, "uploads");
        Directory.CreateDirectory(uploadsDir);

        var insideFile = Path.Combine(uploadsDir, "photo.jpg");
        await File.WriteAllTextAsync(insideFile, "fake-image-content");

        var env = new TestWebHostEnvironment { ContentRootPath = testRootDir };
        var options = Options.Create(new LocalStorageSettings
        {
            UploadDir = uploadsDir,
            RequestPath = "/uploads",
        });

        var service = new LocalStorageService(
            options,
            env,
            new HttpContextAccessor(),
            NullLogger<LocalStorageService>.Instance);

        await service.DeleteAsync("/uploads/photo.jpg");

        File.Exists(insideFile).Should().BeFalse();

        try
        {
            Directory.Delete(testRootDir, true);
        }
        catch
        {
            // Ignore temp directory cleanup errors.
        }
    }
}
