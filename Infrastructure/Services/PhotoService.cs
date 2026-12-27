using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Core.Interfaces;
using Infrastructure.Helpers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Infrastructure.Services;

public class PhotoService: IPhotoService
{
    private const string Folder = "Ec-net8";
    private readonly Cloudinary? _cloudinary;
    private readonly ILogger<PhotoService> _logger;

    public PhotoService(IOptions<CloudinarySettings> config, ILogger<PhotoService> logger)
    {
        _logger = logger;

        // The product pages need this service too, so they must not fail without the settings
        var settings = config.Value;
        if (settings.IsComplete)
            _cloudinary = new Cloudinary(new Account(settings.CloudName, settings.ApiKey, settings.ApiSecret));
    }

    public Task<ImageUploadResult> AddPhotoAsync(IFormFile file) => UploadAsync(file, (cloudinary, content) =>
        cloudinary.UploadAsync(new ImageUploadParams
        {
            File = content,
            Folder = Folder,
            // Large enough to zoom in, the shop asks for smaller versions where it needs them
            Transformation = new Transformation().Width(2000).Height(2000).Crop("limit")
        }));

    public Task<VideoUploadResult> AddVideoAsync(IFormFile file) => UploadAsync(file, (cloudinary, content) =>
        cloudinary.UploadAsync(new VideoUploadParams
        {
            File = content,
            Folder = Folder,
            // Converting takes a while, so it starts now instead of when the first customer presses play
            EagerTransforms = [CloudinaryUrls.VideoVersion + "/mp4"],
            EagerAsync = true
        }));

    public Task<DeletionResult> DeletePhotoAsync(string publicId) => DeleteAsync(publicId, ResourceType.Image);

    public Task<DeletionResult> DeleteVideoAsync(string publicId) => DeleteAsync(publicId, ResourceType.Video);

    private Task<T> UploadAsync<T>(IFormFile file, Func<Cloudinary, FileDescription, Task<T>> upload)
        where T : BaseResult, new() => CallAsync("Uploading a file", async cloudinary =>
    {
        await using var stream = file.OpenReadStream();
        return await upload(cloudinary, new FileDescription(file.FileName, stream));
    });

    private Task<DeletionResult> DeleteAsync(string publicId, ResourceType type) =>
        CallAsync("Deleting " + publicId, cloudinary =>
            cloudinary.DestroyAsync(new DeletionParams(publicId) { ResourceType = type }));

    private async Task<T> CallAsync<T>(string action, Func<Cloudinary, Task<T>> call) where T : BaseResult, new()
    {
        T result;

        try
        {
            result = _cloudinary == null ? Failed<T>("The Cloudinary settings are missing") : await call(_cloudinary);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            result = Failed<T>("No answer from Cloudinary: " + ex.Message);
        }

        if (result.Error != null) _logger.LogError("{Action} failed: {Reason}", action, result.Error.Message);

        return result;
    }

    private static T Failed<T>(string reason) where T : BaseResult, new() =>
        new() { Error = new Error { Message = reason } };
}
