using API.DTOs;
using API.Extensions;
using CloudinaryDotNet.Actions;
using Core.Entities;
using Core.Interfaces;
using Infrastructure.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

/// <summary>Pictures and videos are added one by one here, and then saved with their product.</summary>
[Authorize(Roles = "Admin")]
[Route("api/products/media")]
public class ProductMediaController(IUnitOfWork unit, IPhotoService photoService) : BaseApiController
{
    private const int Megabyte = 1024 * 1024;

    [HttpPost]
    [RequestSizeLimit((MediaFile.MaxVideoMegabytes + 1) * Megabyte)] // the form around the file needs some room too
    public async Task<ActionResult<ProductMediaViewDto>> Upload(IFormFile file)
    {
        await using var stream = file.OpenReadStream();
        var kind = await MediaFile.FindKindAsync(stream);

        if (kind == null) return BadRequest("Please choose a JPG, PNG or WebP picture, or an MP4 video");

        var isVideo = kind == MediaKind.Video;
        var maxMegabytes = isVideo ? MediaFile.MaxVideoMegabytes : MediaFile.MaxPictureMegabytes;

        if (file.Length > maxMegabytes * Megabyte)
            return BadRequest($"A {(isVideo ? "video" : "picture")} can have {maxMegabytes} MB at most");

        RawUploadResult result = isVideo
            ? await photoService.AddVideoAsync(file)
            : await photoService.AddPhotoAsync(file);

        if (result.Error != null) return BadRequest("The file could not be uploaded");

        return await Save(new ProductMedia
        {
            Kind = kind.Value,
            Url = result.SecureUrl.ToString(),
            PublicId = result.PublicId,
            Seconds = result is VideoUploadResult video ? (int)Math.Round(video.Duration) : null
        });
    }

    [HttpPost("youtube")]
    public async Task<ActionResult<ProductMediaViewDto>> AddYouTubeVideo(YouTubeLinkDto link)
    {
        var id = YouTubeUrl.FindId(link.Url);

        if (id == null) return BadRequest("This is not a link to a YouTube video");

        return await Save(new ProductMedia { Kind = MediaKind.YouTube, Url = YouTubeUrl.Player(id), PublicId = id });
    }

    private async Task<ActionResult<ProductMediaViewDto>> Save(ProductMedia media)
    {
        // Until it is saved with a product
        media.Release(DateTime.UtcNow);
        unit.Repository<ProductMedia>().Add(media);
        await unit.Complete();

        return media.ToViewDto();
    }
}
