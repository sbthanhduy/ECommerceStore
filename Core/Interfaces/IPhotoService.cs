using CloudinaryDotNet.Actions;
using Microsoft.AspNetCore.Http;

namespace Core.Interfaces;

/// <summary>Stores product pictures and videos at Cloudinary. Problems are in the Error of the result.</summary>
public interface IPhotoService
{
    Task<ImageUploadResult> AddPhotoAsync(IFormFile file);
    Task<VideoUploadResult> AddVideoAsync(IFormFile file);
    Task<DeletionResult> DeletePhotoAsync(string publicId);
    Task<DeletionResult> DeleteVideoAsync(string publicId);
}
