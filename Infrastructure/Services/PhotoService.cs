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
    private const string NotSetUp = "The Cloudinary settings are missing";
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

    public async Task<ImageUploadResult> AddPhotoAsync(IFormFile file)
    {
        if (_cloudinary == null)
        {
            _logger.LogError("A picture was not uploaded: {Reason}", NotSetUp);
            return new ImageUploadResult { Error = new Error { Message = NotSetUp } };
        }

        var uploadResult = new ImageUploadResult();
        if (file.Length > 0)
        {
            await using var stream = file.OpenReadStream();
            var uploadParams = new ImageUploadParams()
            {
                File = new FileDescription(file.FileName, stream),
                Transformation = new Transformation().Width(500).Height(500).Crop("fill").Gravity("face"),
                Folder = "Ec-net8"
            };
            uploadResult = await _cloudinary.UploadAsync(uploadParams);
        }
        return uploadResult;
    }

    public async Task<DeletionResult> DeletePhotoAsync(string publicId)
    {
        if (_cloudinary == null)
        {
            _logger.LogWarning("Picture {PublicId} was not deleted: {Reason}", publicId, NotSetUp);
            return new DeletionResult { Error = new Error { Message = NotSetUp } };
        }

       var deletionParams = new DeletionParams(publicId);
       return await _cloudinary.DestroyAsync(deletionParams);
    }
}